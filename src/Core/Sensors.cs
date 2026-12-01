using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace CoreTune
{
    /// <summary>
    /// LibreHardwareMonitor kütüphanesini (PawnIO sürücüsü ile) CoreTune içinde çalıştırarak
    /// gerçek CPU çekirdek sıcaklığını ve paket gücünü okur. Kütüphane isteğe bağlı olarak
    /// %ProgramData%\CoreTune\Sensors\LHM klasörüne kurulur.
    /// </summary>
    public static class Lhm
    {
        public static readonly string Dir = Path.Combine(TweakEngine.DataDir, @"Sensors\LHM");
        static string LibPath { get { return Path.Combine(Dir, "LibreHardwareMonitorLib.dll"); } }

        public static volatile bool Running;
        public static string Error;
        public static volatile float CpuTemp = -1, CpuPower = -1, GpuTemp = -1, GpuHotspot = -1;
        /// <summary>Ayrı ayrı: AMD Tctl/Tdie (Intel: Package) ve CCD / çekirdek sıcaklığı.</summary>
        public static volatile float CpuTctl = -1, CpuCcd = -1;
        /// <summary>Bellek modülü (DDR4/DDR5 SPD termal sensörü) sıcaklığı; birden çok modülde en yükseği.</summary>
        public static volatile float RamTemp = -1;
        public static volatile int RamTempCount;
        public static string CpuSensorName = "";

        static object computer;
        static PropertyInfo pHardware, pHwType, pHwSensors, pHwSub, pSName, pSType, pSValue;
        static MethodInfo mUpdate, mClose;
        static bool resolver;

        public static bool LibAvailable { get { return File.Exists(LibPath); } }

        public static bool PawnIOInstalled
        {
            get
            {
                return TweakEngine.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO", "DisplayName") != null
                    || TweakEngine.Read(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\PawnIO", "ImagePath") != null;
            }
        }

        static Assembly Resolve(object s, ResolveEventArgs e)
        {
            try
            {
                string p = Path.Combine(Dir, new AssemblyName(e.Name).Name + ".dll");
                // Yönetici olmayan bir hesabın değiştirebileceği DLL asla yüklenmez.
                return File.Exists(p) && SecureFs.IsAdminOnly(p) ? Assembly.LoadFrom(p) : null;
            }
            catch { return null; }
        }

        /// <summary>Kütüphaneyi yükler ve donanımı açar (HwMonitor iş parçacığında çağrılır).</summary>
        public static bool Start(bool gpu)
        {
            if (Running) return true;
            Error = null;
            if (!LibAvailable) { Error = "Sensör kütüphanesi kurulu değil."; return false; }
            try
            {
                if (!SecureFs.IsAdminOnly(LibPath))
                {
                    Error = "Sensör kütüphanesi güvenli olmayan izinlere sahip; yüklenmedi. Sensör desteğini kaldırıp yeniden kurun.";
                    return false;
                }
                if (!resolver) { AppDomain.CurrentDomain.AssemblyResolve += Resolve; resolver = true; }
                var asm = Assembly.LoadFrom(LibPath);
                var tc = asm.GetType("LibreHardwareMonitor.Hardware.Computer", true);
                var tHw = asm.GetType("LibreHardwareMonitor.Hardware.IHardware", true);
                var tS = asm.GetType("LibreHardwareMonitor.Hardware.ISensor", true);
                computer = Activator.CreateInstance(tc);
                tc.GetProperty("IsCpuEnabled").SetValue(computer, true, null);
                tc.GetProperty("IsGpuEnabled").SetValue(computer, gpu, null);
                // RAM modül sıcaklığı (SPD termal sensörü, SMBus üzerinden; PawnIO gerekir)
                var pMem = tc.GetProperty("IsMemoryEnabled");
                if (pMem != null) pMem.SetValue(computer, true, null);
                pHardware = tc.GetProperty("Hardware");
                mClose = tc.GetMethod("Close");
                pHwType = tHw.GetProperty("HardwareType");
                pHwSensors = tHw.GetProperty("Sensors");
                pHwSub = tHw.GetProperty("SubHardware");
                mUpdate = tHw.GetMethod("Update");
                pSName = tS.GetProperty("Name");
                pSType = tS.GetProperty("SensorType");
                pSValue = tS.GetProperty("Value");
                tc.GetMethod("Open").Invoke(computer, null);
                Running = true;
                Update();
                return true;
            }
            catch (Exception ex)
            {
                Error = (ex.InnerException ?? ex).Message;
                Running = false;
                return false;
            }
        }

        public static void Update()
        {
            if (!Running) return;
            float cpuPref = -1, cpuCore = -1, cpuPow = -1, gpu = -1, hot = -1, ram = -1;
            int ramN = 0;
            string prefName = "";
            try
            {
                foreach (object hw in (IEnumerable)pHardware.GetValue(computer, null))
                {
                    string type = pHwType.GetValue(hw, null).ToString();
                    bool isCpu = type == "Cpu", isGpu = type.StartsWith("Gpu"), isMem = type == "Memory";
                    if (!isCpu && !isGpu && !isMem) continue;
                    if (isMem)
                    {
                        mUpdate.Invoke(hw, null);
                        foreach (object s in (IEnumerable)pHwSensors.GetValue(hw, null))
                        {
                            if (pSType.GetValue(s, null).ToString() != "Temperature") continue;
                            // DİKKAT: DDR5 modülü "sıcaklık" türünde sabit eşikler de bildirir
                            // ("Thermal Sensor High Limit" = 85, "Critical High Limit", "Temperature Sensor Resolution").
                            // Gerçek ölçüm yalnızca "DIMM #n" adlı sensördür.
                            string mn = (string)pSName.GetValue(s, null) ?? "";
                            if (!mn.StartsWith("DIMM") || mn.Contains("Limit") || mn.Contains("Resolution")) continue;
                            object vo = pSValue.GetValue(s, null);
                            if (vo == null) continue;
                            float v = Convert.ToSingle(vo);
                            if (v > 0 && v < 125) { ram = Math.Max(ram, v); ramN++; }
                        }
                        continue;
                    }
                    mUpdate.Invoke(hw, null);
                    foreach (object s in (IEnumerable)pHwSensors.GetValue(hw, null))
                    {
                        object vo = pSValue.GetValue(s, null);
                        if (vo == null) continue;
                        float v = Convert.ToSingle(vo);
                        string st = pSType.GetValue(s, null).ToString();
                        string name = (string)pSName.GetValue(s, null);
                        if (st == "Temperature" && (v <= 0 || v > 150)) continue;
                        if (isCpu)
                        {
                            if (st == "Temperature")
                            {
                                // DİKKAT: "CCD1 (Tdie)" adında da "Tdie" geçer; CCD'ler ayrı tutulmalı (önceden Tctl ile karışıyordu)
                                if (name.StartsWith("CCD") || name.StartsWith("Core #")) cpuCore = Math.Max(cpuCore, v);
                                else if (name.Contains("Tctl") || name.Contains("Package")) { if (v > cpuPref) { cpuPref = v; prefName = name; } }
                                else if (name.Contains("Tdie") && cpuPref < 0) { cpuPref = v; prefName = name; }
                            }
                            else if (st == "Power" && name.Contains("Package")) cpuPow = v;
                        }
                        else if (st == "Temperature")
                        {
                            if (name == "GPU Core") gpu = Math.Max(gpu, v);
                            else if (name.Contains("Hot Spot")) hot = Math.Max(hot, v);
                        }
                    }
                }
            }
            catch (Exception ex) { Error = (ex.InnerException ?? ex).Message; }
            CpuTctl = cpuPref;
            CpuCcd = cpuCore;
            // Gösterilecek sensör: 0 Tctl/Tdie (AMD resmî kontrol sıcaklığı), 1 CCD / çekirdek (anlık), 2 en yüksek
            int mode = Settings.Int("cpuTempSensor", 0);
            if (mode == 1 && cpuCore > 0) { CpuTemp = cpuCore; CpuSensorName = "CCD / çekirdek"; }
            else if (mode == 2 && (cpuPref > 0 || cpuCore > 0)) { CpuTemp = Math.Max(cpuPref, cpuCore); CpuSensorName = "en yüksek sensör"; }
            else
            {
                CpuTemp = cpuPref > 0 ? cpuPref : cpuCore;
                CpuSensorName = cpuPref > 0 ? prefName : (cpuCore > 0 ? "Core (en yüksek)" : "");
            }
            CpuPower = cpuPow;
            RamTemp = ram;
            RamTempCount = ramN;
            GpuTemp = gpu;
            GpuHotspot = hot;
        }

        /// <summary>Tanı: tüm CPU/GPU sensörlerinin listesi.</summary>
        public static string Dump()
        {
            if (!Running) return "çalışmıyor: " + Error;
            var sb = new System.Text.StringBuilder();
            try
            {
                foreach (object hw in (IEnumerable)pHardware.GetValue(computer, null))
                {
                    string type = pHwType.GetValue(hw, null).ToString();
                    sb.AppendLine("[" + type + "]");
                    foreach (object s in (IEnumerable)pHwSensors.GetValue(hw, null))
                    {
                        string st = pSType.GetValue(s, null).ToString();
                        if (st != "Temperature" && st != "Power") continue;
                        object v = pSValue.GetValue(s, null);
                        sb.AppendLine("  " + st + " | " + pSName.GetValue(s, null) + " = " + (v == null ? "null" : Convert.ToSingle(v).ToString("0.0")));
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("HATA " + ex.Message); }
            return sb.ToString();
        }

        public static void Stop()
        {
            if (!Running) return;
            Running = false;
            try { mClose.Invoke(computer, null); } catch { }
        }
    }

    /// <summary>Sensör desteğinin (LibreHardwareMonitor + PawnIO) uygulama içinden kurulumu / kaldırılması.</summary>
    public static class SensorSetup
    {
        public const string LhmVersion = "0.9.6", PawnVersion = "2.2.0";
        const string LhmUrl = "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip";
        const string LhmSha = "086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001";
        const string PawnUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
        const string PawnSha = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
        static readonly string[] SkipDlls = { "Aga.Controls", "OxyPlot", "Microsoft.Win32.TaskScheduler" };

        public static string Describe()
        {
            return "İndirilecek dosyalar (yalnızca resmî GitHub sürümleri, SHA-256 ile doğrulanır):\n" +
                   "  • LibreHardwareMonitor " + LhmVersion + " (6,6 MB) — github.com/LibreHardwareMonitor — açık kaynak sensör kütüphanesi\n" +
                   "  • PawnIO " + PawnVersion + " sürücüsü (3,4 MB) — github.com/namazso/PawnIO.Setup — imzalı, açık kaynak donanım erişim sürücüsü\n\n";
        }

        static void Download(string url, string path, Action<string> progress, string label)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "CoreTune/" + Program.Version;
            req.Timeout = 30000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(path))
            {
                long total = resp.ContentLength, done = 0;
                var buf = new byte[81920];
                int n, lastPct = -1;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    dst.Write(buf, 0, n);
                    done += n;
                    int pct = total > 0 ? (int)(done * 100 / total) : 0;
                    if (pct / 10 != lastPct / 10) { lastPct = pct; progress(label + " indiriliyor… %" + pct); }
                }
            }
        }

        static string Sha(string path)
        {
            using (var s = File.OpenRead(path)) using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
        }

        /// <summary>Kurar; hata yoksa null döner.</summary>
        public static string Install(Action<string> progress)
        {
            // İndirilen dosyalar kullanıcının %TEMP% klasörü yerine yalnızca yöneticilerin yazabildiği veri
            // klasörüne konur: SHA-256 doğrulandıktan sonra, çalıştırılmadan önce değiştirilemezler.
            SecureFs.HardenDataDir(TweakEngine.DataDir);
            string tmp = Path.Combine(TweakEngine.DataDir, @"Temp\sensor_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(tmp);
                if (!Lhm.LibAvailable)
                {
                    string zip = Path.Combine(tmp, "LibreHardwareMonitor.zip");
                    Download(LhmUrl, zip, progress, "LibreHardwareMonitor");
                    if (!string.Equals(Sha(zip), LhmSha, StringComparison.OrdinalIgnoreCase))
                        return "LibreHardwareMonitor dosyası doğrulanamadı (SHA-256 uyuşmuyor). Güvenlik için kurulum iptal edildi.";
                    progress("Sensör kütüphanesi çıkartılıyor…");
                    Directory.CreateDirectory(Lhm.Dir);
                    using (var za = ZipFile.OpenRead(zip))
                        foreach (var e in za.Entries)
                        {
                            if (!e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || e.FullName.Contains("/") || e.FullName.Contains("\\")) continue;
                            if (SkipDlls.Any(sk => e.Name.StartsWith(sk, StringComparison.OrdinalIgnoreCase))) continue;
                            e.ExtractToFile(Path.Combine(Lhm.Dir, e.Name), true);
                        }
                    File.WriteAllText(Path.Combine(Lhm.Dir, "KAYNAK.txt"),
                        "LibreHardwareMonitor " + LhmVersion + " (MPL-2.0) — https://github.com/LibreHardwareMonitor/LibreHardwareMonitor\r\nCoreTune tarafından gerçek CPU sıcaklığı için kuruldu.");
                }
                if (!Lhm.PawnIOInstalled)
                {
                    string exe = Path.Combine(tmp, "PawnIO_setup.exe");
                    Download(PawnUrl, exe, progress, "PawnIO sürücüsü");
                    if (!string.Equals(Sha(exe), PawnSha, StringComparison.OrdinalIgnoreCase))
                        return "PawnIO dosyası doğrulanamadı (SHA-256 uyuşmuyor). Güvenlik için kurulum iptal edildi.";
                    progress("PawnIO sürücüsü kuruluyor…");
                    using (var p = Process.Start(new ProcessStartInfo(exe, "-install -silent") { UseShellExecute = false, CreateNoWindow = true }))
                    {
                        if (!p.WaitForExit(120000)) return "PawnIO kurulumu zaman aşımına uğradı.";
                    }
                    if (!Lhm.PawnIOInstalled) return "PawnIO sürücüsü kurulamadı. Güvenlik yazılımınız engellemiş olabilir.";
                    Settings.Set("pawnioByCoreTune", true);
                }
                progress("Sensörler başlatılıyor…");
                HwMonitor.RestartLhm();
                return null;
            }
            catch (Exception ex) { return ex.Message; }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>Sensör kütüphanesini siler; PawnIO'yu CoreTune kurduysa onu da kaldırır.</summary>
        public static string Uninstall(bool removeDriver)
        {
            try
            {
                HwMonitor.StopLhm();
                if (removeDriver && Lhm.PawnIOInstalled)
                {
                    string q = TweakEngine.Read(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO", "QuietUninstallString") as string;
                    if (!string.IsNullOrEmpty(q))
                    {
                        string file = q, args = "";
                        if (q.StartsWith("\"")) { int i = q.IndexOf('"', 1); file = q.Substring(1, i - 1); args = q.Substring(i + 1).Trim(); }
                        using (var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(60000);
                    }
                    Settings.Set("pawnioByCoreTune", false);
                }
                // DLL'ler bu işlemde yüklü olduğundan klasör bir sonraki açılışta silinir.
                Settings.Set("sensorsPendingDelete", true);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
