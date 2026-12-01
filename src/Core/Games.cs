using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace CoreTune
{
    /// <summary>Basit anahtar=değer ayar deposu (ProgramData\CoreTune\settings.txt).</summary>
    public static class Settings
    {
        static Dictionary<string, string> d;
        static readonly object sync = new object(); // UI, oyun izleyici, ping ve CPU iş parçacıkları aynı anda kullanır
        static string File_ { get { return Path.Combine(TweakEngine.DataDir, "settings.txt"); } }

        static void Load()
        {
            if (d != null) return;
            var n = new Dictionary<string, string>();
            try
            {
                if (File.Exists(File_))
                    foreach (var l in File.ReadAllLines(File_, Encoding.UTF8))
                    {
                        int i = l.IndexOf('=');
                        if (i > 0) n[l.Substring(0, i)] = l.Substring(i + 1);
                    }
            }
            catch { }
            d = n; // tamamen doldurulduktan sonra yayınlanır
        }

        public static string Get(string k, string def) { lock (sync) { Load(); string v; return d.TryGetValue(k, out v) ? v : def; } }
        public static bool Bool(string k, bool def) { return Get(k, def ? "1" : "0") == "1"; }
        public static string[] Keys() { lock (sync) { Load(); return d.Keys.ToArray(); } }
        public static int Int(string k, int def) { int v; return int.TryParse(Get(k, def.ToString()), out v) ? v : def; }

        public static void Set(string k, object v)
        {
            lock (sync)
            {
                Load();
                d[k] = v is bool ? ((bool)v ? "1" : "0") : v.ToString();
                try
                {
                    Directory.CreateDirectory(TweakEngine.DataDir);
                    File.WriteAllLines(File_, d.Select(x => x.Key + "=" + x.Value).ToArray(), Encoding.UTF8);
                }
                catch { }
            }
        }

        public static bool Watcher { get { return Bool("watcher", true); } set { Set("watcher", value); } }
        public static bool TrayOnClose { get { return Bool("trayOnClose", true); } set { Set("trayOnClose", value); } }
        public static int OverlayCorner { get { return Int("overlayCorner", 0); } set { Set("overlayCorner", value); } }
        public static bool TrayHintShown { get { return Bool("trayHint", false); } set { Set("trayHint", value); } }
    }

    public class GameProfile
    {
        public string Name = "", Exe = "";
        public bool Enabled = true;
        public int Power = 2;      // 0 değiştirme, 1 Yüksek Performans, 2 Nihai Performans
        public int Priority = 1;   // 0 Normal, 1 Normalin üstü, 2 Yüksek
        public bool Overlay = true, Record = true, Gpu = false;
        public bool PersistPriority = false, PauseUpdates = false;
        public string CloseApps = "";

        public string ExeName { get { return Path.GetFileNameWithoutExtension(Exe); } }

        static string Clean(string s) { return (s ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " "); }

        public string Serialize()
        {
            return string.Join("|", new[] { Clean(Name), Clean(Exe), Enabled ? "1" : "0", Power.ToString(), Priority.ToString(),
                Overlay ? "1" : "0", Record ? "1" : "0", Gpu ? "1" : "0", Clean(CloseApps), PersistPriority ? "1" : "0", PauseUpdates ? "1" : "0" });
        }

        public static GameProfile Parse(string line)
        {
            var p = line.Split('|');
            if (p.Length < 9) return null;
            var g = new GameProfile();
            g.Name = p[0]; g.Exe = p[1]; g.Enabled = p[2] == "1";
            int.TryParse(p[3], out g.Power); int.TryParse(p[4], out g.Priority);
            g.Overlay = p[5] == "1"; g.Record = p[6] == "1"; g.Gpu = p[7] == "1"; g.CloseApps = p[8];
            if (p.Length >= 11) { g.PersistPriority = p[9] == "1"; g.PauseUpdates = p[10] == "1"; }
            return g;
        }

        public string Summary()
        {
            var parts = new List<string>();
            if (Power == 2) parts.Add("Nihai Performans");
            else if (Power == 1) parts.Add("Yüksek Performans");
            if (Priority == 2) parts.Add("Yüksek öncelik");
            else if (Priority == 1) parts.Add("Normalin üstü öncelik");
            if (Overlay) parts.Add("FPS göstergesi");
            if (Record) parts.Add("Oturum kaydı");
            if (Gpu) parts.Add("Güçlü GPU");
            if (PersistPriority) parts.Add("Kalıcı öncelik");
            if (PauseUpdates) parts.Add("Oyunda güncelleme durur");
            if (!string.IsNullOrWhiteSpace(CloseApps)) parts.Add("Kapat: " + CloseApps);
            return parts.Count == 0 ? "Sadece izleme" : string.Join("  •  ", parts.ToArray());
        }
    }

    public class GameSession
    {
        public DateTime Start;
        public string Game = "";
        public double Seconds, Avg, Low1, Low01;

        public string Serialize()
        {
            var c = CultureInfo.InvariantCulture;
            return Start.ToString("o") + "|" + Game.Replace("|", "/") + "|" + Seconds.ToString("0", c) + "|" + Avg.ToString("0.0", c) + "|" + Low1.ToString("0.0", c) + "|" + Low01.ToString("0.0", c);
        }

        public static GameSession Parse(string l)
        {
            var p = l.Split('|');
            if (p.Length < 6) return null;
            var c = CultureInfo.InvariantCulture;
            var s = new GameSession();
            try
            {
                s.Start = DateTime.Parse(p[0], c, DateTimeStyles.RoundtripKind);
                s.Game = p[1];
                s.Seconds = double.Parse(p[2], c); s.Avg = double.Parse(p[3], c);
                s.Low1 = double.Parse(p[4], c); s.Low01 = double.Parse(p[5], c);
                return s;
            }
            catch { return null; }
        }

        public string Duration
        {
            get
            {
                var t = TimeSpan.FromSeconds(Seconds);
                return t.TotalHours >= 1 ? (int)t.TotalHours + "sa " + t.Minutes + "dk" : t.Minutes + "dk " + t.Seconds + "sn";
            }
        }
    }

    public static class Games
    {
        static string ProfilesFile { get { return Path.Combine(TweakEngine.DataDir, "profiles.txt"); } }
        static string SessionsFile { get { return Path.Combine(TweakEngine.DataDir, "sessions.txt"); } }
        static List<GameProfile> profiles;
        const string GpuPrefKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

        public static List<GameProfile> Profiles
        {
            get
            {
                if (profiles == null)
                {
                    profiles = new List<GameProfile>();
                    try
                    {
                        if (File.Exists(ProfilesFile))
                            foreach (var l in File.ReadAllLines(ProfilesFile, Encoding.UTF8))
                            {
                                var g = GameProfile.Parse(l);
                                if (g != null) profiles.Add(g);
                            }
                    }
                    catch { }
                }
                return profiles;
            }
        }

        public static void Save()
        {
            Directory.CreateDirectory(TweakEngine.DataDir);
            File.WriteAllLines(ProfilesFile, Profiles.Select(p => p.Serialize()).ToArray(), Encoding.UTF8);
            foreach (var p in Profiles) { ApplyGpuPref(p); try { PersistentPriority.Set(p.Exe, p.PersistPriority && p.Enabled ? Math.Max(1, p.Priority) : 0); } catch { } }
        }

        public static bool Has(string exe)
        {
            return Profiles.Any(p => string.Equals(p.Exe, exe, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Windows grafik ayarı: bu oyun için yüksek performanslı GPU (dizüstü / çift GPU).</summary>
        public static void ApplyGpuPref(GameProfile p)
        {
            try
            {
                if (p.Gpu) TweakEngine.Write(RegistryHive.CurrentUser, GpuPrefKey, p.Exe, "GpuPreference=2;", RegistryValueKind.String);
                else if (TweakEngine.Read(RegistryHive.CurrentUser, GpuPrefKey, p.Exe) as string == "GpuPreference=2;")
                    TweakEngine.Delete(RegistryHive.CurrentUser, GpuPrefKey, p.Exe);
            }
            catch { }
        }

        public static void RemoveGpuPrefs()
        {
            foreach (var p in Profiles)
            {
                if (p.Gpu) { p.Gpu = false; ApplyGpuPref(p); }
                try { PersistentPriority.Set(p.Exe, 0); } catch { }
            }
        }

        public static List<GameSession> Sessions()
        {
            var list = new List<GameSession>();
            try
            {
                if (File.Exists(SessionsFile))
                    foreach (var l in File.ReadAllLines(SessionsFile, Encoding.UTF8))
                    {
                        var s = GameSession.Parse(l);
                        if (s != null) list.Add(s);
                    }
            }
            catch { }
            list.Reverse();
            return list;
        }

        public static void AddSession(GameSession s)
        {
            try
            {
                Directory.CreateDirectory(TweakEngine.DataDir);
                File.AppendAllText(SessionsFile, s.Serialize() + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        // ---------------- Oyun tarama ----------------
        public class Found { public string Name, Exe, Source, InstallDir; }

        static readonly string[] BadExe = { "unins", "crash", "setup", "redist", "vcredist", "dxsetup", "dotnet", "launcher", "helper", "report", "updater", "install", "benchmark", "easyanticheat", "be_service", "battleye", "cefprocess", "ue4prereq", "uninstall", "config", "editor", "server", "trial" };

        static string GuessExe(string dir, string name)
        {
            try
            {
                if (!Directory.Exists(dir)) return null;
                var exes = new List<FileInfo>();
                foreach (var f in Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)) exes.Add(new FileInfo(f));
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    try
                    {
                        foreach (var f in Directory.GetFiles(sub, "*.exe", SearchOption.TopDirectoryOnly)) exes.Add(new FileInfo(f));
                        foreach (var sub2 in Directory.GetDirectories(sub))
                            try { foreach (var f in Directory.GetFiles(sub2, "*.exe", SearchOption.TopDirectoryOnly)) exes.Add(new FileInfo(f)); } catch { }
                    }
                    catch { }
                }
                var good = exes.Where(e => !BadExe.Any(b => e.Name.ToLowerInvariant().Contains(b))).ToList();
                if (good.Count == 0) return null;
                string key = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]", "");
                var byName = good.FirstOrDefault(e => key.Length > 2 && Regex.Replace(Path.GetFileNameWithoutExtension(e.Name).ToLowerInvariant(), "[^a-z0-9]", "").Contains(key.Substring(0, Math.Min(5, key.Length))));
                // Unreal Engine: Binaries\Win64\*-Win64-Shipping.exe gerçek oyundur
                var shipping = good.FirstOrDefault(e => e.Name.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase));
                return (shipping ?? byName ?? good.OrderByDescending(e => e.Length).First()).FullName;
            }
            catch { return null; }
        }

        static string VdfValue(string text, string key)
        {
            var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null;
        }

        public static List<Found> Scan()
        {
            var list = new List<Found>();
            // Steam
            try
            {
                string steam = TweakEngine.Read(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath") as string;
                if (!string.IsNullOrEmpty(steam))
                {
                    steam = steam.Replace('/', '\\');
                    var libs = new List<string> { steam };
                    string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
                    if (File.Exists(vdf))
                        foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                            libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                    foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        string apps = Path.Combine(lib, "steamapps");
                        if (!Directory.Exists(apps)) continue;
                        foreach (var acf in Directory.GetFiles(apps, "appmanifest_*.acf"))
                        {
                            try
                            {
                                string t = File.ReadAllText(acf);
                                string name = VdfValue(t, "name"), dir = VdfValue(t, "installdir");
                                if (name == null || dir == null) continue;
                                if (Regex.IsMatch(name, "Steamworks|Redistributable|Proton|Steam Linux|SteamVR", RegexOptions.IgnoreCase)) continue;
                                string root = Path.Combine(apps, "common", dir);
                                string exe = GuessExe(root, name);
                                if (exe != null) list.Add(new Found { Name = name, Exe = exe, Source = "Steam", InstallDir = root });
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            // Epic Games
            try
            {
                string man = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(man))
                    foreach (var item in Directory.GetFiles(man, "*.item"))
                    {
                        try
                        {
                            string t = File.ReadAllText(item);
                            Func<string, string> J = k => { var m = Regex.Match(t, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("/", "\\") : null; };
                            string name = J("DisplayName"), loc = J("InstallLocation"), exe = J("LaunchExecutable");
                            if (name == null || loc == null || string.IsNullOrEmpty(exe)) continue;
                            string full = Path.Combine(loc, exe);
                            if (File.Exists(full)) list.Add(new Found { Name = name, Exe = full, Source = "Epic", InstallDir = loc });
                        }
                        catch { }
                    }
            }
            catch { }
            // Epic (yedek yol): Manifests klasörü yoksa / eksikse (başlatıcı sıfırlandığında silinebiliyor) oyunlar
            // kütüphane klasörlerindeki ".egstore" işaretinden bulunur.
            try
            {
                var known = new HashSet<string>(list.Where(f => f.InstallDir != null).Select(f => f.InstallDir.TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
                foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                    foreach (var rel in new[] { @"Program Files\Epic Games", @"Epic Games", @"Games\Epic Games", @"Program Files (x86)\Epic Games" })
                    {
                        string lib = Path.Combine(drive.RootDirectory.FullName, rel);
                        if (!Directory.Exists(lib)) continue;
                        foreach (var dir in Directory.GetDirectories(lib))
                        {
                            try
                            {
                                if (known.Contains(dir.TrimEnd('\\')) || !Directory.Exists(Path.Combine(dir, ".egstore"))) continue;
                                string folder = Path.GetFileName(dir);
                                if (Regex.IsMatch(folder, "^(Launcher|DirectXRedist|UE_\\d|Epic Online Services)", RegexOptions.IgnoreCase)) continue;
                                string exe = GuessExe(dir, folder);
                                if (exe == null) continue;
                                list.Add(new Found { Name = DisplayName(exe, folder), Exe = exe, Source = "Epic", InstallDir = dir });
                            }
                            catch { }
                        }
                    }
            }
            catch { }
            return list.GroupBy(f => f.Exe.ToLowerInvariant()).Select(g => g.First()).OrderBy(f => f.Name).ToList();
        }

        /// <summary>Exe'nin sürüm bilgisindeki açıklama ("God of War"); yoksa klasör adı ("GodofWar" → "God of War").</summary>
        static string DisplayName(string exe, string folder)
        {
            try
            {
                var vi = FileVersionInfo.GetVersionInfo(exe);
                foreach (var s in new[] { vi.FileDescription, vi.ProductName })
                    if (!string.IsNullOrWhiteSpace(s) && s.Trim().Length > 3 && !Regex.IsMatch(s, "shipping|launcher|bootstrap|\\.exe$", RegexOptions.IgnoreCase)) return s.Trim();
            }
            catch { }
            return Regex.Replace(folder, "(?<=[a-z])(?=[A-Z])", " ").Replace("_", " ");
        }
    }

    /// <summary>
    /// Oyun sırasında yapılan geçici değişiklikler (önceki güç planı, durdurulan Windows Update hizmetleri,
    /// askıya alınan CPU modu) settings.txt'ye yazılır. CoreTune oyun sırasında çöker / kapatılırsa
    /// (ör. güncelleme sırasında) bir sonraki açılışta veya kaldırırken bunlar geri yüklenir.
    /// </summary>
    public static class SessionState
    {
        const string KPlan = "gsPrevPlan", KSvc = "gsStoppedSvc", KCpu = "gsCpuMode";

        public static void SavePlan(string guid) { Settings.Set(KPlan, guid ?? ""); }
        public static void SaveServices(IEnumerable<string> names) { Settings.Set(KSvc, string.Join(",", names)); }
        public static void SaveCpuMode(int mode) { Settings.Set(KCpu, mode); }

        /// <summary>Kalan bir şey varsa geri yükler; geri yüklenecek bir şey varsa true döner.</summary>
        public static bool Recover()
        {
            string plan = Settings.Get(KPlan, "");
            var svc = Settings.Get(KSvc, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            int cpu = Settings.Int(KCpu, 0);
            if (plan == "" && svc.Length == 0 && cpu == 0) return false;

            if (plan != "")
            {
                Guid g;
                if (Guid.TryParse(plan, out g)) { try { PowerPlans.SetActive(g.ToString()); } catch { } }
                SavePlan(null);
            }
            if (svc.Length > 0) { try { UpdatePause.StartServices(svc); } catch { } SaveServices(new string[0]); }
            if (cpu != 0)
            {
                // Plan geri alındıktan sonra: askıdaki Serin / Sessiz mod yeniden uygulanır (Apply kaydı da temizler).
                try
                {
                    var m = (CpuPower.Mode)cpu;
                    if (m == CpuPower.Mode.Cool || m == CpuPower.Mode.Silent) CpuPower.Apply(m);
                }
                catch { }
                SaveCpuMode(0);
            }
            return true;
        }
    }

    /// <summary>Windows açılışında (yönetici yetkisiyle, UAC sormadan) tepside başlatma — Görev Zamanlayıcı ile.</summary>
    public static class Autostart
    {
        const string Task = "CoreTune";

        /// <summary>Görevin çalıştırdığı exe yolu (görev yoksa null).</summary>
        public static string TaskExe()
        {
            string xml = Shell.Run("schtasks", "/query /tn " + Task + " /xml", 10000);
            int a = xml.IndexOf("<Command>", StringComparison.OrdinalIgnoreCase);
            int b = a < 0 ? -1 : xml.IndexOf("</Command>", a, StringComparison.OrdinalIgnoreCase);
            if (b < 0) return null;
            return System.Net.WebUtility.HtmlDecode(xml.Substring(a + 9, b - a - 9)).Trim().Trim('"');
        }

        /// <summary>
        /// Daha önce güvensiz bir konumdaki exe için oluşturulmuş görevi siler (eski sürümler buna izin veriyordu).
        /// Silindiyse exe yolunu döndürür.
        /// </summary>
        public static string RemoveIfUnsafe()
        {
            try
            {
                string exe = TaskExe();
                if (string.IsNullOrEmpty(exe) || SecureFs.IsSafeToRunElevated(exe)) return null;
                Set(false);
                return exe;
            }
            catch { return null; }
        }

        public static bool IsEnabled()
        {
            string o = Shell.Run("schtasks", "/query /tn " + Task, 10000);
            return o.Contains(Task) && !o.StartsWith("HATA") && !o.ToUpperInvariant().Contains("ERROR");
        }

        public static string Set(bool on)
        {
            if (!on) return Shell.Run("schtasks", "/delete /tn " + Task + " /f", 10000);
            string exe = System.Windows.Forms.Application.ExecutablePath;
            if (!SecureFs.IsSafeToRunElevated(exe))
                throw new InvalidOperationException(
                    "CoreTune şu an standart kullanıcıların değiştirebileceği bir klasörden çalışıyor:\n" + exe + "\n\n" +
                    "Windows ile başlatma, programı her oturum açılışında UAC sormadan yönetici olarak çalıştırır; " +
                    "bu klasördeki exe başka bir programla değiştirilirse o program da yönetici yetkisi kazanır.\n\n" +
                    "Bu seçeneği kullanmak için CoreTune'u kurulum dosyasıyla (Program Files) kurun.");
            return Shell.Run("schtasks", "/create /tn " + Task + " /tr \"\\\"" + exe + "\\\" --tray\" /sc onlogon /rl highest /f", 10000);
        }
    }

    /// <summary>Profili olan bir oyun başladığında ayarları uygular, kapanınca geri alır ve FPS oturumunu kaydeder.</summary>
    public static class GameWatcher
    {
        public static volatile GameProfile Active;
        public static volatile int ActivePid;
        public static event Action<GameProfile> Started;
        public static event Action<GameProfile, GameSession> Ended;

        static System.Threading.Timer timer;
        static string prevPlan;
        static DateTime start;
        static long since;
        static readonly List<float> deltas = new List<float>();
        static int busy;

        public static void Start()
        {
            if (timer == null) timer = new System.Threading.Timer(_ => Tick(), null, 3000, 2000);
        }

        static void Tick()
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try
            {
                var act = Active;
                if (!Settings.Watcher || act != null && !act.Enabled) { if (act != null) End(); return; }
                if (act != null)
                {
                    bool alive = false;
                    try { var p = Process.GetProcessById(ActivePid); alive = !p.HasExited; } catch { }
                    if (!alive)
                    {
                        var other = Process.GetProcessesByName(act.ExeName).FirstOrDefault();
                        if (other != null) { ActivePid = other.Id; alive = true; }
                    }
                    if (!alive) { End(); return; }
                    if (act.Record && FpsTracker.Running)
                    {
                        int pid = FpsTracker.PickTarget(ActivePid);
                        if (deltas.Count < 2000000) FpsTracker.CopyDeltas(pid, ref since, deltas);
                    }
                    return;
                }
                var enabled = Games.Profiles.Where(p => p.Enabled && p.Exe != "").ToList();
                if (enabled.Count == 0) return;
                var running = new Dictionary<string, Process>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Process.GetProcesses()) { if (!running.ContainsKey(p.ProcessName)) running[p.ProcessName] = p; }
                foreach (var prof in enabled)
                {
                    Process proc;
                    if (running.TryGetValue(prof.ExeName, out proc)) { Begin(prof, proc); break; }
                }
            }
            catch { }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        static void Begin(GameProfile p, Process proc)
        {
            Active = p;
            ActivePid = proc.Id;
            start = DateTime.Now;
            since = 0;
            deltas.Clear();
            prevPlan = null;
            try { CpuPower.OnGameStart(); } catch { } // plan değişmeden önce: Serin/Sessiz mod askıya alınır
            try
            {
                if (p.Power > 0)
                {
                    var cur = PowerPlans.List().FirstOrDefault(x => x.Active);
                    if (cur != null) { prevPlan = cur.Guid; SessionState.SavePlan(prevPlan); }
                    if (p.Power == 2) { if (PowerPlans.EnableUltimate() == null) PowerPlans.SetActive(PowerPlans.High); }
                    else PowerPlans.SetActive(PowerPlans.High);
                }
            }
            catch { }
            if (p.Priority > 0)
            {
                var pc = p.Priority == 2 ? ProcessPriorityClass.High : ProcessPriorityClass.AboveNormal;
                foreach (var x in Process.GetProcessesByName(p.ExeName)) { try { x.PriorityClass = pc; } catch { } }
            }
            foreach (var name in (p.CloseApps ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string n = Path.GetFileNameWithoutExtension(name.Trim());
                foreach (var x in Process.GetProcessesByName(n)) { try { x.CloseMainWindow(); } catch { } }
            }
            if (p.Record || p.Overlay) FpsTracker.Start();
            if (p.PauseUpdates) { try { UpdatePause.StopForGame(); } catch { } }
            MainForm.Status("Oyun algılandı: " + p.Name + " — profil uygulandı.");
            var h = Started; if (h != null) h(p);
        }

        public static void End()
        {
            var p = Active;
            if (p == null) return;
            Active = null;
            GameSession session = null;
            try
            {
                double secs = (DateTime.Now - start).TotalSeconds;
                if (p.Record && deltas.Count > 200 && secs > 30)
                {
                    var arr = deltas.Where(d => d > 0 && d < 1000).ToArray();
                    double total = arr.Sum(x => (double)x);
                    Array.Sort(arr);
                    session = new GameSession
                    {
                        Start = start,
                        Game = p.Name,
                        Seconds = secs,
                        Avg = arr.Length * 1000.0 / Math.Max(1, total),
                        Low1 = 1000.0 / arr[Math.Min(arr.Length - 1, (int)(arr.Length * 0.99))],
                        Low01 = 1000.0 / arr[Math.Min(arr.Length - 1, (int)(arr.Length * 0.999))],
                    };
                    Games.AddSession(session);
                }
            }
            catch { }
            deltas.Clear();
            if (prevPlan != null) { try { PowerPlans.SetActive(prevPlan); } catch { } prevPlan = null; }
            SessionState.SavePlan(null);
            try { CpuPower.OnGameEnd(); } catch { } // plan geri alındıktan sonra: askıdaki mod geri gelir
            try { UpdatePause.RestoreAfterGame(); } catch { }
            MainForm.Status("Oyun kapandı: " + p.Name + (session != null ? " — ort. " + session.Avg.ToString("0") + " FPS, %1 low " + session.Low1.ToString("0") : ""));
            var h = Ended; if (h != null) h(p, session);
        }
    }
}
