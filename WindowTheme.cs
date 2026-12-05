using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace VoiceAec;

// Frameless resizable window built the standard Windows 10/11 way:
// - Keeps WS_OVERLAPPEDWINDOW (including WS_CAPTION and WS_THICKFRAME) so DWM
//   provides rounded corners, drop shadow, Aero Snap, Win+Arrow tiling, and
//   native outer resize borders on left/right/bottom.
// - Handles WM_NCCALCSIZE to remove the native title bar (top inset = 0 when
//   restored; full frame inset when maximized so it stays edge-to-edge on the
//   current monitor's working area without covering the taskbar).
// - Reserves a thin seamless top padding strip (restored only) so PanelForm
//   receives WM_NCHITTEST along the top edge and top corners (HTTOP /
//   HTTOPLEFT / HTTOPRIGHT), while WebView2's IsNonClientRegionSupportEnabled
//   + CSS app-region:drag drives native titlebar dragging, double-click
//   maximize/restore, and the system menu.
internal sealed class PanelForm : Form
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int WmDpiChanged = 0x02E0;

    private const int HtClient = 1;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;

    private const int SmCxSizeFrame = 32;
    private const int SmCySizeFrame = 33;
    private const int SmCxPaddedBorder = 92;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    private const uint AbmGetState = 0x00000004;
    private const uint AbmGetTaskbarPos = 0x00000005;
    private const int AbsAutohide = 0x0000001;
    private const uint AbeLeft = 0;
    private const uint AbeTop = 1;
    private const uint AbeRight = 2;
    private const uint AbeBottom = 3;

    // Logical (96-DPI) minimum window dimensions.
    private const int MinLogicalWidth = 720;
    private const int MinLogicalHeight = 520;
    private const int TopResizeLogicalPx = 4;
    private const int CornerLogicalPx = 16;

    private bool lastZoomed;
    private int lastAppliedDpi;

    public PanelForm()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.FromArgb(0xFB, 0xEE, 0xF3);
    }

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref AppBarData pData);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NcCalcSizeParams
    {
        public NativeRect Rect0;
        public NativeRect Rect1;
        public NativeRect Rect2;
        public IntPtr WindowPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Hwnd;
        public uint CallbackMessage;
        public uint Edge;
        public NativeRect Rect;
        public IntPtr LParam;
    }

    private uint CurrentDpi()
    {
        if (IsHandleCreated)
        {
            try
            {
                var dpi = GetDpiForWindow(Handle);
                if (dpi >= 72) return dpi;
            }
            catch { }
        }
        return DeviceDpi >= 72 ? (uint)DeviceDpi : 96u;
    }

    private static int SystemMetric(int index, uint dpi)
    {
        try { return GetSystemMetricsForDpi(index, dpi); }
        catch { return GetSystemMetrics(index); }
    }

    private static int ScalePx(int logicalPx, uint dpi) =>
        Math.Max(1, (int)Math.Ceiling(logicalPx * dpi / 96.0));

    private void SyncTopResizePadding()
    {
        if (!IsHandleCreated) return;
        var zoomed = IsZoomed(Handle);
        var dpi = (int)CurrentDpi();
        if (zoomed == lastZoomed && dpi == lastAppliedDpi && (zoomed ? Padding.Top == 0 : Padding.Top > 0))
            return;
        lastZoomed = zoomed;
        lastAppliedDpi = dpi;
        var target = zoomed ? Padding.Empty : new Padding(0, Math.Max(TopResizeLogicalPx, ScalePx(TopResizeLogicalPx, (uint)dpi)), 0, 0);
        if (Padding != target) Padding = target;
    }

    private static void AdjustForAutoHideTaskbar(IntPtr hwnd, ref NativeRect rect)
    {
        try
        {
            var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
            if (((int)SHAppBarMessage(AbmGetState, ref data) & AbsAutohide) == 0) return;
            if (SHAppBarMessage(AbmGetTaskbarPos, ref data) == IntPtr.Zero) return;
            var screen = Screen.FromHandle(hwnd).Bounds;
            var tb = data.Rect;
            // Only adjust when the auto-hide taskbar sits on this monitor.
            var tbRect = Rectangle.FromLTRB(tb.Left, tb.Top, tb.Right, tb.Bottom);
            if (!screen.IntersectsWith(tbRect)) return;
            switch (data.Edge)
            {
                case AbeBottom: rect.Bottom -= 2; break;
                case AbeTop: rect.Top += 2; break;
                case AbeLeft: rect.Left += 2; break;
                case AbeRight: rect.Right -= 2; break;
            }
        }
        catch { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.ApplyPanelChrome(Handle);
        SyncTopResizePadding();
        // Trigger one initial WM_NCCALCSIZE so the custom borderless frame takes
        // effect immediately before first paint.
        _ = SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        SyncTopResizePadding();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        // Match the exact composited y=0 top wash of wwwroot/index.html
        // (#FCDBEC left -> #FDDDEE center -> #F5DCEF right) so the 4px top
        // resize strip blends invisibly into the WebView2 page below.
        using (var bg = new SolidBrush(BackColor))
            e.Graphics.FillRectangle(bg, bounds);
        var stripHeight = Math.Min(bounds.Height, Math.Max(Padding.Top + 2, 10));
        var strip = new Rectangle(0, 0, bounds.Width, stripHeight);
        using var wash = new LinearGradientBrush(strip,
            Color.FromArgb(0xFC, 0xDB, 0xEC), Color.FromArgb(0xF5, 0xDC, 0xEF), 0f);
        wash.InterpolationColors = new ColorBlend
        {
            Colors =
            [
                Color.FromArgb(0xFC, 0xDB, 0xEC),
                Color.FromArgb(0xFD, 0xDD, 0xEE),
                Color.FromArgb(0xF5, 0xDC, 0xEF),
            ],
            Positions = [0f, 0.62f, 1f],
        };
        e.Graphics.FillRectangle(wash, strip);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmNcCalcSize && m.WParam != IntPtr.Zero)
        {
            var nc = Marshal.PtrToStructure<NcCalcSizeParams>(m.LParam);
            var dpi = CurrentDpi();
            var frameX = SystemMetric(SmCxSizeFrame, dpi) + SystemMetric(SmCxPaddedBorder, dpi);
            var frameY = SystemMetric(SmCySizeFrame, dpi) + SystemMetric(SmCxPaddedBorder, dpi);

            if (IsZoomed(Handle))
            {
                // Maximized windows are expanded outward by the sizing frame so
                // invisible borders stay off-screen; inset all 4 sides back to
                // the monitor's exact working area.
                nc.Rect0.Left += frameX;
                nc.Rect0.Top += frameY;
                nc.Rect0.Right -= frameX;
                nc.Rect0.Bottom -= frameY;
                AdjustForAutoHideTaskbar(Handle, ref nc.Rect0);
            }
            else
            {
                // Keep native left/right/bottom outer resize frames; remove
                // only the native title bar (top inset = 0).
                nc.Rect0.Left += frameX;
                nc.Rect0.Right -= frameX;
                nc.Rect0.Bottom -= frameY;
            }

            Marshal.StructureToPtr(nc, m.LParam, false);
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WmNcHitTest)
        {
            base.WndProc(ref m);
            if (m.Result == (IntPtr)HtClient && !IsZoomed(Handle) && Padding.Top > 0)
            {
                var lParam = m.LParam.ToInt64();
                var screenX = unchecked((short)(lParam & 0xFFFF));
                var screenY = unchecked((short)((lParam >> 16) & 0xFFFF));
                var client = PointToClient(new Point(screenX, screenY));
                if (client.Y >= 0 && client.Y < Padding.Top)
                {
                    var corner = ScalePx(CornerLogicalPx, CurrentDpi());
                    if (client.X < corner) m.Result = (IntPtr)HtTopLeft;
                    else if (client.X >= ClientSize.Width - corner) m.Result = (IntPtr)HtTopRight;
                    else m.Result = (IntPtr)HtTop;
                }
            }
            return;
        }

        base.WndProc(ref m);

        if (m.Msg == WmGetMinMaxInfo && m.LParam != IntPtr.Zero)
        {
            var dpi = CurrentDpi();
            var work = Screen.FromHandle(Handle).WorkingArea;
            var info = Marshal.PtrToStructure<MinMaxInfo>(m.LParam);
            info.MinTrackSize.X = Math.Min(ScalePx(MinLogicalWidth, dpi), Math.Max(320, work.Width));
            info.MinTrackSize.Y = Math.Min(ScalePx(MinLogicalHeight, dpi), Math.Max(240, work.Height));
            Marshal.StructureToPtr(info, m.LParam, false);
        }
        else if (m.Msg == WmDpiChanged)
        {
            SyncTopResizePadding();
        }
    }
}

