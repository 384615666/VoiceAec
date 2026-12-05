using System.Text;

namespace VoiceAec;

// 诊断日志:只记录定位问题需要的事实(启动、默认设备变化、纠偏、自愈、暂停),
// 不是事件流。按天一个文件、超 1 MB 轮转,写入失败静默忽略,绝不拖累音频线程。
internal static class AppLog
{
    private static readonly object gate = new();

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        lock (gate)
        {
            try
            {
                var dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VoiceAec", "logs");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"voiceaec-{DateTime.Now:yyyyMMdd}.log");
                var file = new FileInfo(path);
                if (file.Exists && file.Length > 1_000_000)
                {
                    var old = path + ".1";
                    try { File.Delete(old); } catch { }
                    try { File.Move(path, old); } catch { }
                }
                File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
            catch { }   // 磁盘/权限问题不应影响程序运行
        }
    }
}
