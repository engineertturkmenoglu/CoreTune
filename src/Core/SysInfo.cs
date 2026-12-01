using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace CoreTune
{
    public class GpuInfo { public string Name = "", Driver = "", DriverDate = "", Mode = "", Vendor = ""; public ulong Vram; }
    public class DiskInfo { public string Model = "", Type = "", Bus = ""; public ulong Size; }
    public class NetInfo { public string Name = "", Desc = "", Mac = "", Ip = "", Speed = "", Kind = ""; }

    /// <summary>Statik donanım / sistem bilgileri (WMI + kayıt defteri).</summary>
    public static class SysInfo
    {
        public static string CpuName = "", CpuVendor = "", Socket = "";
        public static int Cores, Threads, MaxMhz, L2KB, L3KB;
        public static List<GpuInfo> Gpus = new List<GpuInfo>();
        public static ulong RamTotal;
        public static int RamSlotsUsed, RamSlotsTotal, RamSpeed;
        public static string RamType = "", RamMaker = "";
        public static List<string> RamModules = new List<string>();
        public static string Board = "", BoardMaker = "", Bios = "", BiosDate = "", PcMaker = "", PcModel = "";
        public static string OsName = "", OsVersion = "", OsBuild = "", OsArch = "", OsInstall = "", ComputerName = "", UserName = "";
        public static DateTime LastBoot = DateTime.MinValue;
        public static List<DiskInfo> Disks = new List<DiskInfo>();
        public static List<NetInfo> Nets = new List<NetInfo>();
        public static volatile bool Loaded;

        static List<ManagementBaseObject> Q(string scope, string query)
        {
            var list = new List<ManagementBaseObject>();
            try
            {
                using (var s = new ManagementObjectSearcher(scope, query))
                    foreach (var o in s.Get()) list.Add(o);
            }
            catch { }
            return list;
        }

        static List<ManagementBaseObject> Q(string query) { return Q(@"root\cimv2", query); }

        static string S(ManagementBaseObject o, string p)
        {
            try { var v = o[p]; return v == null ? "" : v.ToString().Trim(); } catch { return ""; }
        }

        static long N(ManagementBaseObject o, string p)
        {
            long v; return long.TryParse(S(o, p), out v) ? v : 0;
        }

        static readonly object loadSync = new object();

        public static void Load()
        {
            // Sistem ve DLSS sekmeleri aynı anda çağırabilir: listeler iki kez doldurulmasın.
            lock (loadSync)
            {
                if (Loaded) return;
                try { LoadCpu(); } catch { }
                try { LoadGpu(); } catch { }
                try { LoadRam(); } catch { }
                try { LoadBoard(); } catch { }
                try { LoadOs(); } catch { }
                try { LoadDisks(); } catch { }
                try { LoadNets(); } catch { }
                Loaded = true;
            }
        }

        static void LoadCpu()
        {
            foreach (var o in Q("SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L2CacheSize, L3CacheSize, SocketDesignation FROM Win32_Processor"))
            {
                CpuName = System.Text.RegularExpressions.Regex.Replace(S(o, "Name"), @"\s+", " ");
                CpuVendor = S(o, "Manufacturer");
                Cores += (int)N(o, "NumberOfCores");
                Threads += (int)N(o, "NumberOfLogicalProcessors");
                MaxMhz = (int)N(o, "MaxClockSpeed");
                L2KB = (int)N(o, "L2CacheSize");
                L3KB = (int)N(o, "L3CacheSize");
                Socket = S(o, "SocketDesignation");
            }
        }

        static void LoadGpu()
        {
            // Gerçek VRAM miktarı (WMI AdapterRAM 4 GB'ta takılır) kayıt defterinden okunur.
            var vram = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var cls = b.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                        foreach (var sub in cls.GetSubKeyNames())
                        {
                            try
                            {
                                using (var k = cls.OpenSubKey(sub))
                                {
                                    if (k == null) continue;
                                    string desc = k.GetValue("DriverDesc") as string;
                                    if (string.IsNullOrEmpty(desc)) continue;
                                    object q = k.GetValue("HardwareInformation.qwMemorySize");
                                    object d = k.GetValue("HardwareInformation.MemorySize");
                                    ulong size = 0;
                                    if (q is long) size = (ulong)(long)q;
                                    else if (q is byte[] && ((byte[])q).Length >= 8) size = BitConverter.ToUInt64((byte[])q, 0);
                                    else if (d is int) size = (uint)(int)d;
                                    else if (d is byte[] && ((byte[])d).Length >= 4) size = BitConverter.ToUInt32((byte[])d, 0);
                                    if (size > 0 && (!vram.ContainsKey(desc) || vram[desc] < size)) vram[desc] = size;
                                }
                            }
                            catch { }
                        }
                }
            }
            catch { }

            foreach (var o in Q("SELECT Name, AdapterRAM, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, AdapterCompatibility FROM Win32_VideoController"))
            {
                var g = new GpuInfo();
                g.Name = S(o, "Name");
                g.Vendor = S(o, "AdapterCompatibility");
                g.Driver = S(o, "DriverVersion");
                string dd = S(o, "DriverDate");
                try { if (dd.Length >= 8) g.DriverDate = ManagementDateTimeConverter.ToDateTime(dd).ToString("dd.MM.yyyy"); } catch { }
                long w = N(o, "CurrentHorizontalResolution"), h = N(o, "CurrentVerticalResolution"), hz = N(o, "CurrentRefreshRate");
                if (w > 0) g.Mode = w + " × " + h + (hz > 0 ? " @ " + hz + " Hz" : "");
                ulong v;
                if (vram.TryGetValue(g.Name, out v)) g.Vram = v;
                else g.Vram = (ulong)Math.Max(0, N(o, "AdapterRAM"));
                Gpus.Add(g);
            }
            // Ayrık GPU'yu öne al (en fazla VRAM).
            Gpus = Gpus.OrderByDescending(x => x.Vram).ToList();
        }

        static void LoadRam()
        {
            var ms = new Native.MEMORYSTATUSEX();
            if (Native.GlobalMemoryStatusEx(ms)) RamTotal = ms.ullTotalPhys;
            foreach (var o in Q("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, SMBIOSMemoryType, DeviceLocator FROM Win32_PhysicalMemory"))
            {
                RamSlotsUsed++;
                long cap = N(o, "Capacity");
                int sp = (int)N(o, "ConfiguredClockSpeed");
                if (sp == 0) sp = (int)N(o, "Speed");
                if (sp > RamSpeed) RamSpeed = sp;
                int t = (int)N(o, "SMBIOSMemoryType");
                string type = MemType(t);
                if (type != "") RamType = type;
                string maker = S(o, "Manufacturer");
                if (RamMaker == "" && maker != "" && !maker.StartsWith("0")) RamMaker = maker;
                RamModules.Add(S(o, "DeviceLocator") + ": " + Gfx.Size(cap) + " " + type + " " + sp + " MT/s " + S(o, "PartNumber"));
            }
            foreach (var o in Q("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray"))
                RamSlotsTotal += (int)N(o, "MemoryDevices");
        }

        static string MemType(int t)
        {
            switch (t)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
                default: return "";
            }
        }

        static void LoadBoard()
        {
            foreach (var o in Q("SELECT Manufacturer, Product FROM Win32_BaseBoard")) { BoardMaker = S(o, "Manufacturer"); Board = S(o, "Product"); }
            foreach (var o in Q("SELECT SMBIOSBIOSVersion, ReleaseDate, Manufacturer FROM Win32_BIOS"))
            {
                Bios = S(o, "Manufacturer") + " " + S(o, "SMBIOSBIOSVersion");
                try { string d = S(o, "ReleaseDate"); if (d.Length >= 8) BiosDate = ManagementDateTimeConverter.ToDateTime(d).ToString("dd.MM.yyyy"); } catch { }
            }
            foreach (var o in Q("SELECT Manufacturer, Model FROM Win32_ComputerSystem")) { PcMaker = S(o, "Manufacturer"); PcModel = S(o, "Model"); }
        }

        static void LoadOs()
        {
            foreach (var o in Q("SELECT Caption, Version, BuildNumber, OSArchitecture, InstallDate, LastBootUpTime FROM Win32_OperatingSystem"))
            {
                OsName = S(o, "Caption").Replace("Microsoft ", "");
                OsVersion = S(o, "Version");
                OsBuild = S(o, "BuildNumber");
                OsArch = S(o, "OSArchitecture");
                try { OsInstall = ManagementDateTimeConverter.ToDateTime(S(o, "InstallDate")).ToString("dd.MM.yyyy"); } catch { }
                try { LastBoot = ManagementDateTimeConverter.ToDateTime(S(o, "LastBootUpTime")); } catch { }
            }
            try
            {
                string disp = TweakEngine.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") as string;
                object ubr = TweakEngine.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
                if (!string.IsNullOrEmpty(disp)) OsVersion = disp;
                if (ubr is int) OsBuild = OsBuild + "." + (int)ubr;
            }
            catch { }
            ComputerName = Environment.MachineName;
            UserName = Environment.UserName;
        }

        static void LoadDisks()
        {
            foreach (var o in Q(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk"))
            {
                var d = new DiskInfo();
                d.Model = S(o, "FriendlyName");
                d.Size = (ulong)Math.Max(0, N(o, "Size"));
                long mt = N(o, "MediaType"), bt = N(o, "BusType");
                d.Type = mt == 4 ? "SSD" : mt == 3 ? "HDD" : mt == 5 ? "SCM" : "";
                switch (bt)
                {
                    case 17: d.Bus = "NVMe"; break;
                    case 11: d.Bus = "SATA"; break;
                    case 7: d.Bus = "USB"; break;
                    case 8: d.Bus = "RAID"; break;
                    case 10: d.Bus = "SAS"; break;
                    case 12: d.Bus = "SD"; break;
                    default: d.Bus = ""; break;
                }
                if (d.Bus == "NVMe" && d.Type == "") d.Type = "SSD";
                Disks.Add(d);
            }
            if (Disks.Count == 0)
                foreach (var o in Q("SELECT Model, Size, InterfaceType FROM Win32_DiskDrive"))
                {
                    var d = new DiskInfo();
                    d.Model = S(o, "Model"); d.Size = (ulong)Math.Max(0, N(o, "Size")); d.Bus = S(o, "InterfaceType");
                    Disks.Add(d);
                }
        }

        static void LoadNets()
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                var n = new NetInfo();
                n.Name = ni.Name;
                n.Desc = ni.Description;
                n.Kind = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" :
                         ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Ethernet" : ni.NetworkInterfaceType.ToString();
                long sp = ni.Speed;
                n.Speed = sp >= 1000000000 ? (sp / 1e9).ToString("0.#") + " Gbps" : sp > 0 ? (sp / 1e6).ToString("0") + " Mbps" : "";
                var mac = ni.GetPhysicalAddress().GetAddressBytes();
                n.Mac = string.Join(":", mac.Select(b => b.ToString("X2")).ToArray());
                try
                {
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork) { n.Ip = ua.Address.ToString(); break; }
                }
                catch { }
                Nets.Add(n);
            }
        }
    }

    public class Snapshot
    {
        public float CpuPct = -1, CpuMhz = -1, CpuTemp = -1, CpuPower = -1, RamPct, RamTemp = -1;
        public ulong RamUsed, RamTotal;
        public float GpuPct = -1, GpuTemp = -1, GpuMhz = -1, GpuPower = -1;
        public double VramUsed = -1;
        public float DiskPct = -1;
        public double DiskRead, DiskWrite, NetDown, NetUp;
        public int Procs, Threads;
        public TimeSpan Uptime;
    }

    /// <summary>Arka planda saniyede bir performans sayaçlarını okur.</summary>
    public static class HwMonitor
    {
        public static volatile Snapshot Latest;
        static Thread th;

        static float smiTemp = -1, smiMhz = -1, smiPower = -1, smiUtil = -1;
        static string smiPath;
        public static volatile string CpuTempSource = "ACPI termal bölge (yaklaşık değer)";
        public static volatile bool CpuTempReal;
        static int lhmCmd;

        /// <summary>Sensör kütüphanesi kurulduktan sonra izleme iş parçacığında yeniden başlatır.</summary>
        public static void RestartLhm() { Interlocked.Exchange(ref lhmCmd, 1); }

        /// <summary>Kütüphaneyi durdurur ve kapanmasını bekler (sürücü kaldırılmadan önce).</summary>
        public static void StopLhm()
        {
            Interlocked.Exchange(ref lhmCmd, 2);
            for (int i = 0; i < 40 && Lhm.Running; i++) Thread.Sleep(100);
            if (Lhm.Running) Lhm.Stop();
        }
        static string lhmNs;
        static float lhmCpu = -1, lhmGpu = -1;

        /// <summary>LibreHardwareMonitor / OpenHardwareMonitor çalışıyorsa WMI üzerinden gerçek sensörleri bulur.</summary>
        static void ProbeLhm()
        {
            foreach (var ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
            {
                try
                {
                    using (var s = new System.Management.ManagementObjectSearcher(ns, "SELECT Name FROM Sensor WHERE SensorType='Temperature'"))
                        if (s.Get().Count > 0) { lhmNs = ns; return; }
                }
                catch { }
            }
            lhmNs = null; lhmCpu = -1; lhmGpu = -1;
        }

        static void ReadLhm()
        {
            float cpuPref = -1, cpuCore = -1, gpu = -1;
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher(lhmNs, "SELECT Name, Value, Identifier FROM Sensor WHERE SensorType='Temperature'"))
                    foreach (var o in s.Get())
                    {
                        string id = (o["Identifier"] ?? "").ToString().ToLowerInvariant();
                        string name = (o["Name"] ?? "").ToString();
                        float v; if (!float.TryParse((o["Value"] ?? "").ToString(), out v) || v <= 0 || v > 150) continue;
                        if (id.Contains("cpu"))
                        {
                            if (name.Contains("Package") || name.Contains("Tctl") || name.Contains("Tdie")) cpuPref = Math.Max(cpuPref, v);
                            else if (name.StartsWith("Core") || name.StartsWith("CCD")) cpuCore = Math.Max(cpuCore, v);
                        }
                        else if (id.Contains("gpu") && name == "GPU Core") gpu = Math.Max(gpu, v);
                    }
            }
            catch { lhmNs = null; }
            lhmCpu = cpuPref > 0 ? cpuPref : cpuCore;
            lhmGpu = gpu;
        }

        public static void Start()
        {
            if (th != null) return;
            th = new Thread(Loop);
            th.IsBackground = true;
            th.Name = "HwMonitor";
            th.Priority = ThreadPriority.BelowNormal;
            th.Start();
        }

        static PerformanceCounter Pc(string cat, string ctr, string inst)
        {
            try { var p = new PerformanceCounter(cat, ctr, inst, true); p.NextValue(); return p; }
            catch { return null; }
        }

        static float Nv(PerformanceCounter p)
        {
            if (p == null) return -1;
            try { return p.NextValue(); } catch { return -1; }
        }

        /// <summary>Bir kategorinin örnek listesini günceller; mevcut sayaçları korur.</summary>
        static Dictionary<string, PerformanceCounter> Refresh(Dictionary<string, PerformanceCounter> cur, string cat, string ctr, Func<string, bool> filter)
        {
            if (cur == null) cur = new Dictionary<string, PerformanceCounter>();
            try
            {
                if (!PerformanceCounterCategory.Exists(cat)) return null;
                var names = new HashSet<string>(new PerformanceCounterCategory(cat).GetInstanceNames().Where(filter));
                foreach (var k in cur.Keys.ToList())
                    if (!names.Contains(k)) { try { cur[k].Dispose(); } catch { } cur.Remove(k); }
                foreach (var n in names)
                    if (!cur.ContainsKey(n)) { var p = Pc(cat, ctr, n); if (p != null) cur[n] = p; }
                return cur;
            }
            catch { return cur; }
        }

        static string FindSmi()
        {
            string[] c = {
                Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvidia-smi.exe")
            };
            foreach (var p in c) if (File.Exists(p)) return p;
            return null;
        }

        static void ReadSmi()
        {
            string o = Shell.Run(smiPath, "--query-gpu=temperature.gpu,clocks.gr,power.draw,utilization.gpu --format=csv,noheader,nounits", 4000);
            var line = o.Split('\n')[0];
            var p = line.Split(',');
            if (p.Length < 4) { smiPath = null; smiTemp = smiMhz = smiPower = smiUtil = -1; return; }
            smiTemp = F(p[0]); smiMhz = F(p[1]); smiPower = F(p[2]); smiUtil = F(p[3]);
        }

        static float F(string s)
        {
            float v;
            return float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1;
        }

        /// <summary>
        /// NVIDIA Management Library — sürücüyle gelen nvml.dll'den doğrudan okuma.
        /// nvidia-smi'yi saniyede bir başlatmaya göre çok daha hafiftir (oyunda takılma yapmaz).
        /// </summary>
        static class Nvml
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
            [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] static extern int Init();
            [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")] static extern int Shutdown();
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] static extern int GetHandle(uint i, out IntPtr d);
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] static extern int Temp(IntPtr d, int sensor, out uint t);
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")] static extern int Clock(IntPtr d, int type, out uint mhz);
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")] static extern int Power(IntPtr d, out uint mw);
            [StructLayout(LayoutKind.Sequential)] struct Util { public uint Gpu, Mem; }
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")] static extern int Utilization(IntPtr d, out Util u);
            [StructLayout(LayoutKind.Sequential)] struct MemInfo { public ulong Total, Free, Used; }
            [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")] static extern int Memory(IntPtr d, out MemInfo m);

            static IntPtr dev;
            static bool tried;
            public static bool Ready;
            /// <summary>nvml.dll bulunup yüklendi mi (NVIDIA sürücüsü var mı).</summary>
            public static bool Loaded;

            public static bool TryInit()
            {
                if (tried) return Ready;
                tried = true;
                try
                {
                    string[] paths = {
                        Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvml.dll")
                    };
                    bool found = false;
                    foreach (var p in paths) if (File.Exists(p) && LoadLibrary(p) != IntPtr.Zero) { found = true; break; }
                    Loaded = found;
                    if (!found) return false;
                    Ready = Init() == 0 && GetHandle(0, out dev) == 0;
                }
                catch { Ready = false; }
                return Ready;
            }

            /// <summary>
            /// Sürücü güncellendiğinde / sıfırlandığında eski NVML tutamacı geçersiz kalır ve sıcaklık okunamaz
            /// (ya da 0 döner). Kapatıp yeniden başlatır.
            /// </summary>
            public static bool Reinit()
            {
                try { if (Ready) Shutdown(); } catch { }
                Ready = false;
                dev = IntPtr.Zero;
                try { Ready = Init() == 0 && GetHandle(0, out dev) == 0; } catch { Ready = false; }
                return Ready;
            }

            public static void SimulateLoss() { try { Shutdown(); } catch { } }

            /// <summary>Değerleri okur; sıcaklık geçerli okunduysa true döner.</summary>
            public static bool Read(Snapshot s)
            {
                uint v; Util u; MemInfo m;
                bool ok = Temp(dev, 0, out v) == 0 && v > 0 && v < 150;
                if (ok) s.GpuTemp = v;
                if (Clock(dev, 0, out v) == 0) s.GpuMhz = v;
                if (Power(dev, out v) == 0) s.GpuPower = v / 1000f;
                if (Utilization(dev, out u) == 0 && s.GpuPct < 0) s.GpuPct = u.Gpu;
                // VRAM: Görev Yöneticisi ile aynı olsun diye performans sayacı tercih edilir; yoksa NVML
                if (s.VramUsed < 0 && Memory(dev, out m) == 0) s.VramUsed = m.Used;
                return ok;
            }
        }

        static int nvmlFails;

        /// <summary>Tanı: sürücü güncellemesini taklit eder (NVML kapatılır, tutamaç geçersiz kalır).</summary>
        public static void SimulateDriverReset() { Nvml.SimulateLoss(); }

        public static string GpuSource { get { return Nvml.Ready && nvmlFails == 0 ? "NVIDIA NVML (sürücü)" : smiPath != null ? "nvidia-smi" : lhmNs != null ? "LibreHardwareMonitor" : "yok"; } }

        static void Loop()
        {
            var cpu = Pc("Processor Information", "% Processor Utility", "_Total") ?? Pc("Processor", "% Processor Time", "_Total");
            var cpuPerf = Pc("Processor Information", "% Processor Performance", "_Total");
            var diskIdle = Pc("PhysicalDisk", "% Idle Time", "_Total");
            var diskR = Pc("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
            var diskW = Pc("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
            var procs = Pc("System", "Processes", "");
            var thr = Pc("System", "Threads", "");
            Dictionary<string, PerformanceCounter> gpu = null, vram = null, netIn = null, netOut = null, thermal = null;
            if (!Nvml.TryInit()) smiPath = FindSmi();
            // CPU frekansı hesabı için temel frekans (Sistem sekmesi hiç açılmasa da gerekli)
            if (SysInfo.MaxMhz == 0)
            {
                try
                {
                    using (var q = new ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor"))
                        foreach (var o in q.Get()) { int mhz; if (int.TryParse((o["MaxClockSpeed"] ?? "").ToString(), out mhz)) SysInfo.MaxMhz = mhz; }
                }
                catch { }
            }
            int tick = 0;

            while (true)
            {
                try
                {
                    if (tick % 10 == 0)
                    {
                        gpu = Refresh(gpu, "GPU Engine", "Utilization Percentage", n => n.EndsWith("engtype_3D", StringComparison.OrdinalIgnoreCase));
                        vram = Refresh(vram, "GPU Adapter Memory", "Dedicated Usage", n => true);
                    }
                    if (tick % 30 == 0)
                    {
                        netIn = Refresh(netIn, "Network Interface", "Bytes Received/sec", n => true);
                        netOut = Refresh(netOut, "Network Interface", "Bytes Sent/sec", n => true);
                        thermal = Refresh(thermal, "Thermal Zone Information", "Temperature", n => true);
                    }

                    var s = new Snapshot();
                    float c = Nv(cpu);
                    s.CpuPct = c < 0 ? -1 : Math.Min(100, c);
                    float perf = Nv(cpuPerf);
                    if (perf > 0 && SysInfo.MaxMhz > 0) s.CpuMhz = perf / 100f * SysInfo.MaxMhz;

                    var ms = new Native.MEMORYSTATUSEX();
                    if (Native.GlobalMemoryStatusEx(ms))
                    {
                        s.RamTotal = ms.ullTotalPhys;
                        s.RamUsed = ms.ullTotalPhys - ms.ullAvailPhys;
                        s.RamPct = (float)(s.RamUsed * 100.0 / Math.Max(1, s.RamTotal));
                    }

                    if (gpu != null && gpu.Count > 0)
                    {
                        // Adaptör (LUID) başına topla, en yüksek olanı al.
                        var per = new Dictionary<string, float>();
                        foreach (var kv in gpu)
                        {
                            float v = Nv(kv.Value);
                            if (v <= 0) continue;
                            string luid = kv.Key;
                            int a = luid.IndexOf("luid_"), b = luid.IndexOf("_phys");
                            if (a >= 0 && b > a) luid = luid.Substring(a, b - a);
                            float acc; per.TryGetValue(luid, out acc);
                            per[luid] = acc + v;
                        }
                        s.GpuPct = per.Count == 0 ? 0 : Math.Min(100, per.Values.Max());
                    }
                    if (vram != null && vram.Count > 0)
                    {
                        double max = 0;
                        foreach (var kv in vram) { float v = Nv(kv.Value); if (v > max) max = v; }
                        s.VramUsed = max;
                    }

                    float idle = Nv(diskIdle);
                    s.DiskPct = idle < 0 ? -1 : Math.Max(0, Math.Min(100, 100 - idle));
                    s.DiskRead = Math.Max(0, Nv(diskR));
                    s.DiskWrite = Math.Max(0, Nv(diskW));

                    if (netIn != null) foreach (var kv in netIn) { float v = Nv(kv.Value); if (v > 0) s.NetDown += v; }
                    if (netOut != null) foreach (var kv in netOut) { float v = Nv(kv.Value); if (v > 0) s.NetUp += v; }

                    if (thermal != null && thermal.Count > 0)
                    {
                        float max = -1;
                        foreach (var kv in thermal) { float v = Nv(kv.Value); if (v > max) max = v; }
                        if (max > 200) s.CpuTemp = max - 273.15f;
                    }

                    s.Procs = (int)Math.Max(0, Nv(procs));
                    s.Threads = (int)Math.Max(0, Nv(thr));
                    s.Uptime = TimeSpan.FromMilliseconds(Native.GetTickCount64());

                    // Gerçek CPU sıcaklığı: 1) yerleşik LibreHardwareMonitor + PawnIO  2) çalışan LHM uygulaması (WMI)  3) ACPI (yaklaşık)
                    int cmd = Interlocked.Exchange(ref lhmCmd, 0);
                    if (cmd == 2) Lhm.Stop();
                    if (cmd == 1 || (tick == 0 && Lhm.LibAvailable)) { Lhm.Stop(); Lhm.Start(!Nvml.Ready); }
                    if (Lhm.Running && tick % 2 == 0) Lhm.Update();
                    if (!Lhm.Running || Lhm.CpuTemp <= 0)
                    {
                        if (tick % 30 == 0) ProbeLhm();
                        if (lhmNs != null && tick % 2 == 0) ReadLhm();
                    }
                    if (Lhm.Running && Lhm.CpuTemp > 0)
                    {
                        s.CpuTemp = Lhm.CpuTemp;
                        s.CpuPower = Lhm.CpuPower;
                        CpuTempSource = "LibreHardwareMonitor + PawnIO (gerçek, " + Lhm.CpuSensorName + ")";
                        CpuTempReal = true;
                    }
                    else if (lhmNs != null && lhmCpu > 0)
                    {
                        s.CpuTemp = lhmCpu;
                        CpuTempSource = "LibreHardwareMonitor uygulaması (gerçek)";
                        CpuTempReal = true;
                    }
                    else
                    {
                        CpuTempSource = Lhm.Running ? "ACPI (yaklaşık) — PawnIO sürücüsü CPU'ya erişemedi" : "ACPI termal bölge (yaklaşık değer)";
                        CpuTempReal = false;
                    }
                    if (lhmGpu <= 0 && Lhm.Running && Lhm.GpuTemp > 0) lhmGpu = Lhm.GpuTemp;
                    if (Lhm.Running && Lhm.RamTemp > 0) s.RamTemp = Lhm.RamTemp;

                    bool nvOk = false;
                    if (Nvml.Ready)
                    {
                        try { nvOk = Nvml.Read(s); } catch { }
                        if (nvOk) nvmlFails = 0;
                        else if (++nvmlFails == 3)
                        {
                            // Sürücü güncellendi / sıfırlandı: NVML'i yeniden başlat, olmazsa nvidia-smi'ye geç.
                            if (!Nvml.Reinit()) smiPath = FindSmi();
                        }
                        else if (nvmlFails >= 10) { nvmlFails = 2; smiPath = smiPath ?? FindSmi(); } // ara sıra yeniden dene
                    }
                    else if (Nvml.Loaded && tick % 30 == 15 && Nvml.Reinit()) nvmlFails = 0; // sürücü kurulumundan sonra NVML geri gelebilir
                    if (!nvOk)
                    {
                        if (smiPath == null && tick % 30 == 0) smiPath = FindSmi();
                        if (smiPath != null && tick % 3 == 0) ReadSmi();
                        if (smiTemp > 0) s.GpuTemp = smiTemp;
                        if (s.GpuMhz <= 0) s.GpuMhz = smiMhz;
                        if (s.GpuPower <= 0) s.GpuPower = smiPower;
                    }
                    if (s.GpuTemp <= 0 && lhmGpu > 0) s.GpuTemp = lhmGpu;
                    if (s.GpuPct < 0 && smiUtil >= 0) s.GpuPct = smiUtil;

                    Latest = s;
                }
                catch { }
                tick++;
                Thread.Sleep(1000);
            }
        }
    }
}
