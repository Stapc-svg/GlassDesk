// GlassDesk - Native Windows API calls (kept small; everything is optional and guarded)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    internal static class Native
    {
        public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        /// <summary>The real Windows build number. Environment.OSVersion lies (says Windows 8, build 9200)
        /// to apps without a compatibility manifest, which silently switched off dark title bars,
        /// rounded corners and Acrylic on Windows 10/11, so ask ntdll directly.</summary>
        public static readonly int WinBuild = RealBuild();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OSVERSIONINFOEX { public int dwOSVersionInfoSize, dwMajorVersion, dwMinorVersion, dwBuildNumber, dwPlatformId; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szCSDVersion; public ushort wServicePackMajor, wServicePackMinor, wSuiteMask; public byte wProductType, wReserved; }
        [DllImport("ntdll.dll")] static extern int RtlGetVersion(ref OSVERSIONINFOEX v);
        static int RealBuild()
        {
            if (!IsWindows) return 0;
            try { var v = new OSVERSIONINFOEX(); v.dwOSVersionInfoSize = Marshal.SizeOf(v); if (RtlGetVersion(ref v) == 0 && v.dwBuildNumber > 0) return v.dwBuildNumber; } catch { }
            return Environment.OSVersion.Version.Build;
        }

        // ---------- Layered windows ----------
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        public const int ULW_ALPHA = 2;
        public const byte AC_SRC_OVER = 0, AC_SRC_ALPHA = 1;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool UpdateLayeredAlpha(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, IntPtr psize, IntPtr hdcSrc, IntPtr pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        /// <summary>Changes only a layered window's overall opacity, without drawing it again (cheap enough to animate).</summary>
        public static void SetLayeredAlpha(IntPtr hwnd, byte alpha)
        {
            if (!IsWindows) return;
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = AC_SRC_ALPHA };
            try { UpdateLayeredAlpha(hwnd, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, ULW_ALPHA); } catch { }
        }
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
        [DllImport("gdi32.dll")] public static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);

        // ---------- Blur behind (Windows 10 / 11) ----------
        [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int AccentState, AccentFlags, GradientColor, AnimationId; }
        [StructLayout(LayoutKind.Sequential)] struct WinCompAttrData { public int Attribute; public IntPtr Data; public int SizeOfData; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WinCompAttrData data);

        public static void SetBlur(IntPtr hwnd, bool on) { SetGlass(hwnd, on ? 3 : 0, 0); }

        /// <summary>Acrylic (the Start menu's frosted glass) needs Windows 10 version 1803 or newer.</summary>
        public static bool AcrylicSupported { get { return IsWindows && WinBuild >= 17134; } }

        /// <summary>mode: 0 = none, 3 = light blur, 4 = acrylic frosted glass. tintAbgr = acrylic tint as 0xAABBGGRR.</summary>
        public static void SetGlass(IntPtr hwnd, int mode, int tintAbgr)
        {
            if (!IsWindows || WinBuild < 10240) return;
            if (mode == 4 && !AcrylicSupported) mode = 3;
            try
            {
                var accent = new AccentPolicy { AccentState = mode, GradientColor = mode == 4 ? tintAbgr : 0 };
                int size = Marshal.SizeOf(accent);
                IntPtr p = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(accent, p, false);
                    var data = new WinCompAttrData { Attribute = 19, Data = p, SizeOfData = size };
                    SetWindowCompositionAttribute(hwnd, ref data);
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            catch { }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static void SetDarkTitleBar(IntPtr hwnd, bool dark)
        {
            if (!IsWindows || WinBuild < 17763) return;
            try { int v = dark ? 1 : 0; if (DwmSetWindowAttribute(hwnd, 20, ref v, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref v, 4); } catch { }
        }
        /// <summary>Colors the title bar to match the theme (Windows 11), with a dark/light fallback for Windows 10.</summary>
        public static void ThemeTitleBar(IntPtr hwnd, bool dark, System.Drawing.Color caption, System.Drawing.Color text)
        {
            SetDarkTitleBar(hwnd, dark);
            if (!IsWindows || WinBuild < 22000) return;
            try
            {
                int c = caption.R | (caption.G << 8) | (caption.B << 16); DwmSetWindowAttribute(hwnd, 35, ref c, 4);
                int t = text.R | (text.G << 8) | (text.B << 16); DwmSetWindowAttribute(hwnd, 36, ref t, 4);
            }
            catch { }
        }
        public static void SetRoundCorners(IntPtr hwnd)
        {
            if (!IsWindows || WinBuild < 22000) return;
            try { int v = 2; DwmSetWindowAttribute(hwnd, 33, ref v, 4); } catch { }
        }

        // ---------- Window placement ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1), HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
        /// <summary>Changes a scrolled panel's position with drawing switched off, then repaints it all at once.
        /// Windows otherwise copies the old pixels up and down while scrolling, which leaves smeared, doubled rows.</summary>
        public static void ScrollWithoutSmear(System.Windows.Forms.ScrollableControl c, int y)
        {
            if (!IsWindows || !c.IsHandleCreated) { c.AutoScrollPosition = new System.Drawing.Point(0, y); c.Invalidate(true); return; }
            SendMessage(c.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);          // WM_SETREDRAW off
            c.AutoScrollPosition = new System.Drawing.Point(0, y);
            SendMessage(c.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);        // WM_SETREDRAW on
            RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100);   // invalidate, erase, all children, update now
        }
        [DllImport("user32.dll", EntryPoint = "SetWindowLong")] static extern int SetWindowLong32(IntPtr h, int idx, int v);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] static extern IntPtr SetWindowLongPtr64(IntPtr h, int idx, IntPtr v);
        public static void SetOwner(IntPtr h, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(h, -8, owner); else SetWindowLong32(h, -8, owner.ToInt32());
        }
        public static IntPtr DesktopOwner()
        {
            if (!IsWindows) return IntPtr.Zero;
            try { return FindWindow("Progman", null); } catch { return IntPtr.Zero; }
        }

        // Windows desktop icons (the SysListView32 inside SHELLDLL_DefView)
        static IntPtr DesktopListView(out IntPtr defView)
        {
            defView = IntPtr.Zero;
            IntPtr progman = FindWindow("Progman", null);
            defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            IntPtr worker = IntPtr.Zero;
            while (defView == IntPtr.Zero)
            {
                worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                if (worker == IntPtr.Zero) break;
                defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
            }
            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }
        /// <summary>True when an icon on the Windows desktop is selected (so a double-click there opened it).</summary>
        public static bool DesktopIconSelected()
        {
            if (!IsWindows) return false;
            try
            {
                IntPtr defView; IntPtr lv = DesktopListView(out defView);
                if (lv == IntPtr.Zero || !IsWindowVisible(lv)) return false;
                return SendMessage(lv, 0x1032 /* LVM_GETSELECTEDCOUNT */, IntPtr.Zero, IntPtr.Zero).ToInt64() > 0;
            }
            catch { return false; }
        }
        public static void SetDesktopIconsVisible(bool visible)
        {
            if (!IsWindows) return;
            try
            {
                IntPtr defView;
                IntPtr lv = DesktopListView(out defView);
                if (lv == IntPtr.Zero) return;
                if (IsWindowVisible(lv) != visible) SendMessage(defView, 0x111, new IntPtr(0x7402), IntPtr.Zero); // toggle
            }
            catch { }
        }

        // ---------- System info (very cheap calls) ----------
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        public static bool Memory(out ulong total, out ulong avail)
        {
            total = avail = 0;
            if (!IsWindows) return false;
            try
            {
                var m = new MEMORYSTATUSEX(); m.dwLength = (uint)Marshal.SizeOf(m);
                if (!GlobalMemoryStatusEx(ref m)) return false;
                total = m.ullTotalPhys; avail = m.ullAvailPhys; return true;
            }
            catch { return false; }
        }

        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        /// <summary>True when a full-screen game / presentation / video is running.</summary>
        public static bool FullScreenAppRunning()
        {
            if (!IsWindows) return false;
            try { int s; if (SHQueryUserNotificationState(out s) == 0) return s == 2 || s == 3 || s == 4; } catch { }
            return false;
        }

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        public static void TrimMemory()
        {
            try { GC.Collect(); GC.WaitForPendingFinalizers(); if (IsWindows) SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); } catch { }
        }

        // ---------- Hotkey ----------
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);

        // ---------- DPI ----------
        [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int v);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        public static void MakeDpiAware()
        {
            if (!IsWindows) return;
            try { if (SetProcessDpiAwareness(1) == 0) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        // ---------- Shell icons ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon; public int iIcon; public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageList
        {
            [PreserveSig] int Add(IntPtr a, IntPtr b, ref int c);
            [PreserveSig] int ReplaceIcon(int i, IntPtr h, ref int c);
            [PreserveSig] int SetOverlayImage(int a, int b);
            [PreserveSig] int Replace(int i, IntPtr a, IntPtr b);
            [PreserveSig] int AddMasked(IntPtr a, int b, ref int c);
            [PreserveSig] int Draw(IntPtr p);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, ref IntPtr icon);
        }
        [DllImport("shell32.dll", EntryPoint = "#727")]
        static extern int SHGetImageList(int list, ref Guid riid, out IImageList ppv);

        /// <summary>Returns the shell icon of a file/folder as a 48px bitmap (falls back to 32px).</summary>
        // ---------- sharp, large icons (the same ones File Explorer uses for "Large icons") ----------
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, out BITMAP bm);

        /// <summary>A crisp icon at the given size, with transparency and without the shortcut-arrow box. Null if Windows can't give one.</summary>
        static Bitmap GetLargeIcon(string path, int size)
        {
            IShellItemImageFactory f = null; IntPtr hbm = IntPtr.Zero;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                // 0x4 = icon only (not a photo thumbnail), 0x1 = allow a bigger image scaled down
                if (f.GetImage(new SIZE(size, size), 0x4 | 0x1, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                BITMAP bm;
                if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmBits == IntPtr.Zero || bm.bmBitsPixel != 32) return null;
                int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
                var outp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                var data = outp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    int srcRow = bm.bmHeight > 0 ? h - 1 - y : y;   // positive height = stored bottom-up
                    Marshal.Copy(new IntPtr(bm.bmBits.ToInt64() + (long)srcRow * bm.bmWidthBytes), row, 0, row.Length);
                    Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row.Length);
                }
                outp.UnlockBits(data);
                return outp;
            }
            catch { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (f != null) try { Marshal.ReleaseComObject(f); } catch { }
            }
        }

        public static Bitmap GetShellIcon(string path)
        {
            if (!IsWindows) return null;
            Bitmap big = GetLargeIcon(path, 96);
            if (big != null) return big;
            try
            {
                const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0;
                var info = new SHFILEINFO();
                SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
                IntPtr h = info.hIcon;
                if (h == IntPtr.Zero) return null;
                Bitmap bmp;
                using (var ic = Icon.FromHandle(h)) bmp = ic.ToBitmap();
                DestroyIcon(h);
                return bmp;
            }
            catch { return null; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom, pTo; public ushort fFlags;
            public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        /// <summary>Moves a file or folder to the Recycle Bin.</summary>
        public static bool RecycleFile(string path)
        {
            try
            {
                var op = new SHFILEOPSTRUCT { wFunc = 3 /*FO_DELETE*/, pFrom = path + "\0\0", fFlags = 0x40 | 0x10 | 0x4 /*ALLOWUNDO|NOCONFIRMATION|SILENT*/ };
                return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
            }
            catch { return false; }
        }

        /// <summary>Moves or copies files with the normal Windows progress / conflict UI (undo-able with Ctrl+Z in Explorer).</summary>
        public static bool ShellTransfer(IntPtr owner, string[] paths, string destDir, bool copy)
        {
            try
            {
                var from = new System.Text.StringBuilder();
                foreach (string p in paths) from.Append(p).Append('\0');
                from.Append('\0');
                var op = new SHFILEOPSTRUCT
                {
                    hwnd = owner, wFunc = copy ? 2u : 1u /*FO_COPY : FO_MOVE*/, pFrom = from.ToString(), pTo = destDir + "\0\0",
                    fFlags = 0x40 | 0x8 | 0x200 /*ALLOWUNDO | RENAMEONCOLLISION | NOCONFIRMMKDIR*/
                };
                return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHSTOCKICONINFO
        {
            public uint cbSize; public IntPtr hIcon; public int iSysIconIndex, iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
        }
        [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(uint siid, uint flags, ref SHSTOCKICONINFO info);
        /// <summary>A built-in Windows icon (31 = empty Recycle Bin, 32 = full Recycle Bin).</summary>
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHDefExtractIcon(string file, int index, uint flags, out IntPtr large, out IntPtr small, uint sizes);
        public static Bitmap GetStockIcon(uint id)
        {
            if (!IsWindows) return null;
            // (3.2.6) big and sharp: where Windows keeps the icon, then that icon at 256 px
            try
            {
                var loc = new SHSTOCKICONINFO(); loc.cbSize = (uint)Marshal.SizeOf(loc);
                if (SHGetStockIconInfo(id, 0 /*SHGSI_ICONLOCATION*/, ref loc) == 0 && !string.IsNullOrEmpty(loc.szPath))
                {
                    IntPtr big, small;
                    if (SHDefExtractIcon(loc.szPath, loc.iIcon, 0, out big, out small, 256u | (16u << 16)) == 0 && big != IntPtr.Zero)
                    {
                        Bitmap bmp;
                        using (var ic = Icon.FromHandle(big)) bmp = ic.ToBitmap();
                        DestroyIcon(big); if (small != IntPtr.Zero) DestroyIcon(small);
                        if (bmp.Width >= 48) return bmp;
                        bmp.Dispose();
                    }
                }
            }
            catch { }
            try
            {
                var info = new SHSTOCKICONINFO(); info.cbSize = (uint)Marshal.SizeOf(info);
                if (SHGetStockIconInfo(id, 0x100 /*SHGSI_ICON*/, ref info) != 0 || info.hIcon == IntPtr.Zero) return null;
                Bitmap bmp;
                using (var ic = Icon.FromHandle(info.hIcon)) bmp = ic.ToBitmap();
                DestroyIcon(info.hIcon);
                return bmp;
            }
            catch { return null; }
        }

        [StructLayout(LayoutKind.Sequential)] struct SHQUERYRBINFO64 { public int cbSize; public long i64Size, i64NumItems; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct SHQUERYRBINFO32 { public int cbSize; public long i64Size, i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int SHQueryRecycleBin64(string root, ref SHQUERYRBINFO64 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int SHQueryRecycleBin32(string root, ref SHQUERYRBINFO32 info);
        /// <summary>Items in the bin for one drive ("C:\\") or all drives (null); -1 if Windows refused.</summary>
        static long BinItems(string root)
        {
            if (IntPtr.Size == 8)
            {
                var q = new SHQUERYRBINFO64(); q.cbSize = Marshal.SizeOf(q);
                return SHQueryRecycleBin64(root, ref q) == 0 ? q.i64NumItems : -1;
            }
            var q32 = new SHQUERYRBINFO32(); q32.cbSize = Marshal.SizeOf(q32);
            return SHQueryRecycleBin32(root, ref q32) == 0 ? q32.i64NumItems : -1;
        }
        public static bool RecycleBinFull()
        {
            if (!IsWindows) return false;
            try
            {
                long all = BinItems(null);
                if (all > 0) return true;
                // Asking for "all drives" fails or says 0 on some PCs (a card reader, an unplugged or
                // network drive in the list), so also ask each local drive on its own.
                foreach (var d in System.IO.DriveInfo.GetDrives())
                {
                    try
                    {
                        if ((d.DriveType != System.IO.DriveType.Fixed && d.DriveType != System.IO.DriveType.Removable) || !d.IsReady) continue;
                        if (BinItems(d.RootDirectory.FullName) > 0) return true;
                    }
                    catch { }
                }
                // Last resort: look in the bin folders themselves. Windows keeps a "$I…" file for every
                // deleted item in X:\$Recycle.Bin\<your account id>.
                foreach (string dir in RecycleBinFolders())
                    try { if (System.IO.Directory.GetFiles(dir, "$I*").Length > 0) return true; } catch { }
                return false;
            }
            catch { return false; }
        }

        /// <summary>This account's Recycle Bin folder on every local drive that has one.</summary>
        public static List<string> RecycleBinFolders()
        {
            var list = new List<string>();
            if (!IsWindows) return list;
            string sid = null;
            try { sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; } catch { }
            if (sid == null) return list;
            foreach (var d in System.IO.DriveInfo.GetDrives())
                try
                {
                    if ((d.DriveType != System.IO.DriveType.Fixed && d.DriveType != System.IO.DriveType.Removable) || !d.IsReady) continue;
                    string dir = System.IO.Path.Combine(d.RootDirectory.FullName, "$Recycle.Bin", sid);
                    if (System.IO.Directory.Exists(dir)) list.Add(dir);
                }
                catch { }
            return list;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        public static void EmptyRecycleBin(IntPtr owner) { try { SHEmptyRecycleBin(owner, null, 0); } catch { } }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool SHObjectProperties(IntPtr hwnd, int type, string obj, string page);
        public static void ShowProperties(string path)
        {
            try { SHObjectProperties(IntPtr.Zero, 2, path, null); } catch { }
        }

        public static bool AppsUseLightTheme()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }
    }
}
