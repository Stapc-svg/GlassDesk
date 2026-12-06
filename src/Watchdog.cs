// GlassDesk 3.1.1 - if GlassDesk ever stops responding, write down where it was stuck and start again,
// instead of leaving a frozen dock and top bar (and a hidden taskbar) on screen.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GlassDesk
{
    internal static class Watchdog
    {
        /// <summary>What GlassDesk was doing last (written to the log if it freezes).</summary>
        public static volatile string Step = "starting";
        static Thread ui; static Control ctl;
        static int lastPong; static volatile bool waiting, done;
        const int HangMs = 12000;

        public static void Stop() { done = true; }
        public static void Start(Control c)
        {
            ui = Thread.CurrentThread; ctl = c; lastPong = Environment.TickCount;
            var t = new Thread(Loop) { IsBackground = true, Name = "GlassDesk watchdog" };
            t.Start();
        }

        static void Loop()
        {
            while (!done)
            {
                Thread.Sleep(1500);
                if (!waiting)
                {
                    waiting = true;
                    try { ctl.BeginInvoke(new Action(delegate { waiting = false; lastPong = Environment.TickCount; })); }
                    catch { return; }
                }
                else if (Environment.TickCount - lastPong > HangMs) { done = true; Report(); }
            }
        }

        static void Report()
        {
            string stack;
            try
            {
#pragma warning disable 618
                ui.Suspend();
                try { stack = new StackTrace(ui, false).ToString(); }
                finally { ui.Resume(); }
#pragma warning restore 618
            }
            catch (Exception ex) { stack = "(could not read where: " + ex.Message + ")"; }
            Program.Log(new Exception("GlassDesk stopped responding for " + HangMs / 1000 + " s. Last step: " + Step + Environment.NewLine + stack));
            try { App.RestoreTaskbar(); } catch { }

            // start again, unless it already froze a moment ago (then just close, so the PC stays usable)
            bool again = true;
            string mark = Path.Combine(Settings.Folder, "last-freeze");
            try
            {
                if (File.Exists(mark) && (DateTime.Now - File.GetLastWriteTime(mark)).TotalMinutes < 5) again = false;
                File.WriteAllText(mark, DateTime.Now.ToString("o"));
            }
            catch { }
            try { if (again) Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--after-freeze " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); } catch { }
            try { Process.GetCurrentProcess().Kill(); } catch { }
        }

        /// <summary>A GlassDesk started by the watchdog waits for the frozen one to be gone.</summary>
        public static void WaitForOld(string[] args)
        {
            int i = Array.IndexOf(args, "--after-freeze");
            if (i < 0 || i + 1 >= args.Length) return;
            int pid; if (!int.TryParse(args[i + 1], out pid)) return;
            try { using (var p = Process.GetProcessById(pid)) p.WaitForExit(10000); } catch { }
        }
    }
}
