// GlassDesk 2.5.1 - your background apps (the ones with an icon by the clock: Discord, Steam, OneDrive...)
// for the top bar, because with the taskbar hidden you can't reach them any more. Windows 11 keeps a list of
// them with a picture of each icon (Control Panel\NotifyIconSettings); Windows 10 keeps a similar list
// (TrayNotify\IconStreams). Only apps that are running right now are shown.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GlassDesk
{
    internal static class TrayApps
    {
        public class Entry { public string Exe = "", Name = "", Key = ""; public Bitmap Icon; public bool Promoted; }

        static List<Entry> list = new List<Entry>();
        static int at = -100000;
        static readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The running background apps, the ones shown by the clock first. Checked every few seconds.</summary>
        public static List<Entry> Get(App app)
        {
            if (app.Preview) return Samples();
            if (Environment.TickCount - at < 4000) return list;
            at = Environment.TickCount;
            try { list = Read(app); } catch (Exception ex) { Program.Log(ex); }
            return list;
        }

        static List<Entry> Read(App app)
        {
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { running.Add(p.ProcessName); } catch { } finally { p.Dispose(); } }
            var hidden = new HashSet<string>(app.Settings.MenuBarTrayHidden.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            string self = Path.GetFileNameWithoutExtension(System.Windows.Forms.Application.ExecutablePath);
            var found = new List<Entry>();
            var byName = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            Action<string, byte[], string, bool> add = (exe, png, tip, promoted) =>
            {
                exe = Resolve(exe);
                if (exe.Length == 0 || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
                string name = Path.GetFileNameWithoutExtension(exe);
                if (!running.Contains(name) || hidden.Contains(name) || string.Equals(name, self, StringComparison.OrdinalIgnoreCase) || string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)) return;
                // Windows keeps an entry for every version an app ever had (Store apps move to a new folder on
                // each update): one per app, the newest one that is still there
                Entry e;
                if (byName.TryGetValue(name, out e))
                {
                    e.Promoted |= promoted;
                    if (!File.Exists(e.Exe) && File.Exists(exe)) { e.Exe = exe; e.Icon = IconFor(exe, png) ?? e.Icon; }
                    return;
                }
                e = new Entry { Exe = exe, Key = name, Promoted = promoted };
                string friendly = DockApps.FriendlyName(File.Exists(exe) ? exe : name + ".exe");
                string t = (tip ?? "").Split('\n')[0].Trim();
                // names like "WhatsApp.Root" are file names, not app names: the app's own tooltip reads better
                bool poor = string.IsNullOrEmpty(friendly) || friendly.Contains(".") || string.Equals(friendly, name, StringComparison.OrdinalIgnoreCase);
                e.Name = poor && t.Length > 0 && t.Length < 40 ? t : string.IsNullOrEmpty(friendly) ? name : friendly;
                if (e.Name.EndsWith(".Root")) e.Name = e.Name.Substring(0, e.Name.Length - 5);
                e.Icon = IconFor(exe, png);
                byName[name] = e;
                found.Add(e);
            };
            // Windows 11
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                if (k != null)
                    foreach (string sub in k.GetSubKeyNames())
                        using (var s = k.OpenSubKey(sub))
                        {
                            if (s == null) continue;
                            string exe = s.GetValue("ExecutablePath") as string ?? "";
                            byte[] png = s.GetValue("IconSnapshot") as byte[];
                            string tip = s.GetValue("InitialTooltip") as string ?? "";
                            object pr = s.GetValue("IsPromoted");
                            add(exe, png, tip, pr is int && (int)pr != 0);
                        }
            // Windows 10
            if (found.Count == 0)
                foreach (string exe in Win10List()) add(exe, null, "", false);
            found.Sort((a, b) => a.Promoted != b.Promoted ? (a.Promoted ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return found;
        }

        static Bitmap IconFor(string exe, byte[] png)
        {
            string key = exe + "|" + (png == null ? 0 : png.Length);
            Bitmap b;
            if (icons.TryGetValue(key, out b)) return b;
            b = null;
            if (png != null && png.Length > 8)
                try { using (var ms = new MemoryStream(png)) using (var img = Image.FromStream(ms)) b = new Bitmap(img); } catch { b = null; }
            if (b == null && File.Exists(exe))
                try { using (var ic = Icon.ExtractAssociatedIcon(exe)) if (ic != null) b = ic.ToBitmap(); } catch { }
            icons[key] = b;
            return b;
        }

        // ---- paths: Windows writes some folders as {GUID}\rest ----
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        static string Resolve(string p)
        {
            p = (p ?? "").Trim();
            if (p.StartsWith("{") && p.IndexOf('}') > 0)
            {
                int e = p.IndexOf('}');
                try
                {
                    IntPtr ptr;
                    if (SHGetKnownFolderPath(new Guid(p.Substring(1, e - 1)), 0, IntPtr.Zero, out ptr) == 0)
                    {
                        string root = Marshal.PtrToStringUni(ptr); Marshal.FreeCoTaskMem(ptr);
                        p = root + p.Substring(e + 1);
                    }
                }
                catch { return ""; }
            }
            return Environment.ExpandEnvironmentVariables(p);
        }

        /// <summary>Windows 10's list: 1640-byte records after a 20-byte header; each starts with the path,
        /// in UTF-16 with the letters shifted by 13 (ROT13).</summary>
        static List<string> Win10List()
        {
            var l = new List<string>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\TrayNotify"))
                {
                    var data = k == null ? null : k.GetValue("IconStreams") as byte[];
                    if (data == null || data.Length < 20) return l;
                    int count = BitConverter.ToInt32(data, 12);
                    for (int i = 0; i < count; i++)
                    {
                        int o = 20 + i * 1640;
                        if (o + 528 > data.Length) break;
                        string s = Encoding.Unicode.GetString(data, o, 528);
                        int z = s.IndexOf('\0'); if (z >= 0) s = s.Substring(0, z);
                        var sb = new StringBuilder(s.Length);
                        foreach (char c in s)
                            sb.Append(c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c);
                        l.Add(sb.ToString());
                    }
                }
            }
            catch { }
            return l;
        }

        // ---- clicking one ----
        /// <summary>Brings up the app: its window if it has one, otherwise starting it again (a running app that lives
        /// by the clock opens its window when you start it again).</summary>
        public static void Open(Entry e)
        {
            try
            {
                foreach (var h in DockNative.AppWindows())
                    if (string.Equals(DockNative.ExeOf(h), e.Exe, StringComparison.OrdinalIgnoreCase)) { DockNative.Activate(h); return; }
                Process.Start(new ProcessStartInfo(e.Exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(e.Exe) });
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        public static void Forget() { at = -100000; }

        // ---- pictures for the preview ----
        static List<Entry> samples;
        static List<Entry> Samples()
        {
            if (samples != null) return samples;
            samples = new List<Entry>();
            var defs = new[] { new object[] { "Discord", Color.FromArgb(255, 88, 101, 242) }, new object[] { "Steam", Color.FromArgb(255, 23, 26, 33) }, new object[] { "OneDrive", Color.FromArgb(255, 0, 120, 212) }, new object[] { "Spotify", Color.FromArgb(255, 30, 215, 96) } };
            foreach (var d in defs)
            {
                var b = new Bitmap(32, 32);
                using (var g = Graphics.FromImage(b))
                {
                    Gfx.Setup(g);
                    Gfx.FillRound(g, (Color)d[1], new RectangleF(1, 1, 30, 30), 8);
                    var f = Gfx.F("Segoe UI", 14, FontStyle.Bold); using (var br = new SolidBrush(Color.White)) g.DrawString(((string)d[0]).Substring(0, 1), f, br, new RectangleF(0, 0, 32, 32), Gfx.Center);
                }
                samples.Add(new Entry { Name = (string)d[0], Key = (string)d[0], Icon = b, Promoted = true });
            }
            return samples;
        }
    }
}
