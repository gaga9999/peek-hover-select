using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")]
    public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr p);
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]
    public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")]
    public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")]
    public static extern int GetDeviceCaps(IntPtr dc, int index);

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public MOUSEINPUT mi; }
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint n, INPUT[] inputs, int cbSize);

    public delegate bool EnumProc(IntPtr h, IntPtr p);

    public const uint LEFTDOWN = 0x0002;
    public const uint LEFTUP = 0x0004;
    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;

    public static void ClickAtCursor()
    {
        INPUT[] arr = new INPUT[2];
        arr[0].type = 0;
        arr[0].mi.dwFlags = LEFTDOWN;
        arr[1].type = 0;
        arr[1].mi.dwFlags = LEFTUP;
        SendInput(2, arr, Marshal.SizeOf(typeof(INPUT)));
    }
}

static class Program
{
    static int cardH = 224;
    static int titleH = 49;
    static int screenW = 1920, screenH = 1080;
    static int hoverDwellMs = 100;
    static int cooldownMs = 1100;
    static string logPath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PeekHoverSelect", "peek-hover.log");
    static DateTime lastMetrics = DateTime.MinValue;
    static DateTime lastLog = DateTime.MinValue;

    [STAThread]
    static void Main()
    {
        Native.SetProcessDPIAware();
        bool created;
        using (Mutex mutex = new Mutex(true, "PeekHoverSelect_SingleInstance_v1", out created))
        {
            if (!created) return;

            IntPtr dc = Native.GetDC(IntPtr.Zero);
            int dpi = 96;
            try { dpi = Native.GetDeviceCaps(dc, 88); } catch { }
            Native.ReleaseDC(IntPtr.Zero, dc);
            float scale = dpi / 96f;
            cardH = (int)Math.Round(149.3f * scale);
            titleH = (int)Math.Round(32.7f * scale);
            screenW = Native.GetSystemMetrics(0);
            screenH = Native.GetSystemMetrics(1);

            Log("started; dpi=" + dpi + " cardH=" + cardH + " titleH=" + titleH + " screen=" + screenW + "x" + screenH);
            Worker();
        }
    }

