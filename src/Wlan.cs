using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GlassDesk
{
    /// <summary>
    /// (3.2) The Wi-Fi networks around you, for the menu bar's Wi-Fi list. Uses Windows' Wi-Fi API (wlanapi.dll).
    /// Connecting only uses networks Windows already knows (a saved profile); for a new one, Windows' own panel
    /// opens and asks for the password, so GlassDesk never handles Wi-Fi passwords.
    /// </summary>
    internal static class Wlan
    {
        public class Net { public string Ssid = "", Profile = ""; public int Signal; public bool Secured, Connected; public Guid Iface; }

        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int version, IntPtr reserved, out int negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr handle, ref Guid iface, int flags, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr handle, ref Guid iface, IntPtr ssid, IntPtr ie, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr handle, ref Guid iface, ref ConnParams p, IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ConnParams
        {
            public int mode;                  // 0 = wlan_connection_mode_profile
            [MarshalAs(UnmanagedType.LPWStr)] public string profile;
            public IntPtr ssid, bssids;
            public int bssType;               // 1 = infrastructure
            public int flags;
        }

        // WLAN_AVAILABLE_NETWORK is 628 bytes: profile name 0 (256 wchar), SSID length 512 + bytes 516 (32), bss type 548,
        // bssid count 552, connectable 556, reason 560, phy count 564, phy types 568 (8 x 4), more phy types 600,
        // signal quality 604, security enabled 608, auth 612, cipher 616, flags 620, reserved 624
        const int NetSize = 628;

        static IntPtr Open() { int v; IntPtr h; return WlanOpenHandle(2, IntPtr.Zero, out v, out h) == 0 ? h : IntPtr.Zero; }

        static List<Guid> Interfaces(IntPtr h)
        {
            var r = new List<Guid>(); IntPtr list;
            if (WlanEnumInterfaces(h, IntPtr.Zero, out list) != 0) return r;
            try
            {
                int n = Marshal.ReadInt32(list);
                // WLAN_INTERFACE_INFO_LIST: count, index, then n x { Guid (16), description (256 wchar = 512), state (4) } = 532 each
                for (int i = 0; i < n; i++) r.Add((Guid)Marshal.PtrToStructure(new IntPtr(list.ToInt64() + 8 + i * 532), typeof(Guid)));
            }
            finally { WlanFreeMemory(list); }
            return r;
        }

        /// <summary>The networks in range, strongest first. Null when there's no Wi-Fi, so the caller can open Windows' panel.</summary>
        public static List<Net> List()
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = Open(); if (h == IntPtr.Zero) return null;
                var ifs = Interfaces(h); if (ifs.Count == 0) return null;
                var byName = new Dictionary<string, Net>();
                foreach (var g0 in ifs)
                {
                    Guid g = g0; IntPtr list;
                    if (WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out list) != 0) continue;
                    try
                    {
                        int n = Marshal.ReadInt32(list);
                        for (int i = 0; i < n; i++)
                        {
                            long p = list.ToInt64() + 8 + (long)i * NetSize;
                            string profile = Marshal.PtrToStringUni(new IntPtr(p));
                            int len = Math.Min(32, Marshal.ReadInt32(new IntPtr(p + 512)));
                            var bytes = new byte[Math.Max(0, len)]; if (len > 0) Marshal.Copy(new IntPtr(p + 516), bytes, 0, len);
                            string ssid = Encoding.UTF8.GetString(bytes);
                            if (ssid.Length == 0) continue;                                // hidden network
                            int signal = Marshal.ReadInt32(new IntPtr(p + 604));
                            bool secured = Marshal.ReadInt32(new IntPtr(p + 608)) != 0;
                            int flags = Marshal.ReadInt32(new IntPtr(p + 620));
                            Net e;
                            if (!byName.TryGetValue(ssid, out e)) { e = new Net { Ssid = ssid, Iface = g }; byName[ssid] = e; }
                            e.Signal = Math.Max(e.Signal, signal); e.Secured |= secured;
                            if ((flags & 1) != 0) e.Connected = true;                     // WLAN_AVAILABLE_NETWORK_CONNECTED
                            if (e.Profile.Length == 0 && !string.IsNullOrEmpty(profile)) e.Profile = profile;
                        }
                    }
                    finally { WlanFreeMemory(list); }
                }
                var r = new List<Net>(byName.Values);
                r.Sort((a, b) => a.Connected != b.Connected ? (a.Connected ? -1 : 1) : b.Signal.CompareTo(a.Signal));
                if (r.Count > 12) r.RemoveRange(12, r.Count - 12);
                return r;
            }
            catch (Exception ex) { Program.Log(ex); return null; }
            finally { if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero); }
        }

        public static bool Connect(Net n)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = Open(); if (h == IntPtr.Zero) return false;
                var p = new ConnParams { mode = 0, profile = n.Profile, bssType = 1 };
                Guid g = n.Iface;
                return WlanConnect(h, ref g, ref p, IntPtr.Zero) == 0;
            }
            catch (Exception ex) { Program.Log(ex); return false; }
            finally { if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero); }
        }

        public static void Scan()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr h = IntPtr.Zero;
                try { h = Open(); if (h == IntPtr.Zero) return; foreach (var g0 in Interfaces(h)) { Guid g = g0; WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); } }
                catch { }
                finally { if (h != IntPtr.Zero) WlanCloseHandle(h, IntPtr.Zero); }
            });
        }

        /// <summary>A pretend list for screenshots.</summary>
        public static List<Net> Sample()
        {
            return new List<Net> {
                new Net { Ssid = "Home Wi-Fi", Signal = 92, Secured = true, Connected = true, Profile = "Home Wi-Fi" },
                new Net { Ssid = "Home Wi-Fi 5G", Signal = 70, Secured = true, Profile = "Home Wi-Fi 5G" },
                new Net { Ssid = "Cafe Guest", Signal = 48, Secured = false },
                new Net { Ssid = "Neighbors", Signal = 22, Secured = true } };
        }
    }
}
