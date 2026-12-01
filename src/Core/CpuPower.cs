using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace CoreTune
{
    /// <summary>
    /// Etkin güç planındaki işlemci ayarlarını (turbo modu, EPP, min/maks durum) powercfg ile okur/yazar.
    /// İlk değişiklikte orijinal değerler Settings'e yedeklenir; "Varsayılan" bunları geri yükler.
    /// </summary>
    public static class CpuPower
    {
        const string Sub = "54533251-82be-4824-96c1-47b60b740d00";      // SUB_PROCESSOR
        const string Boost = "be337238-0d82-4146-a960-4f3749d470c7";    // PERFBOOSTMODE
        const string Epp = "36687f9e-e3a5-4dbf-b1dc-15eb381c6863";      // PERFEPP
        const string MinState = "893dee8e-2bef-41e0-89c6-b55d0929964c"; // PROCTHROTTLEMIN
        const string MaxState = "bc5038f7-23e0-4960-96da-33abaf5935ec"; // PROCTHROTTLEMAX

        public enum Mode { Default, Cool, Silent, Custom, Quality }

        static readonly Regex Hex = new Regex(@"0x([0-9a-fA-F]+)", RegexOptions.Compiled);

        /// <summary>AC (prizde) değerini döndürür; okunamazsa -1.</summary>
        public static int Read(string setting) { int ac, dc; ReadBoth(setting, out ac, out dc); return ac; }

        static void ReadBoth(string setting, out int ac, out int dc)
        {
            ac = dc = -1;
            // Çıktının son iki onaltılık değeri her dilde "Geçerli AC" ve "Geçerli DC" satırlarıdır.
            // /qh: turbo modu gibi gizli ayarları da gösterir (/q bunları boş döndürür).
            string o = Shell.Run("powercfg", "/qh SCHEME_CURRENT " + Sub + " " + setting, 8000);
            if (o.IndexOf(setting, StringComparison.OrdinalIgnoreCase) < 0) return; // ayar bu sistemde yok
            var m = Hex.Matches(o);
            if (m.Count < 2) return;
            try
            {
                ac = Convert.ToInt32(m[m.Count - 2].Groups[1].Value, 16);
                dc = Convert.ToInt32(m[m.Count - 1].Groups[1].Value, 16);
            }
            catch { ac = dc = -1; }
        }

        static void Write(string setting, int ac, int dc) { Write(setting, ac, dc, "SCHEME_CURRENT"); }

        static void Write(string setting, int ac, int dc, string scheme)
        {
            Shell.Run("powercfg", "/setacvalueindex " + scheme + " " + Sub + " " + setting + " " + ac, 8000);
            Shell.Run("powercfg", "/setdcvalueindex " + scheme + " " + Sub + " " + setting + " " + dc, 8000);
        }

        static void Activate() { Shell.Run("powercfg", "/setactive SCHEME_CURRENT", 8000); }

        public static int MinStatePct { get { return Read(MinState); } }

        /// <summary>
        /// Etkin planın GERÇEK değerleri tam performans mı? (turbo açık/agresif ve EPP ≈ 0)
        /// CoreTune hiç dokunmamış olsa bile (ör. Nihai Performans planı bu değerlerle gelir) true döner.
        /// </summary>
        public static bool FullPerformanceNow
        {
            get
            {
                int boost = Read(Boost), epp = Read(Epp);
                return (boost == 1 || boost == 2 || boost == 5) && epp >= 0 && epp <= 10;
            }
        }

        static readonly Regex GuidRx = new Regex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.Compiled);

        static string ActiveScheme()
        {
            var m = GuidRx.Match(Shell.Run("powercfg", "/getactivescheme", 8000));
            return m.Success ? m.Value.ToLowerInvariant() : "current";
        }

        /// <summary>Yedek her güç planı için ayrı tutulur: bir planın orijinal değerleri asla başka plana yazılmaz.</summary>
        static string BackupKey()
        {
            // 1.4.1 öncesi tek yedek Dengeli planda alınmıştı: o plana taşı.
            string legacy = Settings.Get("cpuPwrBackup", "");
            if (legacy != "")
            {
                if (Settings.Get("cpuPwrBackup_" + PowerPlans.Balanced, "") == "") Settings.Set("cpuPwrBackup_" + PowerPlans.Balanced, legacy);
                Settings.Set("cpuPwrBackup", "");
            }
            return "cpuPwrBackup_" + ActiveScheme();
        }

        public static Mode Current()
        {
            if (GameBoostActive) return suspended; // oyun bitince bu moda dönülecek
            int boost = Read(Boost), epp = Read(Epp);
            bool backed = Settings.Get(BackupKey(), "") != "";
            if (boost == 0) return Mode.Silent;
            if (backed && boost == 4 && epp == 50) return Mode.Cool;
            if (backed && boost == 2 && epp == 0) return Mode.Quality;
            if (!backed) return Mode.Default;
            return Mode.Custom;
        }

        static void BackupIfNeeded()
        {
            string key = BackupKey();
            if (Settings.Get(key, "") != "") return;
            var parts = new List<string>();
            foreach (var s in new[] { Boost, Epp, MaxState })
            {
                int ac, dc; ReadBoth(s, out ac, out dc);
                parts.Add(s + ":" + ac + ":" + dc);
            }
            Settings.Set(key, string.Join(";", parts.ToArray()));
        }

        /// <summary>Seçilen modu etkin güç planına uygular.</summary>
        public static void Apply(Mode mode)
        {
            SetSuspended(Mode.Default); // kullanıcının seçimi, oyun sırasında askıya alınmış modun yerine geçer
            if (mode == Mode.Default) { Restore(); return; }
            BackupIfNeeded();
            // Turbo modu ayarı varsayılanda gizlidir; Gelişmiş Güç Ayarları'nda da görünsün.
            Shell.Run("powercfg", "-attributes " + Sub + " " + Boost + " -ATTRIB_HIDE", 8000);
            if (mode == Mode.Cool)
            {
                Write(Boost, 4, 4);      // Verimli Agresif: turbo var ama küçük yüklerde hemen sıçramaz
                Write(Epp, 50, 60);      // enerji/performans tercihini verimliliğe doğru kaydır
                Write(MaxState, 100, 100);
            }
            else if (mode == Mode.Silent)
            {
                Write(Boost, 0, 0);      // turbo kapalı: taban saat hızında kalır
                Write(Epp, 50, 60);
                Write(MaxState, 100, 100);
            }
            else if (mode == Mode.Quality)
            {
                Write(Boost, 2, 2);      // Agresif: yük gelince turbo anında en yükseğe çıkar
                Write(Epp, 0, 25);       // enerji tercihi tamamen performansa
                Write(MaxState, 100, 100);
            }
            Activate();
        }

        /// <summary>CoreTune'un HER güç planında yaptığı işlemci değişikliklerini yedekten geri yazar ve yedekleri siler.</summary>
        public static int RestoreAllPlans()
        {
            SetSuspended(Mode.Default);
            BackupKey(); // eski tek yedeği plan anahtarına taşır
            int n = 0;
            foreach (var key in Settings.Keys().Where(k => k.StartsWith("cpuPwrBackup_", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                string bk = Settings.Get(key, "");
                if (bk != "")
                {
                    string scheme = key.Substring("cpuPwrBackup_".Length);
                    if (!GuidRx.IsMatch(scheme)) scheme = "SCHEME_CURRENT";
                    foreach (var p in bk.Split(';'))
                    {
                        var f = p.Split(':');
                        int ac, dc;
                        if (f.Length == 3 && int.TryParse(f[1], out ac) && int.TryParse(f[2], out dc) && ac >= 0 && dc >= 0) Write(f[0], ac, dc, scheme);
                    }
                    n++;
                }
                Settings.Set(key, "");
            }
            Activate();
            return n;
        }

        public static void Restore()
        {
            string key = BackupKey();
            if (!WriteBackupValues()) return;
            Settings.Set(key, "");
        }

        /// <summary>Etkin planın yedekteki orijinal değerlerini yazar ama yedeği silmez (oyun sırasında geçici tam performans için).</summary>
        static bool WriteBackupValues()
        {
            string bk = Settings.Get(BackupKey(), "");
            if (string.IsNullOrEmpty(bk)) return false;
            foreach (var p in bk.Split(';'))
            {
                var f = p.Split(':');
                int ac, dc;
                if (f.Length == 3 && int.TryParse(f[1], out ac) && int.TryParse(f[2], out dc) && ac >= 0 && dc >= 0) Write(f[0], ac, dc);
            }
            Activate();
            return true;
        }

        // ---------------- Oyunda otomatik tam performans ----------------
        public static bool AutoGame { get { return Settings.Bool("cpuAutoGame", true); } set { Settings.Set("cpuAutoGame", value); } }
        static Mode suspended = Mode.Default;   // oyun başlarken askıya alınan mod
        public static bool GameBoostActive { get { return suspended != Mode.Default; } }

        /// <summary>Askıdaki mod diske de yazılır: CoreTune oyun sırasında kapanırsa bir sonraki açılışta geri uygulanır.</summary>
        static void SetSuspended(Mode m)
        {
            if (suspended == m) return;
            suspended = m;
            SessionState.SaveCpuMode((int)m);
        }

        /// <summary>Oyun başladığında (güç planı değişmeden ÖNCE) çağrılır: Serin/Sessiz modu askıya alır.</summary>
        public static void OnGameStart()
        {
            if (!AutoGame || GameBoostActive) return;
            var m = Current();
            if (m != Mode.Cool && m != Mode.Silent) return;
            if (WriteBackupValues()) SetSuspended(m);
        }

        /// <summary>Oyun kapandığında (güç planı geri alındıktan SONRA) çağrılır: askıya alınan modu geri uygular.</summary>
        public static void OnGameEnd()
        {
            var m = suspended;
            if (m == Mode.Default) return;
            SetSuspended(Mode.Default);
            Apply(m);
        }

        public static string ModeName(Mode m)
        {
            switch (m)
            {
                case Mode.Cool: return "Boşta Serin";
                case Mode.Silent: return "Sessiz (Turbo Kapalı)";
                case Mode.Quality: return "Kaliteli Performans";
                case Mode.Custom: return "Özel";
                default: return "Windows Varsayılanı";
            }
        }
    }

    /// <summary>Tek tıkla tam sıfırlama ve "Kaliteli Performans" modu.</summary>
    public static class Optimizer
    {
        /// <summary>CoreTune'un yaptığı her şeyi geri alır: kayıt defteri ayarları, tüm planlardaki CPU modu, güç planı → Dengeli.</summary>
        // Tepsi menüsü ve Performans sayfası farklı iş parçacıklarından çağırabilir; işlemler sırayla çalışır.
        static readonly object gate = new object();

        public static int ResetAll()
        {
            lock (gate) return ResetAllCore();
        }

        static int ResetAllCore()
        {
            // Yalnızca CoreTune'un değiştirdiği (yedeği olan) ayarlar geri alınır; kullanıcının kendi yaptığı
            // veya grup ilkesiyle gelen değerlere dokunulmaz.
            var applied = TweakEngine.All.Where(t => TweakEngine.HasBackup(t)).ToList();
            foreach (var t in applied) { try { TweakEngine.Revert(t); } catch { } }
            try { TweakEngine.RevertAllFromBackup(); } catch { }
            try { CpuPower.RestoreAllPlans(); } catch { }
            try { PowerPlans.SetActive(PowerPlans.Balanced); } catch { }
            return applied.Count;
        }

        /// <summary>
        /// Önce her şeyi sıfırlar, sonra görüntü kalitesine dokunmayan performans ayarlarını uygular:
        /// Yüksek Performans planı + turbo Agresif / EPP 0 + "Kaliteyi Koruyan Performans" profilindeki ayarlar.
        /// Oyun grafiklerine, çözünürlüğe ve Windows'un görünümüne dokunmaz.
        /// </summary>
        public static string ApplyQualityPerformance()
        {
            lock (gate)
            {
                ResetAllCore();
                var ids = Catalog.Presets().First(p => p.Id == "quality").Ids;
                int ok = 0;
                foreach (var t in ids.Select(id => TweakEngine.All.FirstOrDefault(x => x.Id == id)).Where(t => t != null && t.Available && !t.IsApplied()))
                {
                    try { TweakEngine.Apply(t); ok++; } catch { }
                }
                string plan = "Dengeli";
                if (PowerPlans.List().Any(p => p.Guid == PowerPlans.High)) { PowerPlans.SetActive(PowerPlans.High); plan = "Yüksek Performans"; }
                CpuPower.Apply(CpuPower.Mode.Quality);
                return ok + " ayar uygulandı, güç planı: " + plan + ", CPU: turbo Agresif + EPP 0";
            }
        }

        /// <summary>
        /// Maksimum Performans: önce her şey sıfırlanır, sonra "Maksimum Performans" profilinin tüm ayarları
        /// (Kaliteli Performans + animasyon / saydamlık / güç kısıtlama / telemetri / gereksiz hizmetler),
        /// Nihai Performans güç planı (yoksa Yüksek Performans) ve turbo Agresif / EPP 0.
        /// </summary>
        public static string ApplyMaxPerformance()
        {
            lock (gate)
            {
                ResetAllCore();
                var ids = Catalog.Presets().First(p => p.Id == "max").Ids;
                int ok = 0;
                foreach (var t in ids.Select(id => TweakEngine.All.FirstOrDefault(x => x.Id == id)).Where(t => t != null && t.Available && !t.IsApplied()))
                {
                    try { TweakEngine.Apply(t); ok++; } catch { }
                }
                string plan = PowerPlans.EnableUltimate();
                if (plan == null)
                {
                    plan = "Dengeli";
                    if (PowerPlans.List().Any(p => p.Guid == PowerPlans.High)) { PowerPlans.SetActive(PowerPlans.High); plan = "Yüksek Performans (bu bilgisayarda Nihai Performans planına izin verilmiyor)"; }
                }
                CpuPower.Apply(CpuPower.Mode.Quality);
                return ok + " ayar uygulandı, güç planı: " + plan + ", CPU: turbo Agresif + EPP 0";
            }
        }

        /// <summary>
        /// Boşta Serin / Sessiz: performans ayarları korunur, güç planı Dengeli yapılır (Yüksek / Nihai planlar işlemciyi
        /// boşta da yüksek tuttuğu için serinlik sağlamaz) ve işlemci modu bu plana uygulanır.
        /// </summary>
        public static string ApplyCoolMode(CpuPower.Mode m)
        {
            lock (gate)
            {
                try { CpuPower.RestoreAllPlans(); } catch { }
                PowerPlans.SetActive(PowerPlans.Balanced);
                CpuPower.Apply(m);
                return "güç planı: Dengeli, CPU: " + CpuPower.ModeName(m);
            }
        }
    }

    /// <summary>Performans sayfasındaki tek seçimlik modlar.</summary>
    public enum PerfMode { None, Max, Quality, Default, Cool, Silent, Laptop }

    /// <summary>Olay günlüğünden donanım kararlılığı işaretlerini okur (yalnızca okuma — hiçbir şey değiştirmez).</summary>
    public static class Stability
    {
        public class Report
        {
            public int Days, Whea, WheaCpu, UnexpectedOff, BugChecks;
            public DateTime? LastWhea, LastBad;
            public string Error;
            public bool Bad { get { return WheaCpu > 0 || BugChecks > 0 || UnexpectedOff > 0; } }
        }

        static int Count(string xpath, out DateTime? last, Func<System.Diagnostics.Eventing.Reader.EventRecord, bool> filter)
        {
            last = null;
            int n = 0;
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, xpath);
            using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
            {
                System.Diagnostics.Eventing.Reader.EventRecord e;
                while ((e = r.ReadEvent()) != null && n < 5000)
                {
                    using (e)
                    {
                        if (filter != null && !filter(e)) continue;
                        n++;
                        if (e.TimeCreated.HasValue && (!last.HasValue || e.TimeCreated > last)) last = e.TimeCreated;
                    }
                }
            }
            return n;
        }

        public static Report Check(int days)
        {
            var rep = new Report { Days = days };
            long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
            string time = "TimeCreated[timediff(@SystemTime) <= " + ms + "]";
            try
            {
                DateTime? l1, l2, l3, l4;
                rep.Whea = Count("*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and " + time + "]]", out l1, null);
                // İşlemci kaynaklı WHEA kayıtları (ör. ID 18/19, "Processor Core" / "Cache Hierarchy" bileşenleri) undervolt kararsızlığının tipik işaretidir.
                rep.WheaCpu = Count("*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=18 or EventID=19 or EventID=1) and " + time + "]]", out l2,
                    e => { string d = ""; try { d = e.FormatDescription() ?? ""; } catch { } return d.IndexOf("Processor", StringComparison.OrdinalIgnoreCase) >= 0 || d.IndexOf("İşlemci", StringComparison.OrdinalIgnoreCase) >= 0 || d.IndexOf("Cache", StringComparison.OrdinalIgnoreCase) >= 0 || e.Id == 18; });
                rep.UnexpectedOff = Count("*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41 and " + time + "]]", out l3, null);
                rep.BugChecks = Count("*[System[EventID=1001 and (Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] or Provider[@Name='BugCheck']) and " + time + "]]", out l4, null);
                rep.LastWhea = l1;
                foreach (var d in new[] { l2, l3, l4 }) if (d.HasValue && (!rep.LastBad.HasValue || d > rep.LastBad)) rep.LastBad = d;
            }
            catch (Exception ex) { rep.Error = ex.Message; }
            return rep;
        }

        public static string Describe(Report r)
        {
            if (r.Error != null) return "Olay günlüğü okunamadı: " + r.Error;
            var sb = new System.Text.StringBuilder();
            sb.Append("Son " + r.Days + " gün (Windows olay günlüğü):\n\n");
            sb.Append((r.WheaCpu > 0 ? "✗ " : "✓ ") + "İşlemci kaynaklı WHEA hatası: " + r.WheaCpu + "\n");
            sb.Append("   (tüm WHEA kayıtları: " + r.Whea + (r.LastWhea.HasValue ? ", son: " + r.LastWhea.Value.ToString("dd.MM.yyyy HH:mm") : "") + ")\n");
            sb.Append((r.BugChecks > 0 ? "✗ " : "✓ ") + "Mavi ekran (BugCheck): " + r.BugChecks + "\n");
            sb.Append((r.UnexpectedOff > 0 ? "⚠ " : "✓ ") + "Beklenmedik kapanma / yeniden başlama (Kernel-Power 41): " + r.UnexpectedOff + "\n");
            if (r.LastBad.HasValue) sb.Append("\nSon sorun kaydı: " + r.LastBad.Value.ToString("dd.MM.yyyy HH:mm") + "\n");
            sb.Append("\n");
            if (r.WheaCpu > 0 || r.BugChecks > 0)
                sb.Append("Değerlendirme: Kararsızlık işareti var. Curve Optimizer / undervolt kullanıyorsanız değeri 5 adım azaltın (ör. -15 → -10) ve " +
                          "bir hafta sonra tekrar kontrol edin. Hata, ayarı değiştirdiğiniz tarihten sonra başladıysa sebep büyük olasılıkla odur.");
            else if (r.UnexpectedOff > 0)
                sb.Append("Değerlendirme: Beklenmedik kapanma kaydı var. Elektrik kesintisi veya güç tuşuyla kapatma da bu kaydı oluşturur; " +
                          "kendiliğinden yeniden başlama / donma yaşadıysanız undervolt'u azaltmayı düşünün.");
            else
                sb.Append("Değerlendirme: Kararsızlık işareti yok. Undervolt ayarınız şimdilik sorunsuz görünüyor; birkaç gün oyun oynadıktan sonra tekrar kontrol edin.");
            return sb.ToString();
        }
    }

    /// <summary>5 dakikalık boşta ölçümü: ortalama frekans/sıcaklık/güç ve işlemciyi uyandıranlar. Sonuçlar geçmişe kaydedilir.</summary>
    public static class IdleTest
    {
        public class Result
        {
            public DateTime At;
            public string Mode = "";
            public double Mhz, Temp, Watt, Load;
            public string Culprits = "";

            public string Serialize()
            {
                var c = System.Globalization.CultureInfo.InvariantCulture;
                return At.ToString("o") + "|" + Mode.Replace("|", "/") + "|" + Mhz.ToString("0", c) + "|" + Temp.ToString("0.0", c) + "|" +
                       Watt.ToString("0.0", c) + "|" + Load.ToString("0.0", c) + "|" + Culprits.Replace("|", "/");
            }

            public static Result Parse(string l)
            {
                var p = l.Split('|');
                if (p.Length < 7) return null;
                var c = System.Globalization.CultureInfo.InvariantCulture;
                try
                {
                    return new Result
                    {
                        At = DateTime.Parse(p[0], c, System.Globalization.DateTimeStyles.RoundtripKind), Mode = p[1],
                        Mhz = double.Parse(p[2], c), Temp = double.Parse(p[3], c), Watt = double.Parse(p[4], c), Load = double.Parse(p[5], c), Culprits = p[6]
                    };
                }
                catch { return null; }
            }

            public string Line()
            {
                return At.ToString("dd.MM HH:mm") + "  •  " + Mode + "  •  " + (Mhz > 0 ? (Mhz / 1000).ToString("0.00") + " GHz" : "— GHz") + "  •  " +
                       (Temp > 0 ? Temp.ToString("0") + " °C" : "— °C") + "  •  " + (Watt > 0 ? Watt.ToString("0") + " W" : "— W") + "  •  %" + Load.ToString("0") + " yük";
            }
        }

        static string File_ { get { return System.IO.Path.Combine(TweakEngine.DataDir, "idletests.txt"); } }
        public const int Seconds = 300;

        public static volatile bool Running;
        public static volatile int Elapsed;
        static volatile bool cancel;

        public static void Cancel() { cancel = true; }

        public static List<Result> History()
        {
            var list = new List<Result>();
            try
            {
                if (System.IO.File.Exists(File_))
                    foreach (var l in System.IO.File.ReadAllLines(File_, System.Text.Encoding.UTF8)) { var r = Result.Parse(l); if (r != null) list.Add(r); }
            }
            catch { }
            list.Reverse();
            return list;
        }

        /// <summary>Arka planda çalışır; bitince (iptal edilirse null) sonucu döndürür.</summary>
        public static void Run(string modeName, Action<Result> done)
        {
            if (Running) return;
            Running = true; cancel = false; Elapsed = 0;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                Result res = null;
                try
                {
                    var w = new CpuWakers();
                    w.Sample(0);
                    var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    double mhz = 0, temp = 0, watt = 0, load = 0; int nM = 0, nT = 0, nW = 0, nL = 0;
                    for (int i = 1; i <= Seconds && !cancel; i++)
                    {
                        System.Threading.Thread.Sleep(1000);
                        Elapsed = i;
                        var s = HwMonitor.Latest;
                        if (s != null)
                        {
                            if (s.CpuMhz > 0) { mhz += s.CpuMhz; nM++; }
                            if (s.CpuTemp > 0) { temp += s.CpuTemp; nT++; }
                            if (s.CpuPower > 0) { watt += s.CpuPower; nW++; }
                            if (s.CpuPct >= 0) { load += s.CpuPct; nL++; }
                        }
                        if (i % 15 == 0)
                            foreach (var it in w.Sample(8)) { double v; totals.TryGetValue(it.Name, out v); totals[it.Name] = v + it.Pct; }
                    }
                    if (!cancel)
                    {
                        int samples = Seconds / 15;
                        res = new Result
                        {
                            At = DateTime.Now, Mode = modeName,
                            Mhz = nM > 0 ? mhz / nM : -1, Temp = nT > 0 ? temp / nT : -1, Watt = nW > 0 ? watt / nW : -1, Load = nL > 0 ? load / nL : 0,
                            Culprits = string.Join(", ", totals.Where(x => x.Key != "CoreTune").OrderByDescending(x => x.Value).Take(5)
                                                            .Select(x => x.Key + " %" + (x.Value / samples).ToString("0.0")).ToArray())
                        };
                        try
                        {
                            System.IO.Directory.CreateDirectory(TweakEngine.DataDir);
                            System.IO.File.AppendAllText(File_, res.Serialize() + Environment.NewLine, System.Text.Encoding.UTF8);
                        }
                        catch { }
                    }
                }
                catch { }
                Running = false;
                if (done != null) done(res);
            });
        }
    }

    /// <summary>Etkin ekranın yenileme hızını, aynı çözünürlükte desteklenen en yüksek hızla karşılaştırır.</summary>
    public static class DisplayCheck
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct DEVMODE
        {
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);

        public class Info { public string Device; public int W, H, Hz, MaxHz; public bool Ok { get { return Hz >= MaxHz - 1; } } }

        public static List<Info> Check()
        {
            var list = new List<Info>();
            foreach (var scr in System.Windows.Forms.Screen.AllScreens)
            {
                var cur = new DEVMODE { dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(DEVMODE)) };
                if (!EnumDisplaySettings(scr.DeviceName, -1, ref cur)) continue; // ENUM_CURRENT_SETTINGS
                var info = new Info { Device = scr.DeviceName.Replace(@"\\.\", ""), W = cur.dmPelsWidth, H = cur.dmPelsHeight, Hz = cur.dmDisplayFrequency, MaxHz = cur.dmDisplayFrequency };
                var dm = new DEVMODE { dmSize = cur.dmSize };
                for (int i = 0; i < 2000 && EnumDisplaySettings(scr.DeviceName, i, ref dm); i++)
                    if (dm.dmPelsWidth == cur.dmPelsWidth && dm.dmPelsHeight == cur.dmPelsHeight && dm.dmDisplayFrequency > info.MaxHz) info.MaxHz = dm.dmDisplayFrequency;
                list.Add(info);
            }
            return list;
        }
    }

    /// <summary>CoreTune ayarlarını ve oyun profillerini tek dosyaya aktarır / geri yükler.</summary>
    public static class SettingsTransfer
    {
        // Makineye özel değerler taşınmaz: orijinal kayıt defteri yedekleri, güç planı yedeği.
        static bool Skip(string key) { return key.StartsWith("cpuPwrBackup", StringComparison.OrdinalIgnoreCase); }

        public static void Export(string path)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("#CoreTune-Ayarlar v1");
            string sf = System.IO.Path.Combine(TweakEngine.DataDir, "settings.txt");
            if (System.IO.File.Exists(sf))
                foreach (var l in System.IO.File.ReadAllLines(sf, System.Text.Encoding.UTF8))
                {
                    int i = l.IndexOf('=');
                    if (i > 0 && !Skip(l.Substring(0, i))) sb.AppendLine("S:" + l);
                }
            string pf = System.IO.Path.Combine(TweakEngine.DataDir, "profiles.txt");
            if (System.IO.File.Exists(pf))
                foreach (var l in System.IO.File.ReadAllLines(pf, System.Text.Encoding.UTF8)) if (l.Trim() != "") sb.AppendLine("P:" + l);
            System.IO.File.WriteAllText(path, sb.ToString(), System.Text.Encoding.UTF8);
        }

        /// <summary>Hata yoksa null; içe aktarılan ayar ve profil sayısını döndürür.</summary>
        public static string Import(string path, out int settings, out int profiles)
        {
            settings = profiles = 0;
            var lines = System.IO.File.ReadAllLines(path, System.Text.Encoding.UTF8);
            if (lines.Length == 0 || !lines[0].StartsWith("#CoreTune-Ayarlar")) return "Bu dosya bir CoreTune ayar dosyası değil.";
            var prof = new List<string>();
            foreach (var l in lines.Skip(1))
            {
                if (l.StartsWith("S:"))
                {
                    string kv = l.Substring(2); int i = kv.IndexOf('=');
                    if (i > 0 && !Skip(kv.Substring(0, i))) { Settings.Set(kv.Substring(0, i), kv.Substring(i + 1)); settings++; }
                }
                else if (l.StartsWith("P:")) prof.Add(l.Substring(2));
            }
            if (prof.Count > 0)
            {
                var parsed = prof.Select(GameProfile.Parse).Where(g => g != null).ToList();
                foreach (var g in parsed)
                {
                    var ex = Games.Profiles.FirstOrDefault(x => string.Equals(x.Exe, g.Exe, StringComparison.OrdinalIgnoreCase));
                    if (ex != null) Games.Profiles.Remove(ex);
                    Games.Profiles.Add(g);
                    profiles++;
                }
                Games.Save();
            }
            return null;
        }
    }

    /// <summary>İşlemciyi en çok uyandıran süreçleri, iki örnek arasındaki CPU süresi farkıyla bulur (WMI'dan çok daha hafif).</summary>
    public class CpuWakers
    {
        readonly Dictionary<int, TimeSpan> prev = new Dictionary<int, TimeSpan>();
        DateTime prevAt = DateTime.MinValue;

        public class Item { public string Name; public double Pct; }

        public List<Item> Sample(int top)
        {
            var now = DateTime.UtcNow;
            var cur = new Dictionary<int, TimeSpan>();
            var names = new Dictionary<int, string>();
            foreach (var p in Process.GetProcesses())
            {
                try { cur[p.Id] = p.TotalProcessorTime; names[p.Id] = p.ProcessName; }
                catch { }
                finally { p.Dispose(); }
            }
            var res = new List<Item>();
            double sec = (now - prevAt).TotalSeconds;
            if (prevAt != DateTime.MinValue && sec > 0.2)
            {
                double denom = sec * Environment.ProcessorCount;
                var byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in cur)
                {
                    TimeSpan old;
                    if (!prev.TryGetValue(kv.Key, out old)) continue;
                    double pct = (kv.Value - old).TotalSeconds / denom * 100.0;
                    if (pct <= 0) continue;
                    string n = names[kv.Key];
                    double v; byName.TryGetValue(n, out v); byName[n] = v + pct;
                }
                res = byName.Where(x => x.Key != "Idle").OrderByDescending(x => x.Value).Take(top)
                            .Select(x => new Item { Name = x.Key, Pct = x.Value }).ToList();
            }
            prev.Clear();
            foreach (var kv in cur) prev[kv.Key] = kv.Value;
            prevAt = now;
            return res;
        }
    }
}