    static void Log(string s)
    {
        try
        {
            string dir = System.IO.Path.GetDirectoryName(logPath);
            if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine);
        }
        catch { }
    }

    static void LogThrottled(string s, int ms)
    {
        if ((DateTime.Now - lastLog).TotalMilliseconds < ms) return;
        lastLog = DateTime.Now;
        Log(s);
    }

    static Rectangle TaskbarRect()
    {
        IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return Rectangle.Empty;
        IntPtr list = IntPtr.Zero;
        Native.EnumProc cb = delegate(IntPtr h, IntPtr p)
        {
            StringBuilder sb = new StringBuilder(256);
            Native.GetClassName(h, sb, 256);
            if (sb.ToString() == "MSTaskListWClass") { list = h; return false; }
            return true;
        };
        Native.EnumChildWindows(tray, cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        if (list == IntPtr.Zero) return Rectangle.Empty;
        Native.RECT r;
        Native.GetWindowRect(list, out r);
        return new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    static void RefreshMetrics()
    {
        if ((DateTime.Now - lastMetrics).TotalMilliseconds < 1000) return;
        lastMetrics = DateTime.Now;
        screenW = Native.GetSystemMetrics(0);
        screenH = Native.GetSystemMetrics(1);
        int dpi = 96;
        IntPtr dc = Native.GetDC(IntPtr.Zero);
        try { dpi = Native.GetDeviceCaps(dc, 88); } catch { }
        Native.ReleaseDC(IntPtr.Zero, dc);
        float scale = dpi / 96f;
        cardH = (int)Math.Round(149.3f * scale);
        titleH = (int)Math.Round(32.7f * scale);
    }

    static void Worker()
    {
        Rectangle hoverCard = Rectangle.Empty;
        DateTime hoverStart = DateTime.MinValue;
        DateTime cooldown = DateTime.MinValue;
        bool clickedForCard = false;
        Native.POINT last = new Native.POINT();
        last.X = -100000;
        DateTime settle = DateTime.MinValue;
        DateTime lastScan = DateTime.MinValue;

        while (true)
        {
            Thread.Sleep(60);
            RefreshMetrics();
            try
            {
                Native.POINT cp;
                Native.GetCursorPos(out cp);
                Rectangle tb = TaskbarRect();
                if (tb.Width == 0) continue;

                IntPtr thumb = Native.FindWindow("TaskListThumbnailWnd", null);
                bool fly = thumb != IntPtr.Zero && Native.IsWindowVisible(thumb);
                int bandTop = tb.Top - cardH - 4;
                bool inBand = fly && cp.Y >= bandTop && cp.Y <= tb.Top && cp.X >= 0 && cp.X < screenW;

                if (!inBand)
                {
                    hoverCard = Rectangle.Empty;
                    hoverStart = DateTime.MinValue;
                    clickedForCard = false;
                    last.X = -100000;
                    continue;
                }

                if (cp.X != last.X || cp.Y != last.Y)
                {
                    last = cp;
                    settle = DateTime.Now;
                }
                if ((DateTime.Now - settle).TotalMilliseconds < 120) continue;

                // find the hovered card: UIA overlay first, color fallback second
                Rectangle card = Rectangle.Empty;
                bool got = false;
                if (thumb != IntPtr.Zero)
                    got = TryFindOverlay(thumb, cp.X, cp.Y, out card);

                Bitmap shot = null;
                if (!got && (DateTime.Now - lastScan).TotalMilliseconds >= 140)
                {
                    lastScan = DateTime.Now;
                    shot = CaptureScreen();
                    if (shot != null)
                    {
                        got = DetectCard(shot, cp.X, tb.Top, out card);
                        shot.Dispose();
                    }
                }
                if (!got)
                {
                    if (hoverCard.IsEmpty || !hoverCard.Contains(cp.X, cp.Y))
                    {
                        hoverCard = Rectangle.Empty;
                        hoverStart = DateTime.MinValue;
                        clickedForCard = false;
                    }
                    continue;
                }

                int previewTop = card.Top + titleH + 2;
                bool inPreview = cp.Y >= previewTop && cp.Y < card.Bottom + 2 && cp.X >= card.Left - 2 && cp.X <= card.Right + 2;
                if (!inPreview)
                {
                    hoverCard = Rectangle.Empty;
                    hoverStart = DateTime.MinValue;
                    clickedForCard = false;
                    continue;
                }

                if (card != hoverCard)
                {
                    hoverCard = card;
                    hoverStart = DateTime.Now;
                    clickedForCard = false;
                }

                if (!clickedForCard && DateTime.Now >= cooldown)
                {
                    double dwell = (DateTime.Now - hoverStart).TotalMilliseconds;
                    if (dwell >= hoverDwellMs)
                    {
                        bool down = (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0
                                 || (Native.GetAsyncKeyState(Native.VK_RBUTTON) & 0x8000) != 0;
                        Native.POINT now;
                        Native.GetCursorPos(out now);
                        if (!down && now.X == cp.X && now.Y == cp.Y &&
                            now.X >= card.Left && now.X <= card.Right &&
                            now.Y >= previewTop && now.Y <= card.Bottom)
                        {
                            Native.ClickAtCursor();
                            clickedForCard = true;
                            cooldown = DateTime.Now.AddMilliseconds(cooldownMs);
                            hoverCard = Rectangle.Empty;
                            hoverStart = DateTime.MinValue;
                            Log("click at " + now.X + "," + now.Y + " card " + card);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("ERR " + ex.Message);
            }
        }
    }

    static bool TryFindOverlay(IntPtr thumb, int cursorX, int cursorY, out Rectangle card)
    {
        card = Rectangle.Empty;
        try
        {
            AutomationElement el = AutomationElement.FromHandle(thumb);
            if (el == null) return false;
            Condition cond = new PropertyCondition(AutomationElement.ClassNameProperty, "TaskListOverlayWnd");
            AutomationElementCollection all = el.FindAll(TreeScope.Descendants, cond);
            Rectangle best = Rectangle.Empty;
            double bestD = double.MaxValue;
            foreach (AutomationElement e in all)
            {
                var r = e.Current.BoundingRectangle;
                if (r.Width < 20 || r.Height < 20) continue;
                Rectangle rect = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                double dx = 0, dy = 0;
                if (cursorX < rect.Left) dx = rect.Left - cursorX;
                else if (cursorX > rect.Right) dx = cursorX - rect.Right;
                if (cursorY < rect.Top) dy = rect.Top - cursorY;
                else if (cursorY > rect.Bottom) dy = cursorY - rect.Bottom;
                double d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = rect; }
            }
            if (best.IsEmpty || bestD > 64) return false;
            card = best;
            return true;
        }
        catch { return false; }
    }

    static Bitmap CaptureScreen()
    {
        try
        {
            Bitmap b = new Bitmap(screenW, screenH, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.CopyFromScreen(0, 0, 0, 0, new Size(screenW, screenH));
            }
            return b;
        }
        catch (Exception ex)
        {
            Log("capture ERR " + ex.Message);
            return null;
        }
    }

    static bool DetectCard(Bitmap shot, int cursorX, int taskbarTop, out Rectangle card)
    {
        card = Rectangle.Empty;
        int top = taskbarTop - cardH;
        int y = top + Math.Max(6, titleH - 15);
        if (y <= 0 || y >= shot.Height) return false;

        int bestW = 0;
        Rectangle bestRect = Rectangle.Empty;
        int[] offsets = new int[] { 0, -14, 14, -28, 28, -42, 42, -56, 56 };
        foreach (int dx in offsets)
        {
            int sx = cursorX + dx;
            if (sx < 2 || sx >= shot.Width - 2) continue;
            Color c = shot.GetPixel(sx, y);
            int lum = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            if (lum > 205) continue;
            int sat = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
            if (sat < 25) continue;

            int l = sx, rr = sx, gap = 0;
            for (int x = sx; x >= 0 && sx - x <= 340; x--)
            {
                if (Close(shot.GetPixel(x, y), c)) { l = x; gap = 0; }
                else { gap++; if (gap > 70) break; }
            }
            gap = 0;
            for (int x = sx; x < shot.Width && x - sx <= 340; x++)
            {
                if (Close(shot.GetPixel(x, y), c)) { rr = x; gap = 0; }
                else { gap++; if (gap > 70) break; }
            }
            int w = rr - l + 1;
            if (w >= 80 && w <= 430 && w > bestW)
            {
                bestW = w;
                bestRect = new Rectangle(l, top, w, cardH);
            }
        }

        if (bestW < 80) return false;
        if (cursorX < bestRect.Left - 6 || cursorX > bestRect.Right + 6) return false;
        card = bestRect;
        return true;
    }

    static bool Close(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) <= 26 && Math.Abs(a.G - b.G) <= 26 && Math.Abs(a.B - b.B) <= 26;
    }
}