// Native window cosmetics: light rounded frame matching the panel palette.
internal static class WindowTheme
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int LeftWidth;
        public int RightWidth;
        public int TopHeight;
        public int BottomHeight;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetMessagePos();

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    private const int WmNcLButtonDown = 0x00A1;
    private const int HtCaption = 2;

    /// <summary>
    /// Fallback native caption move loop (primary dragging uses WebView2
    /// IsNonClientRegionSupportEnabled + CSS app-region: drag).
    /// </summary>
    internal static void BeginWindowDrag(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            ReleaseCapture();
            var pos = (IntPtr)(nint)GetMessagePos();
            SendMessage(hwnd, WmNcLButtonDown, (IntPtr)HtCaption, pos);
        }
        catch
        {
            // user32 is always present; keep the panel usable on unexpected errors.
        }
    }

    /// <summary>
    /// Computes an initial window rectangle in physical pixels sized for the
    /// current screen's DPI and clamped inside the screen's working area.
    /// </summary>
    internal static Rectangle ComputeInitialBounds(Rectangle? saved, int logicalWidth = 1280, int logicalHeight = 740)
    {
        if (saved.HasValue)
        {
            var r = saved.Value;
            var targetScreen = Screen.FromRectangle(r);
            var work = targetScreen.WorkingArea;
            if (work.IntersectsWith(r))
                return ClampToWorkArea(r, work);
        }

        var primary = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        var scale = 1.0;
        try
        {
            var dpi = GetDpiForSystem();
            if (dpi >= 72) scale = dpi / 96.0;
        }
        catch { }
        var width = Math.Min((int)Math.Round(logicalWidth * scale), Math.Max(720, primary.Width - 48));
        var height = Math.Min((int)Math.Round(logicalHeight * scale), Math.Max(520, primary.Height - 48));
        var x = primary.Left + (primary.Width - width) / 2;
        var y = primary.Top + (primary.Height - height) / 2;
        return new Rectangle(x, y, width, height);
    }

    internal static Rectangle ClampToWorkArea(Rectangle rect, Rectangle work)
    {
        var width = Math.Clamp(rect.Width, Math.Min(480, work.Width), work.Width);
        var height = Math.Clamp(rect.Height, Math.Min(360, work.Height), work.Height);
        // Keep the top bar inside the working area so the window can never get
        // trapped off-screen.
        var minX = work.Left - width + Math.Min(160, width);
        var maxX = work.Right - Math.Min(160, width);
        var x = Math.Clamp(rect.X, minX, Math.Max(minX, maxX));
        var maxY = Math.Max(work.Top, work.Bottom - Math.Min(80, height));
        var y = Math.Clamp(rect.Y, work.Top, maxY);
        return new Rectangle(x, y, width, height);
    }

    internal static void ApplyPanelChrome(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            var light = 0;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref light, sizeof(int));

            if (Environment.OSVersion.Version.Build >= 22000)
            {
                var round = DwmwcpRound;
                _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));
                var border = ColorRef(0xF6, 0xE4, 0xEC); // #F6E4EC soft pink edge
                _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
            }
            else
            {
                // Windows 10: extending 1px of DWM frame preserves the native drop shadow.
                var margins = new Margins { TopHeight = 1 };
                _ = DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
        }
        catch
        {
            // dwmapi is not available on very old systems; keep the default chrome.
        }
    }

    private static int ColorRef(byte r, byte g, byte b) => r | (g << 8) | (b << 16);
}
