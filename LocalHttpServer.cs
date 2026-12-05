using System.Net;
using System.Net.Sockets;
using System.Text;

namespace VoiceAec;

internal sealed record LocalHttpRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string> Headers,
    string Body,
    IPAddress? RemoteAddress)
{
    public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
}

internal sealed class LocalHttpResponse
{
    public int StatusCode { get; set; } = 200;
    public string ContentType { get; set; } = "application/json; charset=utf-8";
    public byte[] Body { get; set; } = [];
    public bool CloseConnection { get; set; }
}

// Lightweight user-mode HTTP/1.1 server built on TcpListener.
// Avoids Windows HTTP.sys (System.Net.HttpListener) entirely, so leftover
// `http://+:8765/` URL ACL reservations can never hijack loopback traffic with
// HTTP 503 or Access Denied, loopback mode never triggers Windows Firewall,
// and opt-in LAN mode matches firewall rules bound to VoiceAec.exe directly.
internal sealed class LocalHttpServer : IDisposable
{
    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 64 * 1024;
    private const int ReadTimeoutMs = 5000;
    private const int KeepAliveTimeoutMs = 15000;

    private readonly TcpListener listener;
    private readonly Func<LocalHttpRequest, LocalHttpResponse> handler;
    private readonly SemaphoreSlim concurrency;
    private readonly CancellationTokenSource cts = new();
    private readonly Thread acceptThread;
    private int disposed;

    public int Port { get; }
    public bool IsLanBound { get; }

