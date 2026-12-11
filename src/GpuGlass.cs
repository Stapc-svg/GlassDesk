using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>
    /// 3.2 "DirectX glass" for strong PCs. Windows' composition engine (Windows.UI.Composition, which runs on
    /// DirectX on the graphics card) takes what is behind a window, blurs it more and makes its colors richer, like a
    /// Mac. GlassDesk never sees those pixels: the "host backdrop" stays inside Windows. Everything here is done through
    /// raw COM, with the interface layouts read from Windows' own metadata (Windows.UI.winmd), so it works with the
    /// .NET 4.5 compiler GlassDesk uses. If anything fails, it returns null and the normal Windows blur is used.
    /// </summary>
    internal static class GpuGlass
    {
        public static bool Wanted;                // Settings.DockGpuGlass
        public static int Gen;                    // bumped when the setting changes, so blur windows rebuild
        static bool tried, ok;
        static IntPtr compositor, interop, factory, dqController;
        public static string LastError = "";

        // Safety net: a mark is written while setting up. If GlassDesk dies in the middle, the mark is still there at the
        // next start, and DirectX glass turns itself off (CheckLastRun) instead of crashing again.
        static string Mark { get { return System.IO.Path.Combine(Settings.Folder, "gpuglass.trying"); } }
        static void Begin() { try { System.IO.File.WriteAllText(Mark, DateTime.Now.ToString("s")); } catch { } }
        static void Done() { try { System.IO.File.Delete(Mark); } catch { } }
        /// <summary>At start: true if DirectX glass crashed GlassDesk last time (then it is turned off).</summary>
        public static bool CheckLastRun() { try { if (!System.IO.File.Exists(Mark)) return false; Done(); return true; } catch { return false; } }

        // ---- interface ids (from Windows.UI.winmd / Windows.Graphics.winmd / Windows.Foundation.winmd) ----
        static Guid IID_ICompositor3 = new Guid("c9dd8ef0-6eb1-4e3c-a658-675d9c64d4ab");
        static Guid IID_ICompositorDesktopInterop = new Guid("29e691fa-4567-4dca-b319-d0f207eb6807");
        static Guid IID_ICompositionTarget = new Guid("a1bea8ba-d726-4663-8129-6b5e7927ffa6");
        static Guid IID_IVisual = new Guid("117e202d-a859-4c89-873b-c2aa566788e3");
        static Guid IID_IVisual2 = new Guid("3052b611-56c3-4c3e-8bf3-f6e1ad473f06");
        static Guid IID_ICompositionBrush = new Guid("ab0d7608-30c0-40e9-b568-b60a6bd1fb46");
        static Guid IID_ICompositionEffectBrush = new Guid("bf7f795e-83cc-44bf-a447-3e3c071789ec");
        static Guid IID_ICompositionEffectSourceParameterFactory = new Guid("b3d9f276-aba3-4724-acf3-d0397464db1c");
        static Guid IID_IGraphicsEffectSource = new Guid("2d8f9ddc-4339-4eb9-9216-f9deb75658a2");
        static Guid IID_IGraphicsEffect = new Guid("cb51c0ce-8fe6-4636-b202-861faa07d8f3");
        static Guid IID_IGraphicsEffectD2D1Interop = new Guid("2fc57384-a068-44d7-a331-30982fcf7177");
        static Guid IID_IPropertyValueStatics = new Guid("629bdbc8-d932-4ff4-96b9-8d96c5c1e858");
        static Guid IID_IClosable = new Guid("30d5a829-7fa4-4026-83bb-d75bae4ea99e");
        static Guid IID_IUnknown = new Guid("00000000-0000-0000-c000-000000000046");
        static Guid IID_IInspectable = new Guid("af86e2e0-b12d-4c6a-9c5a-d7aa65101e90");
        static Guid CLSID_D2D1GaussianBlur = new Guid("1feb6d69-2fe6-4ac9-8c58-1d7f93e7a6a5");
        static Guid CLSID_D2D1Saturation = new Guid("5cb2d9cf-327d-459f-a0ce-40c0b2086bf7");

        // ---- native ----
        [DllImport("combase.dll")] static extern int RoActivateInstance(IntPtr classId, out IntPtr instance);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int len, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct DQOptions { public int dwSize, threadType, apartmentType; }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(DQOptions o, out IntPtr controller);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [StructLayout(LayoutKind.Sequential)] struct Vector2 { public float X, Y; }

        // ---- calling COM methods by vtable slot ----
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnOut(IntPtr self, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnIn(IntPtr self, IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnInOut(IntPtr self, IntPtr value, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnInIn(IntPtr self, IntPtr a, IntPtr b);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnVec2(IntPtr self, Vector2 v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnSingle(IntPtr self, float v, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnUInt(IntPtr self, uint v, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnTarget(IntPtr self, IntPtr hwnd, int topmost, out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FnVoid(IntPtr self);

        static T Slot<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vt = Marshal.ReadIntPtr(obj);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, slot * IntPtr.Size), typeof(T));
        }
        static void Check(int hr, string what) { if (hr < 0) throw new Exception(what + " failed: 0x" + hr.ToString("X8")); }
        static IntPtr QI(IntPtr obj, Guid iid, string what)
        {
            IntPtr r; Check(Marshal.QueryInterface(obj, ref iid, out r), what); return r;
        }
        static void Rel(ref IntPtr p) { if (p != IntPtr.Zero) { try { Marshal.Release(p); } catch { } p = IntPtr.Zero; } }
        static IntPtr HS(string s) { IntPtr h; Check(WindowsCreateString(s, s.Length, out h), "string"); return h; }

        static bool Ensure()
        {
            if (tried) return ok;
            tried = true;
            Begin();
            try
            {
                if (Environment.OSVersion.Version.Major < 10) throw new Exception("needs Windows 10 or 11");
                // composition on a desktop (non-UWP) thread needs a dispatcher queue on that thread
                var o = new DQOptions { dwSize = Marshal.SizeOf(typeof(DQOptions)), threadType = 2 /*current thread*/, apartmentType = 2 /*STA*/ };
                CreateDispatcherQueueController(o, out dqController);   // fails harmlessly if the thread already has one
                IntPtr cls = HS("Windows.UI.Composition.Compositor");
                try { Check(RoActivateInstance(cls, out compositor), "Compositor"); } finally { WindowsDeleteString(cls); }
                interop = QI(compositor, IID_ICompositorDesktopInterop, "desktop interop");
                factory = MakeFactory();
                ok = true;
            }
            catch (Exception ex) { LastError = ex.Message; Program.Log(ex); ok = false; }
            Done();
            return ok;
        }

        // The glass recipe: what's behind (Windows' own soft blur) → blurred a bit more → much richer colors (Mac "vibrancy").
        static IntPtr MakeFactory()
        {
            IntPtr cls = HS("Windows.UI.Composition.CompositionEffectSourceParameter"), pf, src, srcAsSource;
            try { Check(RoGetActivationFactory(cls, ref IID_ICompositionEffectSourceParameterFactory, out pf), "source factory"); } finally { WindowsDeleteString(cls); }
            IntPtr name = HS("backdrop");
            try { Check(Slot<FnInOut>(pf, 6)(pf, name, out src), "source"); } finally { WindowsDeleteString(name); Rel(ref pf); }
            srcAsSource = QI(src, IID_IGraphicsEffectSource, "source as effect source"); Rel(ref src);

            IntPtr pvcls = HS("Windows.Foundation.PropertyValue"), pv;
            try { Check(RoGetActivationFactory(pvcls, ref IID_IPropertyValueStatics, out pv), "PropertyValue"); } finally { WindowsDeleteString(pvcls); }
            Func<float, IntPtr> F = v => { IntPtr r; Check(Slot<FnSingle>(pv, 14)(pv, v, out r), "float"); return r; };
            Func<uint, IntPtr> U = v => { IntPtr r; Check(Slot<FnUInt>(pv, 11)(pv, v, out r), "uint"); return r; };

            var blur = new Effect("Blur", CLSID_D2D1GaussianBlur,
                new[] { F(14f) /*standard deviation*/, U(1) /*balanced*/, U(1) /*hard edges*/ }, new[] { srcAsSource });
            var sat = new Effect("Vibrancy", CLSID_D2D1Saturation, new[] { F(1.9f) }, new[] { blur.Main });
            Rel(ref pv);
            IntPtr f;
            Check(Slot<FnInOut>(compositor, 11)(compositor, sat.Main, out f), "effect factory");   // ICompositor.CreateEffectFactory
            return f;
        }

        /// <summary>One window's glass. Null when DirectX glass can't run here (the caller then uses the normal blur).</summary>
        public sealed class Glass : IDisposable
        {
            IntPtr target, visual, brush, backdrop;
            internal Glass(IntPtr t, IntPtr v, IntPtr b, IntPtr bd) { target = t; visual = v; brush = b; backdrop = bd; }
            public void Dispose()
            {
                try { IntPtr c; var iid = IID_IClosable; if (target != IntPtr.Zero && Marshal.QueryInterface(target, ref iid, out c) == 0) { Slot<FnVoid>(c, 6)(c); Marshal.Release(c); } } catch { }
                Rel(ref visual); Rel(ref brush); Rel(ref backdrop); Rel(ref target);
            }
        }

        public static Glass Attach(IntPtr hwnd)
        {
            if (!Wanted || !Native.IsWindows || !Ensure()) return null;
            Begin();
            IntPtr target = IntPtr.Zero, sprite = IntPtr.Zero, visual = IntPtr.Zero, visual2 = IntPtr.Zero, brush = IntPtr.Zero, effBrush = IntPtr.Zero,
                   c3 = IntPtr.Zero, backdrop = IntPtr.Zero, backdropBrush = IntPtr.Zero, brushI = IntPtr.Zero, ct = IntPtr.Zero;
            try
            {
                int on = 1; DwmSetWindowAttribute(hwnd, 17 /*DWMWA_USE_HOSTBACKDROPBRUSH (Windows 11)*/, ref on, 4);
                Check(Slot<FnTarget>(interop, 3)(interop, hwnd, 1, out target), "window target");
                Check(Slot<FnOut>(compositor, 22)(compositor, out sprite), "sprite");                // CreateSpriteVisual
                visual2 = QI(sprite, IID_IVisual2, "visual2");
                Check(Slot<FnVec2>(visual2, 11)(visual2, new Vector2 { X = 1, Y = 1 }), "size");      // RelativeSizeAdjustment = fill the window
                Check(Slot<FnOut>(factory, 6)(factory, out brush), "brush");                          // CreateBrush
                effBrush = QI(brush, IID_ICompositionEffectBrush, "effect brush");
                c3 = QI(compositor, IID_ICompositor3, "compositor3");
                Check(Slot<FnOut>(c3, 6)(c3, out backdrop), "backdrop");                             // CreateHostBackdropBrush
                backdropBrush = QI(backdrop, IID_ICompositionBrush, "backdrop brush");
                IntPtr name = HS("backdrop");
                try { Check(Slot<FnInIn>(effBrush, 7)(effBrush, name, backdropBrush), "set source"); } finally { WindowsDeleteString(name); }
                brushI = QI(brush, IID_ICompositionBrush, "brush");
                Check(Slot<FnIn>(sprite, 7)(sprite, brushI), "put brush");                             // ISpriteVisual.put_Brush
                visual = QI(sprite, IID_IVisual, "visual");
                ct = QI(target, IID_ICompositionTarget, "target");
                Check(Slot<FnIn>(ct, 7)(ct, visual), "root");                                         // ICompositionTarget.put_Root
                var g = new Glass(target, sprite, brush, backdrop);
                target = sprite = brush = backdrop = IntPtr.Zero;
                return g;
            }
            catch (Exception ex) { LastError = ex.Message; Program.Log(ex); return null; }
            finally
            {
                Done();
                Rel(ref visual2); Rel(ref effBrush); Rel(ref c3); Rel(ref backdropBrush); Rel(ref brushI); Rel(ref visual); Rel(ref ct);
                Rel(ref target); Rel(ref sprite); Rel(ref brush); Rel(ref backdrop);
            }
        }

        // ---- a Direct2D effect description, as the COM object Windows asks for (IGraphicsEffect + IGraphicsEffectD2D1Interop) ----
        sealed class Effect
        {
            static readonly Dictionary<IntPtr, Effect> objs = new Dictionary<IntPtr, Effect>();
            static readonly List<object> keep = new List<object>();
            static IntPtr mainVt, interopVt;
            public readonly IntPtr Main, Interop;
            readonly string name; readonly Guid clsid; readonly IntPtr[] props, sources;

            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QIFn(IntPtr self, ref Guid iid, out IntPtr ppv);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint RefFn(IntPtr self);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int IidsFn(IntPtr self, out uint count, out IntPtr iids);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PtrOutFn(IntPtr self, out IntPtr p);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int IntOutFn(IntPtr self, out int v);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int PtrInFn(IntPtr self, IntPtr p);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GuidOutFn(IntPtr self, out Guid g);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MapFn(IntPtr self, IntPtr name, out uint index, out int mapping);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int UIntOutFn(IntPtr self, out uint v);
            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int IndexOutFn(IntPtr self, uint index, out IntPtr p);

            public Effect(string name, Guid clsid, IntPtr[] props, IntPtr[] sources)
            {
                this.name = name; this.clsid = clsid; this.props = props; this.sources = sources;
                if (mainVt == IntPtr.Zero) BuildVtables();
                Main = Marshal.AllocHGlobal(IntPtr.Size * 2); Marshal.WriteIntPtr(Main, mainVt);
                Interop = Marshal.AllocHGlobal(IntPtr.Size * 2); Marshal.WriteIntPtr(Interop, interopVt);
                lock (objs) { objs[Main] = this; objs[Interop] = this; }    // lives as long as GlassDesk (a handful of tiny objects)
            }
            static Effect Of(IntPtr p) { Effect e; lock (objs) objs.TryGetValue(p, out e); return e; }

            static IntPtr Table(params Delegate[] fns)
            {
                IntPtr t = Marshal.AllocHGlobal(IntPtr.Size * fns.Length);
                for (int i = 0; i < fns.Length; i++) { keep.Add(fns[i]); Marshal.WriteIntPtr(t, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(fns[i])); }
                return t;
            }
            static void BuildVtables()
            {
                QIFn qi = (IntPtr self, ref Guid iid, out IntPtr ppv) =>
                {
                    ppv = IntPtr.Zero; var e = Of(self); if (e == null) return unchecked((int)0x80004002);
                    if (iid == IID_IUnknown || iid == IID_IInspectable || iid == IID_IGraphicsEffect || iid == IID_IGraphicsEffectSource) ppv = e.Main;
                    else if (iid == IID_IGraphicsEffectD2D1Interop) ppv = e.Interop;
                    else return unchecked((int)0x80004002);   // E_NOINTERFACE
                    return 0;
                };
                RefFn add = self => 1, rel = self => 1;      // never freed, so counting isn't needed
                IidsFn iids = (IntPtr self, out uint n, out IntPtr p) => { n = 0; p = IntPtr.Zero; return 0; };
                PtrOutFn className = (IntPtr self, out IntPtr h) => { h = IntPtr.Zero; return 0; };
                IntOutFn trust = (IntPtr self, out int t) => { t = 0; return 0; };
                PtrOutFn getName = (IntPtr self, out IntPtr h) => { h = IntPtr.Zero; var e = Of(self); return e == null ? 0 : WindowsCreateString(e.name, e.name.Length, out h); };
                PtrInFn putName = (self, h) => 0;
                mainVt = Table(qi, add, rel, iids, className, trust, getName, putName);

                GuidOutFn id = (IntPtr self, out Guid g) => { var e = Of(self); g = e == null ? Guid.Empty : e.clsid; return 0; };
                MapFn map = (IntPtr self, IntPtr n, out uint index, out int mapping) => { index = 0; mapping = 0; return unchecked((int)0x80070057); };
                UIntOutFn propCount = (IntPtr self, out uint n) => { var e = Of(self); n = e == null ? 0u : (uint)e.props.Length; return 0; };
                IndexOutFn prop = (IntPtr self, uint i, out IntPtr p) =>
                {
                    p = IntPtr.Zero; var e = Of(self); if (e == null || i >= e.props.Length) return unchecked((int)0x80070057);
                    p = e.props[i]; Marshal.AddRef(p); return 0;
                };
                IndexOutFn source = (IntPtr self, uint i, out IntPtr p) =>
                {
                    p = IntPtr.Zero; var e = Of(self); if (e == null || i >= e.sources.Length) return unchecked((int)0x80070057);
                    p = e.sources[i]; Marshal.AddRef(p); return 0;
                };
                UIntOutFn sourceCount = (IntPtr self, out uint n) => { var e = Of(self); n = e == null ? 0u : (uint)e.sources.Length; return 0; };
                interopVt = Table(qi, add, rel, id, map, propCount, prop, source, sourceCount);
            }
        }
    }
}
