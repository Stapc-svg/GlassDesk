// GlassDesk 2.3 - the Windows calls the dock needs: the list of open windows (like Alt+Tab),
// switching to them, live previews (DWM thumbnails), keeping screen space free (app bar)
// and reading where a shortcut points. All plain, documented Windows functions.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassDesk
{
    internal static class DockNative
    {
        // ---------------------------------------------------------------- windows
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong32(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] static extern IntPtr GetWindowLongPtr64(IntPtr h, int idx);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr h, bool altTab);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        static int ExStyle(IntPtr h) { return IntPtr.Size == 8 ? (int)GetWindowLongPtr64(h, -20).ToInt64() : GetWindowLong32(h, -20); }
        static int Style(IntPtr h) { return IntPtr.Size == 8 ? (int)GetWindowLongPtr64(h, -16).ToInt64() : GetWindowLong32(h, -16); }

        public static string Title(IntPtr h)
        {
            int n = GetWindowTextLength(h);
            if (n <= 0) return "";
            var sb = new StringBuilder(n + 2);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
        public static string ClassOf(IntPtr h) { var sb = new StringBuilder(260); GetClassName(h, sb, sb.Capacity); return sb.ToString(); }

        static bool Cloaked(IntPtr h)
        {
            try { int v; return DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out v, 4) == 0 && v != 0; } catch { return false; }
        }

        /// <summary>The windows you could switch to with Alt+Tab, front-most first.</summary>
        public static List<IntPtr> AppWindows()
        {
            var list = new List<IntPtr>();
            if (!Native.IsWindows) return list;
            try
            {
                EnumWindows(delegate (IntPtr h, IntPtr l)
                {
                    if (!Native.IsWindowVisible(h)) return true;
                    int ex = ExStyle(h);
                    bool appWin = (ex & 0x40000) != 0;            // WS_EX_APPWINDOW
                    if ((ex & 0x80) != 0 && !appWin) return true;     // WS_EX_TOOLWINDOW
                    if ((ex & 0x08000000) != 0 && !appWin) return true; // WS_EX_NOACTIVATE
                    if (GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero && !appWin) return true;
                    if (GetWindowTextLength(h) == 0) return true;
                    if (Cloaked(h)) return true;
                    string cls = ClassOf(h);
                    if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return true;
                    list.Add(h);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return list;
        }

        public static uint ProcessId(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return pid; }

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        static readonly Dictionary<uint, string> exeCache = new Dictionary<uint, string>();
        static int exeCacheAt;
        /// <summary>The program file a window belongs to (for example C:\Program Files\...\chrome.exe), or "".</summary>
        /// <summary>Is the window in front covering its whole screen (a video, a browser in full screen, a game)?</summary>
        public static bool FullscreenInFront()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                string cls = ClassOf(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return false;
                if (ProcessId(fg) == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
                var r = Bounds(fg);
                var scr = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
            }
            catch { return false; }
        }

        static readonly string[] GameFolders = { "\\steamapps\\", "\\epic games\\", "\\riot games\\", "\\xboxgames\\", "\\gog galaxy\\games\\", "\\ubisoft game launcher\\games\\", "\\ea games\\", "\\battle.net\\", "\\roblox\\versions\\", "\\minecraft", "\\games\\" };
        static IntPtr gameWin; static bool gameIs;
        /// <summary>Is a game in front? (It runs from a game library folder: Steam, Epic, Xbox, Riot, Roblox…)</summary>
        public static bool GameInFront()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == gameWin) return gameIs;
                gameWin = fg;
                string exe = ExeOf(fg).ToLowerInvariant();
                gameIs = false;
                foreach (var f in GameFolders) if (exe.Contains(f)) { gameIs = true; break; }
                return gameIs;
            }
            catch { return false; }
        }

        public static string ExeOf(IntPtr h)
        {
            uint pid = ProcessId(h);
            if (pid == 0) return "";
            if (Environment.TickCount - exeCacheAt > 60000) { exeCache.Clear(); exeCacheAt = Environment.TickCount; }
            string s;
            if (exeCache.TryGetValue(pid, out s)) return s;
            s = "";
            IntPtr p = IntPtr.Zero;
            try
            {
                p = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
                if (p != IntPtr.Zero)
                {
                    var sb = new StringBuilder(1024); int n = sb.Capacity;
                    if (QueryFullProcessImageName(p, 0, sb, ref n)) s = sb.ToString();
                }
            }
            catch { }
            finally { if (p != IntPtr.Zero) CloseHandle(p); }
            exeCache[pid] = s;
            return s;
        }

        /// <summary>Brings a window to the front (restoring it if it was minimized).</summary>
        public static void Activate(IntPtr h)
        {
            try
            {
                if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
                if (!SetForegroundWindow(h)) SwitchToThisWindow(h, true);
            }
            catch { }
        }
        public static void Minimize(IntPtr h) { try { ShowWindow(h, 6 /*SW_MINIMIZE*/); } catch { } }
        public static void CloseWindow(IntPtr h) { try { PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero); } catch { } }

        /// <summary>The window's place on screen without its invisible resize border.</summary>
        public static System.Drawing.Rectangle Bounds(IntPtr h)
        {
            RECT r;
            try { if (DwmGetWindowAttribute(h, 9 /*DWMWA_EXTENDED_FRAME_BOUNDS*/, out r, Marshal.SizeOf(typeof(RECT))) == 0) return System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom); } catch { }
            if (GetWindowRect(h, out r)) return System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return System.Drawing.Rectangle.Empty;
        }

        // ---------------------------------------------------------------- live previews
        [StructLayout(LayoutKind.Sequential)]
        struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags; public RECT rcDestination, rcSource; public byte opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)] public bool fSourceClientAreaOnly;
        }
        [StructLayout(LayoutKind.Sequential)] struct PSIZE { public int x, y; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES p);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out PSIZE size);

        /// <summary>Asks Windows to draw a live picture of <paramref name="src"/> inside <paramref name="dest"/>. Zero when it can't.</summary>
        public static IntPtr ThumbStart(IntPtr dest, IntPtr src)
        {
            if (!Native.IsWindows) return IntPtr.Zero;
            try { IntPtr t; return DwmRegisterThumbnail(dest, src, out t) == 0 ? t : IntPtr.Zero; } catch { return IntPtr.Zero; }
        }
        public static void ThumbStop(IntPtr t) { if (t != IntPtr.Zero) try { DwmUnregisterThumbnail(t); } catch { } }
        public static System.Drawing.Size ThumbSource(IntPtr t)
        {
            try { PSIZE s; if (DwmQueryThumbnailSourceSize(t, out s) == 0) return new System.Drawing.Size(s.x, s.y); } catch { }
            return System.Drawing.Size.Empty;
        }
        public static void ThumbPlace(IntPtr t, System.Drawing.Rectangle r, bool visible) { ThumbPlace(t, r, visible, 255); }
        public static void ThumbPlace(IntPtr t, System.Drawing.Rectangle r, bool visible, byte alpha)
        {
            try
            {
                var p = new DWM_THUMBNAIL_PROPERTIES
                {
                    dwFlags = 0x1 | 0x4 | 0x8 | 0x10,   // destination, opacity, visible, client area only
                    rcDestination = new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom },
                    opacity = alpha, fVisible = visible, fSourceClientAreaOnly = false
                };
                DwmUpdateThumbnailProperties(t, ref p);
            }
            catch { }
        }

        // ---------------------------------------------------------------- keeping space free (app bar)
        [StructLayout(LayoutKind.Sequential)]
        struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
        [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);

        /// <summary>Reserves a strip along one edge of the screen so maximized windows stop before the dock.
        /// Returns the strip Windows gave us. Edge: 0 left, 2 right, 3 bottom.</summary>
        public static System.Drawing.Rectangle ReserveEdge(IntPtr h, uint callbackMsg, int edge, System.Drawing.Rectangle screen, int thickness, ref bool registered)
        {
            var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = h, uCallbackMessage = callbackMsg, uEdge = (uint)edge };
            try
            {
                if (!registered) { SHAppBarMessage(0 /*ABM_NEW*/, ref d); registered = true; }
                d.rc = new RECT { Left = screen.Left, Top = screen.Top, Right = screen.Right, Bottom = screen.Bottom };
                if (edge == 0) d.rc.Right = screen.Left + thickness;
                else if (edge == 1) d.rc.Bottom = screen.Top + thickness;
                else if (edge == 2) d.rc.Left = screen.Right - thickness;
                else d.rc.Top = screen.Bottom - thickness;
                SHAppBarMessage(2 /*ABM_QUERYPOS*/, ref d);
                if (edge == 0) d.rc.Right = d.rc.Left + thickness;
                else if (edge == 1) d.rc.Bottom = d.rc.Top + thickness;
                else if (edge == 2) d.rc.Left = d.rc.Right - thickness;
                else d.rc.Top = d.rc.Bottom - thickness;
                SHAppBarMessage(3 /*ABM_SETPOS*/, ref d);
                return System.Drawing.Rectangle.FromLTRB(d.rc.Left, d.rc.Top, d.rc.Right, d.rc.Bottom);
            }
            catch { return System.Drawing.Rectangle.Empty; }
        }
        public static void ReleaseEdge(IntPtr h, ref bool registered)
        {
            if (!registered) return;
            registered = false;
            try { var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = h }; SHAppBarMessage(1 /*ABM_REMOVE*/, ref d); } catch { }
        }

        // ---------------------------------------------------------------- the Windows taskbar
        public static IntPtr Taskbar() { try { return Native.FindWindow("Shell_TrayWnd", null); } catch { return IntPtr.Zero; } }
        /// <summary>Hides or shows the Windows taskbar on every monitor.</summary>
        public static void ShowTaskbar(bool show)
        {
            if (!Native.IsWindows) return;
            try
            {
                IntPtr t = Taskbar();
                if (t != IntPtr.Zero) ShowWindow(t, show ? 5 /*SW_SHOW*/ : 0 /*SW_HIDE*/);
                IntPtr s = IntPtr.Zero;
                while ((s = Native.FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) ShowWindow(s, show ? 5 : 0);
            }
            catch { }
        }
        /// <summary>Makes the taskbar hide itself (so the work area is the whole screen), or stop hiding.</summary>
        public static void TaskbarAutoHide(bool on)
        {
            try
            {
                var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = Taskbar() };
                d.lParam = new IntPtr(on ? 1 /*ABS_AUTOHIDE*/ : 0);
                SHAppBarMessage(10 /*ABM_SETSTATE*/, ref d);
            }
            catch { }
        }
        public static bool TaskbarAutoHidden()
        {
            try { var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)) }; return ((uint)SHAppBarMessage(4 /*ABM_GETSTATE*/, ref d) & 1) != 0; }
            catch { return false; }
        }

        // ---------------------------------------------------------------- shortcuts
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr fd, uint flags);
            void GetIDList(out IntPtr ppidl); void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
            void GetHotkey(out short key); void SetHotkey(short key);
            void GetShowCmd(out int cmd); void SetShowCmd(int cmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int icon); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr hwnd, uint flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0000010b-0000-0000-C000-000000000046")]
        interface IPersistFile
        {
            void GetClassID(out Guid id); [PreserveSig] int IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string file, bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file); void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
        }
        static readonly Dictionary<string, string> linkCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> argsCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What a .lnk shortcut passes to its program ("" if nothing).</summary>
        public static string LinkArgs(string lnk)
        {
            if (!Native.IsWindows) return "";
            string s;
            if (argsCache.TryGetValue(lnk, out s)) return s;
            s = "";
            object o = null;
            try
            {
                o = new CShellLink();
                ((IPersistFile)o).Load(lnk, 0);
                var sb = new StringBuilder(2048);
                ((IShellLinkW)o).GetArguments(sb, sb.Capacity);
                s = sb.ToString();
            }
            catch { }
            finally { if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
            argsCache[lnk] = s;
            return s;
        }
        /// <summary>The program a .lnk shortcut starts, or "" (for shortcuts to Store apps or web pages).</summary>
        public static string LinkTarget(string lnk)
        {
            if (!Native.IsWindows) return "";
            string s;
            if (linkCache.TryGetValue(lnk, out s)) return s;
            s = "";
            object o = null;
            try
            {
                o = new CShellLink();
                ((IPersistFile)o).Load(lnk, 0);
                var sb = new StringBuilder(1024);
                ((IShellLinkW)o).GetPath(sb, sb.Capacity, IntPtr.Zero, 0x4 /*SLGP_RAWPATH*/);
                s = Environment.ExpandEnvironmentVariables(sb.ToString());
            }
            catch { }
            finally { if (o != null) try { Marshal.ReleaseComObject(o); } catch { } }
            linkCache[lnk] = s;
            return s;
        }
    }
}