    private LocalHttpServer(TcpListener listener, int port, bool isLanBound,
        Func<LocalHttpRequest, LocalHttpResponse> handler, int maxConcurrency)
    {
        this.listener = listener;
        Port = port;
        IsLanBound = isLanBound;
        this.handler = handler;
        concurrency = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "VoiceAec-HTTP" };
        acceptThread.Start();
    }

    public static LocalHttpServer Start(int preferredPort, bool lanEnabled,
        Func<LocalHttpRequest, LocalHttpResponse> handler, int maxConcurrency = 16)
    {
        var bindAddress = lanEnabled ? IPAddress.Any : IPAddress.Loopback;
        for (var p = preferredPort; p < preferredPort + 10; p++)
        {
            if (TryStart(bindAddress, p, lanEnabled, handler, maxConcurrency, out var server))
                return server!;
        }
        // If LAN bind failed across the range, fall back to loopback.
        if (lanEnabled)
        {
            for (var p = preferredPort; p < preferredPort + 10; p++)
            {
                if (TryStart(IPAddress.Loopback, p, false, handler, maxConcurrency, out var server))
                    return server!;
            }
        }
        // Final fallback: OS-assigned ephemeral loopback port so the panel stays usable.
        if (TryStart(IPAddress.Loopback, 0, false, handler, maxConcurrency, out var ephemeral))
            return ephemeral!;

        throw new InvalidOperationException(
            UiText.F("无法绑定 HTTP 监听端口（{0}-{1}）", "cannot bind HTTP listener ({0}-{1})",
                preferredPort, preferredPort + 9));
    }

    private static bool TryStart(IPAddress address, int port, bool isLan,
        Func<LocalHttpRequest, LocalHttpResponse> handler, int maxConcurrency, out LocalHttpServer? server)
    {
        TcpListener? candidate = null;
        try
        {
            candidate = new TcpListener(address, port);
            candidate.Start(32);
            var actualPort = ((IPEndPoint)candidate.LocalEndpoint).Port;
            server = new LocalHttpServer(candidate, actualPort, isLan, handler, maxConcurrency);
            return true;
        }
        catch
        {
            try { candidate?.Stop(); } catch { }
            server = null;
            return false;
        }
    }

    private void AcceptLoop()
    {
        while (!cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = listener.AcceptTcpClient();
            }
            catch (SocketException) { break; }
            catch (ObjectDisposedException) { break; }
            catch { continue; }

            if (!concurrency.Wait(0))
            {
                try
                {
                    using (client)
                    {
                        client.SendTimeout = 1000;
                        WriteResponse(client.GetStream(), new LocalHttpResponse
                        {
                            StatusCode = 503,
                            ContentType = "text/plain; charset=utf-8",
                            Body = "Server busy"u8.ToArray(),
                            CloseConnection = true,
                        }, keepAlive: false);
                    }
                }
                catch { }
                continue;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { ServeClient(client); }
                finally
                {
                    try { client.Dispose(); } catch { }
                    try { concurrency.Release(); } catch { }
                }
            });
        }
    }

    private void ServeClient(TcpClient client)
    {
        client.NoDelay = true;
        client.SendTimeout = ReadTimeoutMs;
        var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
        if (remote is { IsIPv4MappedToIPv6: true }) remote = remote.MapToIPv4();
        using var stream = client.GetStream();

        var buffer = new byte[4096];
        var buffered = 0;
        var requestsServed = 0;

        while (!cts.IsCancellationRequested)
        {
            client.ReceiveTimeout = requestsServed == 0 ? ReadTimeoutMs : KeepAliveTimeoutMs;
            var headerEnd = FindHeaderEnd(buffer, buffered);
            while (headerEnd < 0)
            {
                if (buffered >= MaxHeaderBytes)
                {
                    WriteResponse(stream, new LocalHttpResponse { StatusCode = 431, CloseConnection = true }, false);
                    return;
                }
                if (buffered == buffer.Length)
                    Array.Resize(ref buffer, Math.Min(MaxHeaderBytes, buffer.Length * 2));
                int read;
                try { read = stream.Read(buffer, buffered, buffer.Length - buffered); }
                catch { return; }
                if (read <= 0) return;
                buffered += read;
                headerEnd = FindHeaderEnd(buffer, buffered);
            }

            var headerBytesLen = headerEnd + 4;
            var headerText = Encoding.ASCII.GetString(buffer, 0, headerEnd);
            var leftover = buffered - headerBytesLen;
            if (leftover > 0) Buffer.BlockCopy(buffer, headerBytesLen, buffer, 0, leftover);
            buffered = leftover;

            var lines = headerText.Split("\r\n");
            if (lines.Length == 0) return;
            var parts = lines[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                WriteResponse(stream, new LocalHttpResponse { StatusCode = 400, CloseConnection = true }, false);
                return;
            }
            var method = parts[0].ToUpperInvariant();
            var rawTarget = parts[1];
            var version = parts.Length >= 3 ? parts[2] : "HTTP/1.0";
            var q = rawTarget.IndexOf('?');
            var path = q >= 0 ? rawTarget[..q] : rawTarget;
            if (path.Length == 0) path = "/";

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 1; i < lines.Length; i++)
            {
                var colon = lines[i].IndexOf(':');
                if (colon <= 0) continue;
                var key = lines[i][..colon].Trim();
                var val = lines[i][(colon + 1)..].Trim();
                if (key.Length > 0) headers[key] = val;
            }

            var clientKeepAlive = version.Equals("HTTP/1.1", StringComparison.OrdinalIgnoreCase)
                ? !headers.TryGetValue("Connection", out var conn) || !conn.Contains("close", StringComparison.OrdinalIgnoreCase)
                : headers.TryGetValue("Connection", out var conn10) && conn10.Contains("keep-alive", StringComparison.OrdinalIgnoreCase);

            string bodyText;
            var isChunked = headers.TryGetValue("Transfer-Encoding", out var te)
                && te.Contains("chunked", StringComparison.OrdinalIgnoreCase);
            if (isChunked)
            {
                client.ReceiveTimeout = ReadTimeoutMs;
                if (!TryReadChunkedBody(stream, ref buffer, ref buffered, out var bodyBytes, out var tooLarge))
                {
                    WriteResponse(stream, new LocalHttpResponse { StatusCode = tooLarge ? 413 : 400, CloseConnection = true }, false);
                    return;
                }
                bodyText = Encoding.UTF8.GetString(bodyBytes);
            }
            else if (headers.TryGetValue("Content-Length", out var clRaw) && int.TryParse(clRaw, out var contentLength))
            {
                if (contentLength < 0 || contentLength > MaxBodyBytes)
                {
                    WriteResponse(stream, new LocalHttpResponse { StatusCode = contentLength > MaxBodyBytes ? 413 : 400, CloseConnection = true }, false);
                    return;
                }
                client.ReceiveTimeout = ReadTimeoutMs;
                var bodyBytes = new byte[contentLength];
                var copied = Math.Min(buffered, contentLength);
                if (copied > 0)
                {
                    Buffer.BlockCopy(buffer, 0, bodyBytes, 0, copied);
                    var rem = buffered - copied;
                    if (rem > 0) Buffer.BlockCopy(buffer, copied, buffer, 0, rem);
                    buffered = rem;
                }
                var offset = copied;
                while (offset < contentLength)
                {
                    int read;
                    try { read = stream.Read(bodyBytes, offset, contentLength - offset); }
                    catch { return; }
                    if (read <= 0) return;
                    offset += read;
                }
                bodyText = Encoding.UTF8.GetString(bodyBytes);
            }
            else
            {
                bodyText = "";
            }

            LocalHttpResponse response;
            try
            {
                response = handler(new LocalHttpRequest(method, path, headers, bodyText, remote));
            }
            catch
            {
                response = new LocalHttpResponse { StatusCode = 500, CloseConnection = true };
            }

            var keepAlive = clientKeepAlive && !response.CloseConnection && !cts.IsCancellationRequested;
            try { WriteResponse(stream, response, keepAlive); }
            catch { return; }

            requestsServed++;
            if (!keepAlive) return;
        }
    }

    private static bool TryReadChunkedBody(NetworkStream stream, ref byte[] buffer, ref int buffered,
        out byte[] result, out bool tooLarge)
    {
        tooLarge = false;
        using var ms = new MemoryStream();
        while (true)
        {
            if (!TryReadLine(stream, ref buffer, ref buffered, out var sizeLine))
            {
                result = [];
                return false;
            }
            var semi = sizeLine.IndexOf(';');
            var hex = (semi >= 0 ? sizeLine[..semi] : sizeLine).Trim();
            if (!int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var chunkSize) || chunkSize < 0)
            {
                result = [];
                return false;
            }
            if (chunkSize == 0)
            {
                // Consume trailing headers up to empty line.
                while (TryReadLine(stream, ref buffer, ref buffered, out var trailer) && trailer.Length > 0) { }
                result = ms.ToArray();
                return true;
            }
            if (ms.Length + chunkSize > MaxBodyBytes)
            {
                tooLarge = true;
                result = [];
                return false;
            }
            var remaining = chunkSize;
            while (remaining > 0)
            {
                if (buffered == 0)
                {
                    int read;
                    try { read = stream.Read(buffer, 0, buffer.Length); }
                    catch { result = []; return false; }
                    if (read <= 0) { result = []; return false; }
                    buffered = read;
                }
                var take = Math.Min(remaining, buffered);
                ms.Write(buffer, 0, take);
                var rem = buffered - take;
                if (rem > 0) Buffer.BlockCopy(buffer, take, buffer, 0, rem);
                buffered = rem;
                remaining -= take;
            }
            // Consume CRLF after chunk payload.
            if (!TryReadLine(stream, ref buffer, ref buffered, out _))
            {
                result = [];
                return false;
            }
        }
    }

    private static bool TryReadLine(NetworkStream stream, ref byte[] buffer, ref int buffered, out string line)
    {
        while (true)
        {
            for (var i = 0; i + 1 < buffered; i++)
            {
                if (buffer[i] == '\r' && buffer[i + 1] == '\n')
                {
                    line = Encoding.ASCII.GetString(buffer, 0, i);
                    var rem = buffered - (i + 2);
                    if (rem > 0) Buffer.BlockCopy(buffer, i + 2, buffer, 0, rem);
                    buffered = rem;
                    return true;
                }
            }
            if (buffered >= MaxHeaderBytes) { line = ""; return false; }
            if (buffered == buffer.Length)
                Array.Resize(ref buffer, Math.Min(MaxHeaderBytes, buffer.Length * 2));
            int read;
            try { read = stream.Read(buffer, buffered, buffer.Length - buffered); }
            catch { line = ""; return false; }
            if (read <= 0) { line = ""; return false; }
            buffered += read;
        }
    }

    private static int FindHeaderEnd(byte[] buffer, int length)
    {
        for (var i = 0; i + 3 < length; i++)
        {
            if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n')
                return i;
        }
        return -1;
    }

    private static void WriteResponse(NetworkStream stream, LocalHttpResponse response, bool keepAlive)
    {
        var body = response.Body ?? [];
        var sb = new StringBuilder(256);
        sb.Append("HTTP/1.1 ").Append(response.StatusCode).Append(' ').Append(ReasonPhrase(response.StatusCode)).Append("\r\n");
        if (body.Length > 0 || !string.IsNullOrEmpty(response.ContentType))
            sb.Append("Content-Type: ").Append(response.ContentType).Append("\r\n");
        sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
        sb.Append("Cache-Control: no-store\r\n");
        sb.Append("Content-Security-Policy: frame-ancestors 'none'\r\n");
        sb.Append("Connection: ").Append(keepAlive ? "keep-alive" : "close").Append("\r\n");
        sb.Append("\r\n");
        var headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
        stream.Write(headerBytes, 0, headerBytes.Length);
        if (body.Length > 0) stream.Write(body, 0, body.Length);
        stream.Flush();
    }

    private static string ReasonPhrase(int code) => code switch
    {
        200 => "OK",
        202 => "Accepted",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        409 => "Conflict",
        413 => "Payload Too Large",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        503 => "Service Unavailable",
        _ => "Status",
    };

    public void Stop()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try { cts.Cancel(); } catch { }
        try { listener.Stop(); } catch { }
    }

    public void Dispose()
    {
        Stop();
        try { acceptThread.Join(1000); } catch { }
        cts.Dispose();
        concurrency.Dispose();
    }
}
