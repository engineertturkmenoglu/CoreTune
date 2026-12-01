using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace CoreTune
{
    // =====================================================================
    //  BENCHMARK
    // =====================================================================
    public class BenchRun
    {
        public DateTime Start;
        public string Game = "", Note = "";
        public double Seconds, Avg, Low1, Low01, Min, Max, StdDev;
        public int Frames;

        public string Serialize()
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join("|", new[] { Start.ToString("o"), Game.Replace("|", "/"), Note.Replace("|", "/"), Seconds.ToString("0.0", c), Avg.ToString("0.0", c),
                Low1.ToString("0.0", c), Low01.ToString("0.0", c), Min.ToString("0.0", c), Max.ToString("0.0", c), StdDev.ToString("0.00", c), Frames.ToString() });
        }

        public static BenchRun Parse(string l)
        {
            var p = l.Split('|');
            if (p.Length < 11) return null;
            var c = CultureInfo.InvariantCulture;
            try
            {
                return new BenchRun
                {
                    Start = DateTime.Parse(p[0], c, DateTimeStyles.RoundtripKind), Game = p[1], Note = p[2],
                    Seconds = double.Parse(p[3], c), Avg = double.Parse(p[4], c), Low1 = double.Parse(p[5], c), Low01 = double.Parse(p[6], c),
                    Min = double.Parse(p[7], c), Max = double.Parse(p[8], c), StdDev = double.Parse(p[9], c), Frames = int.Parse(p[10])
                };
            }
            catch { return null; }
        }
    }

    /// <summary>
    /// Belirli süre boyunca oyunun her karesini kaydedip ortalama, %1 / %0,1 low, min / max FPS ve
    /// kare süresi sapmasını hesaplar. Ayar değişikliği öncesi / sonrası karşılaştırma için.
    /// </summary>
    public static class Benchmark
    {
        public static volatile bool Running;
        public static double Duration;
        public static string Game = "";
        static DateTime start;
        static int pid;
        static long since;
        static string note = "";
        static readonly List<float> frames = new List<float>();
        static Thread th;
        public static event Action<BenchRun, string> Finished; // sonuç, hata
        static string File_ { get { return Path.Combine(TweakEngine.DataDir, "benchmarks.txt"); } }

        public static double Elapsed { get { return Running ? (DateTime.Now - start).TotalSeconds : 0; } }

        public static string Begin(int seconds, string userNote)
        {
            if (Running) return "Zaten bir kayıt sürüyor.";
            if (!FpsTracker.Start()) return FpsTracker.Error ?? "FPS ölçümü başlatılamadı.";
            int target = FpsTracker.PickTarget(GameWatcher.Active != null ? GameWatcher.ActivePid : 0);
            if (target <= 0) return "Kare gönderen bir oyun bulunamadı. Önce oyunu açın (ve oyun penceresi önde olsun).";
            pid = target;
            Game = FpsTracker.NameOf(pid);
            if (GameWatcher.Active != null && GameWatcher.ActivePid == pid) Game = GameWatcher.Active.Name;
            note = userNote ?? "";
            Duration = seconds;
            frames.Clear();
            since = 0;
            FpsTracker.CopyDeltas(pid, ref since, new List<float>()); // önceki geçmişi atla
            start = DateTime.Now;
            Running = true;
            th = new Thread(Loop) { IsBackground = true, Name = "Benchmark" };
            th.Start();
            return null;
        }

        public static void Stop() { if (Running) Duration = Math.Min(Duration, Elapsed); }

        static void Loop()
        {
            while (Running && Elapsed < Duration)
            {
                Thread.Sleep(250);
                lock (frames) FpsTracker.CopyDeltas(pid, ref since, frames);
            }
            Thread.Sleep(1200); // ETW tamponunun son kareleri teslim etmesi için
            lock (frames) FpsTracker.CopyDeltas(pid, ref since, frames);
            Running = false;
            BenchRun run = null; string err = null;
            try { run = Compute(); if (run == null) err = "Yeterli kare kaydedilemedi (oyun simge durumunda olabilir)."; else Save(run); }
            catch (Exception ex) { err = ex.Message; }
            var h = Finished; if (h != null) h(run, err);
        }

        static BenchRun Compute()
        {
            float[] f;
            lock (frames) f = frames.Where(x => x > 0 && x < 1000).ToArray();
            if (f.Length < 50) return null;
            double total = f.Sum(x => (double)x);
            var r = new BenchRun { Start = start, Game = Game, Note = note, Frames = f.Length, Seconds = total / 1000.0 };
            r.Avg = f.Length * 1000.0 / total;
            var sorted = (float[])f.Clone();
            Array.Sort(sorted);
            r.Low1 = 1000.0 / sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.99))];
            r.Low01 = 1000.0 / sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.999))];
            double mean = total / f.Length, var = 0;
            foreach (var x in f) var += (x - mean) * (x - mean);
            r.StdDev = Math.Sqrt(var / f.Length);
            // 1 saniyelik dilimlerle min / max FPS
            double acc = 0; int n = 0; double mn = double.MaxValue, mx = 0;
            foreach (var x in f)
            {
                acc += x; n++;
                if (acc >= 1000) { double fps = n * 1000.0 / acc; mn = Math.Min(mn, fps); mx = Math.Max(mx, fps); acc = 0; n = 0; }
            }
            r.Min = mn == double.MaxValue ? r.Avg : mn;
            r.Max = mx == 0 ? r.Avg : mx;
            return r;
        }

        static void Save(BenchRun r)
        {
            Directory.CreateDirectory(TweakEngine.DataDir);
            File.AppendAllText(File_, r.Serialize() + Environment.NewLine, Encoding.UTF8);
        }

        public static List<BenchRun> History()
        {
            var list = new List<BenchRun>();
            try { if (File.Exists(File_)) foreach (var l in File.ReadAllLines(File_, Encoding.UTF8)) { var r = BenchRun.Parse(l); if (r != null) list.Add(r); } } catch { }
            list.Reverse();
            return list;
        }

        public static void Clear() { try { File.Delete(File_); } catch { } }
    }

    // =====================================================================
    //  SÜRÜCÜ KONTROLÜ
    // =====================================================================
    public static class DriverCheck
    {
        public class Info { public string Gpu = "", Vendor = "", Version = "", Friendly = "", DateText = ""; public int AgeDays = -1; public string Url = "", AppPath = ""; }

        public static Info Get()
        {
            var i = new Info();
            var g = SysInfo.Gpus.FirstOrDefault();
            if (g == null) return i;
            i.Gpu = g.Name; i.Version = g.Driver; i.DateText = g.DriverDate;
            string n = (g.Name + " " + g.Vendor).ToLowerInvariant();
            DateTime d;
            if (DateTime.TryParseExact(g.DriverDate, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) i.AgeDays = (int)(DateTime.Now - d).TotalDays;
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (n.Contains("nvidia"))
            {
                i.Vendor = "NVIDIA";
                // 32.0.16.1088 -> 610.88
                string digits = string.Concat(g.Driver.Split('.').Skip(2)).Replace(".", "");
                if (digits.Length >= 5) { string last5 = digits.Substring(digits.Length - 5); i.Friendly = last5.Substring(0, 3) + "." + last5.Substring(3); }
                i.Url = "https://www.nvidia.com/tr-tr/drivers/";
                foreach (var p in new[] { Path.Combine(pf, @"NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe"), Path.Combine(pf, @"NVIDIA Corporation\NVIDIA GeForce Experience\NVIDIA GeForce Experience.exe") })
                    if (File.Exists(p)) { i.AppPath = p; break; }
            }
            else if (n.Contains("amd") || n.Contains("radeon"))
            {
                i.Vendor = "AMD";
                i.Url = "https://www.amd.com/en/support/download/drivers.html";
                string p = Path.Combine(pf, @"AMD\CNext\CNext\RadeonSoftware.exe");
                if (File.Exists(p)) i.AppPath = p;
            }
            else if (n.Contains("intel"))
            {
                i.Vendor = "Intel";
                i.Url = "https://www.intel.com/content/www/us/en/support/detect.html";
            }
            return i;
        }
    }

    // =====================================================================
    //  GEREKSİZ UYGULAMALAR (BLOATWARE)
    // =====================================================================
    public static class Bloat
    {
        public class App { public string Prefix, Name, Desc, FullName = ""; public bool Default; }

        /// <summary>Kaldırılması güvenli, önceden yüklü Mağaza uygulamaları. Xbox, Mağaza, Fotoğraflar, Hesap Makinesi gibi önemli uygulamalar listede YOK.</summary>
        public static readonly App[] Known = {
            new App { Prefix = "Microsoft.BingNews", Name = "Microsoft Haberler", Desc = "Haber akışı uygulaması", Default = true },
            new App { Prefix = "Microsoft.BingWeather", Name = "Hava Durumu (MSN)", Desc = "Hava durumu uygulaması", Default = true },
            new App { Prefix = "Microsoft.GetHelp", Name = "Yardım Alın", Desc = "Microsoft destek uygulaması", Default = true },
            new App { Prefix = "Microsoft.Getstarted", Name = "İpuçları", Desc = "Windows ipuçları uygulaması", Default = true },
            new App { Prefix = "Microsoft.MicrosoftSolitaireCollection", Name = "Solitaire Collection", Desc = "Reklamlı kart oyunları", Default = true },
            new App { Prefix = "Microsoft.People", Name = "Kişiler", Desc = "Eski kişiler uygulaması", Default = true },
            new App { Prefix = "Microsoft.WindowsFeedbackHub", Name = "Geri Bildirim Merkezi", Desc = "Microsoft'a geri bildirim gönderme", Default = true },
            new App { Prefix = "Microsoft.ZuneVideo", Name = "Filmler ve TV", Desc = "Eski video oynatıcı / mağaza", Default = true },
            new App { Prefix = "Microsoft.MicrosoftOfficeHub", Name = "Microsoft 365 (Office) tanıtımı", Desc = "Office'i tanıtan uygulama (Office'in kendisi değil)", Default = true },
            new App { Prefix = "Microsoft.SkypeApp", Name = "Skype", Desc = "Hizmeti sonlandırılan görüntülü görüşme uygulaması", Default = true },
            new App { Prefix = "Clipchamp.Clipchamp", Name = "Clipchamp", Desc = "Video düzenleyici", Default = true },
            new App { Prefix = "Microsoft.PowerAutomateDesktop", Name = "Power Automate", Desc = "Otomasyon aracı", Default = true },
            new App { Prefix = "Microsoft.WindowsMaps", Name = "Haritalar", Desc = "Windows Haritalar", Default = true },
            new App { Prefix = "Microsoft.549981C3F5F10", Name = "Cortana", Desc = "Kullanımdan kaldırılan sesli asistan", Default = true },
            new App { Prefix = "Microsoft.MixedReality.Portal", Name = "Karma Gerçeklik Portalı", Desc = "Windows MR gözlükleri için", Default = true },
            new App { Prefix = "Microsoft.Microsoft3DViewer", Name = "3D Görüntüleyici", Desc = "3D model görüntüleyici", Default = true },
            new App { Prefix = "Microsoft.Todos", Name = "Microsoft To Do", Desc = "Yapılacaklar listesi", Default = false },
            new App { Prefix = "MSTeams", Name = "Microsoft Teams (kişisel)", Desc = "Kullanıyorsanız kaldırmayın", Default = false },
            new App { Prefix = "MicrosoftTeams", Name = "Microsoft Teams (eski)", Desc = "Kullanıyorsanız kaldırmayın", Default = false },
            new App { Prefix = "Microsoft.YourPhone", Name = "Telefon Bağlantısı", Desc = "Android/iPhone eşleştirme — kullanıyorsanız kaldırmayın", Default = false },
            new App { Prefix = "Microsoft.OutlookForWindows", Name = "Yeni Outlook", Desc = "E-posta — kullanıyorsanız kaldırmayın", Default = false },
            new App { Prefix = "king.com.", Name = "Candy Crush / King oyunları", Desc = "Önceden yüklü reklamlı oyunlar", Default = true },
            new App { Prefix = "Disney.", Name = "Disney+", Desc = "Önceden yüklü uygulama", Default = false },
            new App { Prefix = "SpotifyAB.SpotifyMusic", Name = "Spotify", Desc = "Kullanıyorsanız kaldırmayın", Default = false },
            new App { Prefix = "Facebook.", Name = "Facebook / Instagram", Desc = "Önceden yüklü uygulama", Default = false },
            new App { Prefix = "BytedancePte.Ltd.TikTok", Name = "TikTok", Desc = "Önceden yüklü uygulama", Default = false },
            new App { Prefix = "AmazonVideo.PrimeVideo", Name = "Prime Video", Desc = "Önceden yüklü uygulama", Default = false },
        };

        public static List<App> Installed()
        {
            var list = new List<App>();
            string o = Shell.Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Get-AppxPackage | ForEach-Object { $_.Name + '|' + $_.PackageFullName }\"", 60000);
            var pkgs = o.Split('\n').Select(l => l.Trim()).Where(l => l.Contains("|")).ToList();
            foreach (var k in Known)
            {
                var hit = pkgs.FirstOrDefault(p => p.StartsWith(k.Prefix, StringComparison.OrdinalIgnoreCase));
                if (hit != null) list.Add(new App { Prefix = k.Prefix, Name = k.Name, Desc = k.Desc, Default = k.Default, FullName = hit.Split('|')[1] });
            }
            return list;
        }

        public static string Remove(App a)
        {
            string o = Shell.Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package '" + a.FullName.Replace("'", "") + "'\"", 120000);
            return string.IsNullOrWhiteSpace(o) ? null : o; // başarılıysa çıktı boştur
        }
    }

    // =====================================================================
    //  PING GEÇMİŞİ
    // =====================================================================
    public static class PingLog
    {
        public static bool Enabled { get { return Settings.Bool("pingLog", false); } set { Settings.Set("pingLog", value); if (value) Start(); } }
        public static string Target { get { return Settings.Get("pingLogTarget", "1.1.1.1"); } set { Settings.Set("pingLogTarget", value); } }
        static string File_ { get { return Path.Combine(TweakEngine.DataDir, "pinglog.txt"); } }
        static Thread th;
        static readonly object sync = new object();
        static readonly List<KeyValuePair<DateTime, int>> samples = new List<KeyValuePair<DateTime, int>>();
        static bool loaded;

        public static void Start()
        {
            if (th != null) return;
            th = new Thread(Loop) { IsBackground = true, Name = "PingLog", Priority = ThreadPriority.BelowNormal };
            th.Start();
        }

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (!File.Exists(File_)) return;
                var cut = DateTime.Now.AddDays(-7);
                foreach (var l in File.ReadAllLines(File_))
                {
                    var p = l.Split('|'); long t; int ms;
                    if (p.Length == 2 && long.TryParse(p[0], out t) && int.TryParse(p[1], out ms))
                    {
                        var dt = new DateTime(t);
                        if (dt > cut) samples.Add(new KeyValuePair<DateTime, int>(dt, ms));
                    }
                }
                // eski kayıtları dosyadan temizle
                File.WriteAllLines(File_, samples.Select(s => s.Key.Ticks + "|" + s.Value).ToArray());
            }
            catch { }
        }

        static void Loop()
        {
            lock (sync) Load();
            using (var p = new Ping())
            {
                while (true)
                {
                    if (Enabled)
                    {
                        int ms = -1;
                        try { var r = p.Send(Target, 2000); if (r.Status == IPStatus.Success) ms = (int)r.RoundtripTime; } catch { }
                        var now = DateTime.Now;
                        lock (sync) samples.Add(new KeyValuePair<DateTime, int>(now, ms));
                        try { Directory.CreateDirectory(TweakEngine.DataDir); File.AppendAllText(File_, now.Ticks + "|" + ms + Environment.NewLine); } catch { }
                    }
                    Thread.Sleep(10000);
                }
            }
        }

        public class Bucket { public DateTime Time; public double Avg = -1, Max = -1, Loss; public int Count; }

        /// <summary>Son N saat için dilim istatistikleri.</summary>
        public static List<Bucket> Buckets(int hours, int minutesPerBucket)
        {
            lock (sync)
            {
                Load();
                var end = DateTime.Now;
                var startT = end.AddHours(-hours);
                int n = hours * 60 / minutesPerBucket;
                var list = new List<Bucket>();
                for (int i = 0; i < n; i++) list.Add(new Bucket { Time = startT.AddMinutes(i * minutesPerBucket) });
                var sums = new double[n]; var oks = new int[n]; var loss = new int[n];
                foreach (var s in samples)
                {
                    if (s.Key < startT) continue;
                    int i = (int)((s.Key - startT).TotalMinutes / minutesPerBucket);
                    if (i < 0 || i >= n) continue;
                    list[i].Count++;
                    if (s.Value < 0) loss[i]++;
                    else { sums[i] += s.Value; oks[i]++; if (s.Value > list[i].Max) list[i].Max = s.Value; }
                }
                for (int i = 0; i < n; i++)
                {
                    if (oks[i] > 0) list[i].Avg = sums[i] / oks[i];
                    if (list[i].Count > 0) list[i].Loss = loss[i] * 100.0 / list[i].Count;
                }
                return list;
            }
        }

        public static string Report(int hours)
        {
            var b = Buckets(hours, 60).Where(x => x.Count > 0).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("CoreTune Ping Raporu — hedef: " + Target + " — " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            sb.AppendLine("Saat           Ort(ms)  Maks(ms)  Kayıp(%)  Ölçüm");
            foreach (var x in b)
                sb.AppendLine(x.Time.ToString("dd.MM HH:00") + "    " + (x.Avg < 0 ? "  —" : x.Avg.ToString("0").PadLeft(5)) + "    " + (x.Max < 0 ? "  —" : x.Max.ToString("0").PadLeft(6)) + "    " + x.Loss.ToString("0.0").PadLeft(6) + "    " + x.Count);
            return sb.ToString();
        }

        public static void ExportCsv(string path)
        {
            lock (sync)
                File.WriteAllLines(path, new[] { "zaman;ping_ms" }.Concat(samples.Select(s => s.Key.ToString("yyyy-MM-dd HH:mm:ss") + ";" + (s.Value < 0 ? "kayip" : s.Value.ToString()))).ToArray(), Encoding.UTF8);
        }
    }

    // =====================================================================
    //  WINDOWS UPDATE DURAKLATMA ve OYUN SIRASINDA DURDURMA
    // =====================================================================
    public static class UpdatePause
    {
        const string Key = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        static readonly string[] Names = { "PauseUpdatesStartTime", "PauseUpdatesExpiryTime", "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime", "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime" };

        public static DateTime? PausedUntil
        {
            get
            {
                var v = TweakEngine.Read(RegistryHive.LocalMachine, Key, "PauseUpdatesExpiryTime") as string;
                DateTime d;
                if (v != null && DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) && d > DateTime.UtcNow) return d.ToLocalTime();
                return null;
            }
        }

        /// <summary>Windows Ayarlar'daki "Güncellemeleri duraklat" ile aynı değerleri yazar.</summary>
        public static void Pause(int days)
        {
            string s = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), e = DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-ddTHH:mm:ssZ");
            foreach (var n in Names) TweakEngine.Write(RegistryHive.LocalMachine, Key, n, n.Contains("Start") ? s : e, RegistryValueKind.String);
        }

        public static void Resume() { foreach (var n in Names) TweakEngine.Delete(RegistryHive.LocalMachine, Key, n); }

        // Oyun sırasında: indirme / teslim hizmetlerini geçici durdur, oyun bitince yeniden başlat
        static readonly string[] Services = { "wuauserv", "BITS", "DoSvc", "UsoSvc" };
        static readonly List<string> stopped = new List<string>();

        public static void StopForGame()
        {
            stopped.Clear();
            foreach (var s in Services)
            {
                string q = Shell.Run("sc", "query " + s, 8000);
                if (q.Contains("RUNNING"))
                {
                    // Önce diske yazılır: durdurma sırasında çökse bile hizmet sonraki açılışta yeniden başlatılır.
                    stopped.Add(s);
                    SessionState.SaveServices(stopped);
                    Shell.Run("sc", "stop " + s, 15000);
                }
            }
        }

        public static void RestoreAfterGame()
        {
            foreach (var s in stopped) Shell.Run("sc", "start " + s, 15000);
            stopped.Clear();
            SessionState.SaveServices(stopped);
        }

        /// <summary>Önceki (çöken) oturumdan kalan hizmetleri yeniden başlatır.</summary>
        public static void StartServices(IEnumerable<string> names)
        {
            foreach (var s in names)
                if (Services.Contains(s, StringComparer.OrdinalIgnoreCase)) Shell.Run("sc", "start " + s, 15000);
        }
    }

    // =====================================================================
    //  KALICI İŞLEM ÖNCELİĞİ (Image File Execution Options → PerfOptions)
    // =====================================================================
    public static class PersistentPriority
    {
        const string Root = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\";

        /// <summary>priority: 1 normalin üstü, 2 yüksek; 0 kaldır.</summary>
        public static void Set(string exePath, int priority)
        {
            string exe = Path.GetFileName(exePath);
            if (string.IsNullOrEmpty(exe)) return;
            if (priority <= 0)
            {
                TweakEngine.Delete(RegistryHive.LocalMachine, Root + exe + @"\PerfOptions", "CpuPriorityClass");
                return;
            }
            TweakEngine.Write(RegistryHive.LocalMachine, Root + exe + @"\PerfOptions", "CpuPriorityClass", priority == 2 ? 3 : 6, RegistryValueKind.DWord);
        }
    }
}
