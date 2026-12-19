// GlassDesk 3.3 - DirectX for the liquid glass dock.
//  * GpuInfo: which graphics card this PC has, and whether it is a strong one ("high end").
//  * DxCapture: on strong PCs the picture of what is behind the dock comes from the graphics card itself
//    (DXGI desktop duplication). Windows only hands over a new picture when something on the screen changed,
//    and only the strip behind the dock is copied back, so it costs almost nothing.
// Everything is raw COM by vtable slot (the slots and struct sizes were checked against the Windows SDK headers).
// If anything fails, the dock falls back to the normal screen copy, then to the wallpaper.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    internal static class GpuInfo
    {
        public static bool Detected, HighEnd;
        public static string Name = "";
        public static long VideoMemory;

        /// <summary>Looks at the graphics cards once (a few milliseconds).</summary>
        public static void Detect()
        {
            if (Detected) return;
            Detected = true;
            if (!Native.IsWindows) return;
            IntPtr factory = IntPtr.Zero;
            try
            {
                var iid = Dx.IID_IDXGIFactory1;
                if (Dx.CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return;
                IntPtr desc = Marshal.AllocHGlobal(Dx.AdapterDescSize);
                try
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IntPtr a;
                        if (Dx.Slot<Dx.FnIndexOut>(factory, 12)(factory, i, out a) < 0 || a == IntPtr.Zero) break;   // EnumAdapters1
                        try
                        {
                            if (Dx.Slot<Dx.FnPtr>(a, 10)(a, desc) < 0) continue;                                       // GetDesc1
                            int vendor = Marshal.ReadInt32(desc, 256), flags = Marshal.ReadInt32(desc, 304);
                            long mem = Marshal.ReadIntPtr(desc, 272).ToInt64();
                            if ((flags & 2) != 0 || vendor == 0x1414) continue;    // software adapter / Microsoft Basic Render Driver
                            if (mem > VideoMemory) { VideoMemory = mem; Name = (Marshal.PtrToStringUni(desc, 128) ?? "").Trim(); }
                        }
                        finally { Dx.Release(a); }
                    }
                }
                finally { Marshal.FreeHGlobal(desc); }
                // a graphics card with its own memory (3 GB or more) and a CPU with 4+ cores
                HighEnd = VideoMemory >= 2900L * 1024 * 1024 && Environment.ProcessorCount >= 4;
            }
            catch (Exception ex) { Program.Log(ex); }
            finally { Dx.Release(factory); }
        }

        public static string Describe()
        {
            Detect();
            if (Name.Length == 0) return Lang.L("Unknown graphics card");
            return Name + "  ·  " + (VideoMemory / (1024 * 1024 * 1024.0)).ToString("0.#") + " GB";
        }
    }

    /// <summary>Raw DXGI / Direct3D 11 bits shared by the two classes.</summary>
    internal static class Dx
    {
        public static Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        public static Guid IID_IDXGIOutput1 = new Guid("00cddea8-939b-4b83-a340-a685226666cc");
        public static Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        public const int AdapterDescSize = 312, OutputDescSize = 96, FrameInfoSize = 48, DuplDescSize = 36;

        [DllImport("dxgi.dll")] public static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);
        [DllImport("d3d11.dll")]
        public static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint levels, uint sdk, out IntPtr device, out int level, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnQI(IntPtr self, ref Guid iid, out IntPtr r);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate uint FnRelease(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnIndexOut(IntPtr self, uint i, out IntPtr r);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnPtr(IntPtr self, IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void FnVoidPtr(IntPtr self, IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnPtrOut(IntPtr self, IntPtr p, out IntPtr r);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnVoid(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnAcquire(IntPtr self, uint timeout, IntPtr info, out IntPtr resource);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnCreateTex(IntPtr self, ref TexDesc d, IntPtr init, out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void FnCopyRegion(IntPtr self, IntPtr dst, uint dstSub, uint x, uint y, uint z, IntPtr src, uint srcSub, ref Box box);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int FnMap(IntPtr self, IntPtr res, uint sub, int type, uint flags, out Mapped m);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void FnUnmap(IntPtr self, IntPtr res, uint sub);

        [StructLayout(LayoutKind.Sequential)] public struct TexDesc { public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc; }
        [StructLayout(LayoutKind.Sequential)] public struct Box { public uint Left, Top, Front, Right, Bottom, Back; }
        [StructLayout(LayoutKind.Sequential)] public struct Mapped { public IntPtr Data; public uint RowPitch, DepthPitch; }

        public static T Slot<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vt = Marshal.ReadIntPtr(obj);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, slot * IntPtr.Size), typeof(T));
        }
        public static void Release(IntPtr p) { if (p != IntPtr.Zero) try { Slot<FnRelease>(p, 2)(p); } catch { } }
        public static IntPtr QI(IntPtr p, Guid iid) { IntPtr r; return Slot<FnQI>(p, 0)(p, ref iid, out r) >= 0 ? r : IntPtr.Zero; }
    }

    /// <summary>The graphics card's own copy of the screen (desktop duplication), for one monitor.
    /// Made and used on one thread only (the dock's capture thread).</summary>
    internal sealed class DxCapture : IDisposable
    {
        IntPtr adapter, output1, device, context, dupl, staging;
        Rectangle outRect;
        readonly IntPtr info = Marshal.AllocHGlobal(Dx.FrameInfoSize);
        public string Error = "";
        int lostAt;

        // Safety net: if GlassDesk dies while setting this up, the mark is still there at the next start and
        // DirectX copying stays off (the normal copy is used instead).
        static string Mark { get { return Path.Combine(Settings.Folder, "directx-copy.trying"); } }
        public static bool CrashedLastTime() { try { if (!File.Exists(Mark)) return false; File.Delete(Mark); return true; } catch { return false; } }
        bool marked;
        void Begin() { try { File.WriteAllText(Mark, DateTime.Now.ToString("s")); marked = true; } catch { } }
        void Done() { if (!marked) return; marked = false; try { File.Delete(Mark); } catch { } }

        /// <summary>Sets up the copy for the monitor that shows this rectangle. False if this PC can't.</summary>
        public bool Init(Rectangle near)
        {
            Begin();
            IntPtr factory = IntPtr.Zero;
            try
            {
                var iid = Dx.IID_IDXGIFactory1;
                if (Dx.CreateDXGIFactory1(ref iid, out factory) < 0) { Error = "no DXGI"; Done(); return false; }
                IntPtr desc = Marshal.AllocHGlobal(Dx.OutputDescSize);
                try
                {
                    for (uint a = 0; a < 16 && output1 == IntPtr.Zero; a++)
                    {
                        IntPtr ad;
                        if (Dx.Slot<Dx.FnIndexOut>(factory, 12)(factory, a, out ad) < 0 || ad == IntPtr.Zero) break;          // EnumAdapters1
                        for (uint o = 0; o < 16; o++)
                        {
                            IntPtr op;
                            if (Dx.Slot<Dx.FnIndexOut>(ad, 7)(ad, o, out op) < 0 || op == IntPtr.Zero) break;                 // EnumOutputs
                            bool keep = false;
                            try
                            {
                                if (Dx.Slot<Dx.FnPtr>(op, 7)(op, desc) >= 0)                                                     // GetDesc
                                {
                                    var r = Rectangle.FromLTRB(Marshal.ReadInt32(desc, 64), Marshal.ReadInt32(desc, 68), Marshal.ReadInt32(desc, 72), Marshal.ReadInt32(desc, 76));
                                    int rot = Marshal.ReadInt32(desc, 84);
                                    if (r.Contains(near.X + near.Width / 2, near.Y + near.Height / 2) && (rot == 0 || rot == 1))
                                    {
                                        output1 = Dx.QI(op, Dx.IID_IDXGIOutput1);
                                        if (output1 != IntPtr.Zero) { outRect = r; adapter = ad; keep = true; }
                                    }
                                }
                            }
                            finally { Dx.Release(op); }
                            if (keep) break;
                        }
                        if (adapter != ad) Dx.Release(ad);
                    }
                }
                finally { Marshal.FreeHGlobal(desc); }
                if (output1 == IntPtr.Zero) { Error = "monitor not found"; Done(); return false; }
                int level;
                int hr = Dx.D3D11CreateDevice(adapter, 0 /*UNKNOWN: use this adapter*/, IntPtr.Zero, 0, IntPtr.Zero, 0, 7 /*SDK*/, out device, out level, out context);
                if (hr < 0 || device == IntPtr.Zero || context == IntPtr.Zero) { Error = "D3D11CreateDevice 0x" + hr.ToString("X8"); Done(); return false; }
                if (!Duplicate()) { Done(); return false; }
                return true;
            }
            catch (Exception ex) { Error = ex.Message; Program.Log(ex); Done(); return false; }
            finally { Dx.Release(factory); }
        }

        bool Duplicate()
        {
            Dx.Release(dupl); dupl = IntPtr.Zero;
            int hr = Dx.Slot<Dx.FnPtrOut>(output1, 22)(output1, device, out dupl);                                           // DuplicateOutput
            if (hr < 0 || dupl == IntPtr.Zero) { dupl = IntPtr.Zero; Error = "DuplicateOutput 0x" + hr.ToString("X8"); return false; }
            IntPtr d = Marshal.AllocHGlobal(Dx.DuplDescSize);
            try
            {
                Dx.Slot<Dx.FnVoidPtr>(dupl, 7)(dupl, d);                                                                        // GetDesc
                int format = Marshal.ReadInt32(d, 16), rot = Marshal.ReadInt32(d, 28);
                // only plain 8-bit BGRA pictures that aren't turned (HDR and rotated screens use the normal copy)
                if ((format != 87 && format != 91) || (rot != 0 && rot != 1)) { Error = "format " + format + " rotation " + rot; Dx.Release(dupl); dupl = IntPtr.Zero; return false; }
            }
            finally { Marshal.FreeHGlobal(d); }
            return true;
        }

        public Rectangle Output { get { return outRect; } }
        IntPtr frameRes, frameTex;
        readonly System.Collections.Generic.Dictionary<long, IntPtr> stagings = new System.Collections.Generic.Dictionary<long, IntPtr>();

        /// <summary>Waits up to timeoutMs for a new picture of the screen. 1 = there is one (copy parts of it with Copy,
        /// then call ReleaseFrame), 0 = nothing new yet, -1 = this stopped working.</summary>
        public int AcquireFrame(int timeoutMs)
        {
            if (dupl == IntPtr.Zero)
            {
                // lost (lock screen, a game took the screen, resolution change): try again every second
                if (Environment.TickCount - lostAt < 1000) { System.Threading.Thread.Sleep(Math.Min(timeoutMs, 100)); return 0; }
                lostAt = Environment.TickCount;
                if (!Duplicate()) return Error.StartsWith("format") ? -1 : 0;
            }
            IntPtr res;
            int hr = Dx.Slot<Dx.FnAcquire>(dupl, 8)(dupl, (uint)timeoutMs, info, out res);                                     // AcquireNextFrame
            if (hr == unchecked((int)0x887A0027)) return 0;                                                                    // WAIT_TIMEOUT
            if (hr == unchecked((int)0x887A0026) || hr == unchecked((int)0x80070005)) { Dx.Release(dupl); dupl = IntPtr.Zero; lostAt = Environment.TickCount; return 0; }   // ACCESS_LOST / denied
            if (hr < 0) { Error = "AcquireNextFrame 0x" + hr.ToString("X8"); Done(); return -1; }
            frameRes = res;
            if (Marshal.ReadInt32(info, 16) == 0) { ReleaseFrame(); return 0; }   // only the mouse moved
            frameTex = Dx.QI(res, Dx.IID_ID3D11Texture2D);
            if (frameTex == IntPtr.Zero) { Error = "no texture"; ReleaseFrame(); Done(); return -1; }
            return 1;
        }

        /// <summary>Copies the part of the held picture in area into dst (area.Width × area.Height, 0xAARRGGBB).</summary>
        public bool Copy(Rectangle area, int[] dst)
        {
            if (frameTex == IntPtr.Zero) return false;
            var a = Rectangle.Intersect(area, outRect);
            if (a.Width <= 0 || a.Height <= 0) return false;
            long key = ((long)area.Width << 32) | (uint)area.Height;
            IntPtr staging;
            if (!stagings.TryGetValue(key, out staging))
            {
                if (stagings.Count > 6) { foreach (var v in stagings.Values) Dx.Release(v); stagings.Clear(); }
                var td = new Dx.TexDesc { Width = (uint)area.Width, Height = (uint)area.Height, MipLevels = 1, ArraySize = 1, Format = 87, SampleCount = 1, Usage = 3 /*STAGING*/, CpuAccess = 0x20000 /*READ*/ };
                if (Dx.Slot<Dx.FnCreateTex>(device, 5)(device, ref td, IntPtr.Zero, out staging) < 0 || staging == IntPtr.Zero) { Error = "CreateTexture2D"; return false; }
                stagings[key] = staging;
            }
            var box = new Dx.Box { Left = (uint)(a.X - outRect.X), Top = (uint)(a.Y - outRect.Y), Front = 0, Right = (uint)(a.Right - outRect.X), Bottom = (uint)(a.Bottom - outRect.Y), Back = 1 };
            Dx.Slot<Dx.FnCopyRegion>(context, 46)(context, staging, 0, (uint)(a.X - area.X), (uint)(a.Y - area.Y), 0, frameTex, 0, ref box);   // CopySubresourceRegion
            Dx.Mapped m;
            if (Dx.Slot<Dx.FnMap>(context, 14)(context, staging, 0, 1 /*READ*/, 0, out m) < 0) return false;                       // Map
            try
            {
                for (int y = a.Y - area.Y; y < a.Bottom - area.Y; y++)
                    Marshal.Copy(new IntPtr(m.Data.ToInt64() + (long)y * m.RowPitch + (a.X - area.X) * 4), dst, y * area.Width + (a.X - area.X), a.Width);
            }
            finally { Dx.Slot<Dx.FnUnmap>(context, 15)(context, staging, 0); }                                                 // Unmap
            Done();   // it worked once: no crash to fear from here on
            return true;
        }

        public void ReleaseFrame()
        {
            Dx.Release(frameTex); frameTex = IntPtr.Zero;
            if (frameRes != IntPtr.Zero) { Dx.Release(frameRes); frameRes = IntPtr.Zero; if (dupl != IntPtr.Zero) Dx.Slot<Dx.FnVoid>(dupl, 14)(dupl); }      // ReleaseFrame
        }

        public void Dispose()
        {
            ReleaseFrame();
            foreach (var v in stagings.Values) Dx.Release(v); stagings.Clear();
            Dx.Release(staging); Dx.Release(dupl); Dx.Release(context); Dx.Release(device); Dx.Release(output1); Dx.Release(adapter);
            staging = dupl = context = device = output1 = adapter = IntPtr.Zero;
            Marshal.FreeHGlobal(info);
            Done();
        }
    }
}
