using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CoreTune
{
    // =====================================================================
    //  DLSS 5 MODU — DLSS 5'i desteklemeyen oyunlarda DLSS 5 neural rendering.
    //
    //  Kurulumu CoreTune yapmaz; DLSS5-Feeder projesinin RESMÎ kurulum betiğini
    //  (github.com/jlrouzies-fr/DLSS5-Feeder, MIT) sabit bir sürümde, SHA-256 ile
    //  doğrulayarak çalıştırır. Betik ReShade + DLSS5-Feeder + OptiScaler DLSS-NR (Feeder'ın
    //  önerdiği tüketici; ayarları OptiScaler.ini [DlssNr]) + NVIDIA NGX dosyalarını oyun klasörüne kurar.
    //
    //  CoreTune'un eklediği güvenlik:
    //   • Hile korumalı (EasyAntiCheat, BattlEye, Vanguard, VAC…) oyunlara kurulum engellenir.
    //   • Betik -NoElevate ile çalışır: sistem geneline hiçbir şey yazmaz (Vulkan katmanı,
    //     Defender istisnası yok) — değişiklikler yalnızca oyun klasöründedir.
    //   • İndirme önbelleği yalnızca yöneticilerin yazabildiği ProgramData\CoreTune'dadır.
    //   • Kurulumdan önce oyun klasörünün dosya listesi ve değişebilecek dosyaların yedeği alınır;
    //     "Kaldır" eklenen her dosyayı siler, değişeni yedekten geri yükler.
    // =====================================================================
    public static class Dlss5Mod
    {
        public const string FeederVersion = "2.0.0";
        const string ScriptUrl = "https://github.com/jlrouzies-fr/DLSS5-Feeder/releases/download/v2.0.0/Install-DLSS5Feeder.ps1";
        const string ScriptSha = "69E05C4E48ECDA67D68987BB7325C7609AC35246A58E32EE5998BF54C81B4F47";
        public const string ProjectUrl = "https://github.com/jlrouzies-fr/DLSS5-Feeder";

        /// <summary>Yalnızca tanı testleri için: veri klasörünü geçici bir yere yönlendirir.</summary>
        public static string TestRoot;
        public static string Root { get { return TestRoot ?? Path.Combine(TweakEngine.DataDir, "Dlss5"); } }
        static string ScriptPath { get { return Path.Combine(Root, "Install-DLSS5Feeder-" + FeederVersion + ".ps1"); } }
        static string CacheDir { get { return Path.Combine(Root, "cache"); } }
        static string InstallsDir { get { return Path.Combine(Root, "installs"); } }

        // ---------------- Hile koruması ----------------
        static readonly string[] AcDirs = { "EasyAntiCheat", "EasyAntiCheat_EOS", "BattlEye", "BEService", "EAAntiCheat", "PunkBuster", "pb", "XIGNCODE", "GameGuard", "nProtect", "Vanguard", "AntiCheatExpert", "ACE" };
        static readonly string[] AcFiles = { "start_protected_game.exe", "EasyAntiCheat_x64.dll", "EasyAntiCheat_EOS_Setup.exe", "EasyAntiCheat_Setup.exe", "BEClient_x64.dll", "BEService_x64.exe", "BEService.exe",
                                             "EAAntiCheat.GameServiceLauncher.exe", "EAAntiCheat.Installer.exe", "GameGuard.des", "xhunter1.sys", "mhyprot2.sys", "vgk.sys", "ACE-Base.sys" };
        /// <summary>Hile koruması klasörde görünmeyen (sunucu / Steam VAC / ayrı servis) çok oyunculu oyunlar.</summary>
        static readonly Dictionary<string, string> AcExe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "cs2", "VAC (Counter-Strike 2)" }, { "csgo", "VAC (CS:GO)" }, { "dota2", "VAC (Dota 2)" }, { "deadlock", "VAC (Deadlock)" },
            { "tf_win64", "VAC (Team Fortress 2)" }, { "hl2", "VAC" }, { "left4dead2", "VAC (Left 4 Dead 2)" },
            { "RustClient", "EasyAntiCheat (Rust)" }, { "VALORANT", "Vanguard" }, { "VALORANT-Win64-Shipping", "Vanguard" },
            { "r5apex", "EasyAntiCheat (Apex Legends)" }, { "FortniteClient-Win64-Shipping", "EasyAntiCheat / BattlEye (Fortnite)" },
            { "TslGame", "BattlEye (PUBG)" }, { "cod", "Ricochet (Call of Duty)" }, { "Overwatch", "Defense Matrix (Overwatch)" },
            { "LeagueClient", "Vanguard (LoL)" }, { "League of Legends", "Vanguard (LoL)" }, { "RainbowSix", "BattlEye (R6)" },
            { "EscapeFromTarkov", "BattlEye (Tarkov)" }, { "DayZ_x64", "BattlEye (DayZ)" }, { "arma3_x64", "BattlEye (Arma 3)" },
            { "destiny2", "BattlEye (Destiny 2)" }, { "FC26", "EA Javelin" }, { "bf6", "EA Javelin" }, { "bf2042", "EA Javelin" },
            { "KnightOnLine", "Knight Online (hile koruması)" }, { "MarvelRivals_Launcher", "NetEase ACE" }, { "Marvel-Win64-Shipping", "NetEase ACE" },
            { "RelicCardinal", "çevrimiçi dereceli oyun (Age of Empires IV)" }, { "AoE2DE_s", "çevrimiçi dereceli oyun (AoE2 DE)" },
            { "TheFinals", "EasyAntiCheat (The Finals)" }, { "Discovery", "EasyAntiCheat (The Finals)" }, { "GTA5", "BattlEye (GTA Online)" }, { "GTA5_Enhanced", "BattlEye (GTA Online)" },
        };

        /// <summary>Oyun klasöründe / adında hile koruması bulunursa adını döndürür (bulunmazsa null).</summary>
        public static string AntiCheat(string exe)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(exe);
                string ac;
                if (AcExe.TryGetValue(name, out ac)) return ac;
                foreach (var dir in RootsToCheck(exe))
                {
                    string hit = ScanAc(dir, 0);
                    if (hit != null) return hit;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Exe klasörü ve oyunun kök klasörüne kadar üst klasörler (Steam / Epic kökünü aşmadan).</summary>
        static IEnumerable<string> RootsToCheck(string exe)
        {
            var d = new DirectoryInfo(Path.GetDirectoryName(exe));
            for (int i = 0; i < 4 && d != null; i++)
            {
                if (d.Parent == null) yield break; // sürücü kökü
                string pn = d.Parent.Name.ToLowerInvariant();
                yield return d.FullName;
                // Steam: ...\steamapps\common\<Oyun>   Epic: ...\Epic Games\<Oyun>
                if (pn == "common" || pn == "epic games" || pn == "steamapps" || pn == "program files" || pn == "program files (x86)") yield break;
                d = d.Parent;
            }
        }

        static string ScanAc(string dir, int depth)
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                {
                    string fn = Path.GetFileName(f);
                    foreach (var a in AcFiles) if (fn.Equals(a, StringComparison.OrdinalIgnoreCase)) return AcName(fn);
                }
                if (depth >= 3) return null;
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    string dn = Path.GetFileName(sub);
                    foreach (var a in AcDirs) if (dn.Equals(a, StringComparison.OrdinalIgnoreCase)) return AcName(dn);
                    string r = ScanAc(sub, depth + 1);
                    if (r != null) return r;
                }
            }
            catch { }
            return null;
        }

        static string AcName(string s)
        {
            s = s.ToLowerInvariant();
            if (s.Contains("easyanticheat") || s.Contains("protected_game")) return "EasyAntiCheat";
            if (s.StartsWith("be") || s.Contains("battleye")) return "BattlEye";
            if (s.Contains("eaanticheat")) return "EA AntiCheat";
            if (s.Contains("vgk") || s.Contains("vanguard")) return "Riot Vanguard";
            if (s.Contains("xigncode") || s.Contains("xhunter")) return "XIGNCODE";
            if (s.Contains("gameguard") || s.Contains("nprotect")) return "nProtect GameGuard";
            if (s.Contains("ace")) return "Anti-Cheat Expert";
            if (s.Contains("mhyprot")) return "mhyprot";
            if (s == "pb" || s.Contains("punkbuster")) return "PunkBuster";
            return s;
        }

        // ---------------- Kurulum kaydı ----------------
        public class Record
        {
            public string Id = "", Game = "", Exe = "", Dir = "", Log = "";
            public bool Helper;   // 64-bit yardımcı işlem modu (NGX ayrı bir D3D12 işleminde çalışır)
            public DateTime Date;
            public readonly List<string> Added = new List<string>();     // eklenen dosyalar (göreli yol)
            public readonly List<string> AddedDirs = new List<string>();
            public readonly List<string> Modified = new List<string>();  // değişen (yedekten geri yüklenir)
            public readonly List<string> Removed = new List<string>();   // silinen / yeniden adlandırılan
            public readonly List<string> Before = new List<string>();    // kurulumdan önce exe klasöründeki dosya adları (üst düzey)
            public string BackupDir { get { return Path.Combine(InstallsDir, Id); } }
            public string File_ { get { return Path.Combine(InstallsDir, Id + ".txt"); } }

            public void Save()
            {
                var sb = new StringBuilder();
                sb.AppendLine("game=" + Game); sb.AppendLine("exe=" + Exe); sb.AppendLine("dir=" + Dir);
                sb.AppendLine("date=" + Date.ToString("o", CultureInfo.InvariantCulture)); sb.AppendLine("log=" + Log);
                sb.AppendLine("helper=" + (Helper ? "1" : "0"));
                foreach (var a in Added) sb.AppendLine("A|" + a);
                foreach (var a in AddedDirs) sb.AppendLine("D|" + a);
                foreach (var a in Modified) sb.AppendLine("M|" + a);
                foreach (var a in Removed) sb.AppendLine("R|" + a);
                foreach (var a in Before) sb.AppendLine("B|" + a);
                Directory.CreateDirectory(InstallsDir);
                File.WriteAllText(File_, sb.ToString(), Encoding.UTF8);
            }

            public static Record Load(string file)
            {
                try
                {
                    var r = new Record { Id = Path.GetFileNameWithoutExtension(file) };
                    foreach (var l in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        if (l.StartsWith("A|")) r.Added.Add(l.Substring(2));
                        else if (l.StartsWith("D|")) r.AddedDirs.Add(l.Substring(2));
                        else if (l.StartsWith("M|")) r.Modified.Add(l.Substring(2));
                        else if (l.StartsWith("R|")) r.Removed.Add(l.Substring(2));
                        else if (l.StartsWith("B|")) r.Before.Add(l.Substring(2));
                        else
                        {
                            int i = l.IndexOf('=');
                            if (i <= 0) continue;
                            string k = l.Substring(0, i), v = l.Substring(i + 1);
                            if (k == "game") r.Game = v; else if (k == "exe") r.Exe = v; else if (k == "dir") r.Dir = v; else if (k == "log") r.Log = v;
                            else if (k == "helper") r.Helper = v == "1";
                            else if (k == "date") DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out r.Date);
                        }
                    }
                    return r.Exe != "" && r.Dir != "" ? r : null;
                }
                catch { return null; }
            }
        }

        public static List<Record> Records()
        {
            var list = new List<Record>();
            try
            {
                if (Directory.Exists(InstallsDir))
                    foreach (var f in Directory.GetFiles(InstallsDir, "*.txt"))
                    {
                        var r = Record.Load(f);
                        if (r != null) list.Add(r);
                    }
            }
            catch { }
            return list;
        }

        public static Record Find(string exe)
        {
            return Records().Where(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.Date).FirstOrDefault();
        }

        /// <summary>CoreTune dışında (DLSS 5 Manager, elle) kurulmuş bir ReShade + DLSS 5 eklentisi var mı?</summary>
        public static string ForeignInstall(string exe)
        {
            try
            {
                string d = Path.GetDirectoryName(exe);
                bool reshade = File.Exists(Path.Combine(d, "ReShade.ini")) || File.Exists(Path.Combine(d, "ReShade.log"));
                bool addon = Directory.EnumerateFiles(d, "*.addon64").Concat(Directory.EnumerateFiles(d, "*.addon32"))
                    .Any(f => Regex.IsMatch(Path.GetFileName(f), "dlss|feed|renodx|chicken", RegexOptions.IgnoreCase));
                bool opti = File.Exists(Path.Combine(d, "OptiScaler.ini"));
                if (addon) return "ReShade + DLSS 5 eklentisi";
                if (opti) return "OptiScaler";
                if (reshade) return "ReShade";
            }
            catch { }
            return null;
        }

        // ---------------- Betik ----------------
        /// <summary>Resmî betiği indirir (yoksa) ve SHA-256'sını doğrular. Hata yoksa null.</summary>
        public static string EnsureScript(Action<string> progress)
        {
            try
            {
                SecureFs.HardenDataDir(TweakEngine.DataDir);
                Directory.CreateDirectory(Root);
                if (File.Exists(ScriptPath) && Sha(ScriptPath) == ScriptSha && SecureFs.IsAdminOnly(ScriptPath)) return null;
                progress("DLSS5-Feeder " + FeederVersion + " kurulum betiği indiriliyor…");
                string tmp = ScriptPath + ".part";
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(ScriptUrl);
                req.UserAgent = "CoreTune/" + Program.Version;
                req.Timeout = 30000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var src = resp.GetResponseStream())
                using (var dst = File.Create(tmp))
                    src.CopyTo(dst);
                string h = Sha(tmp);
                if (h != ScriptSha)
                {
                    try { File.Delete(tmp); } catch { }
                    return "İndirilen kurulum betiğinin parmak izi beklenenle uyuşmuyor; güvenlik için kurulum iptal edildi.\n\nBeklenen: " + ScriptSha + "\nİndirilen: " + h;
                }
                if (File.Exists(ScriptPath)) File.Delete(ScriptPath);
                File.Move(tmp, ScriptPath);
                return null;
            }
            catch (Exception ex) { return "Kurulum betiği indirilemedi: " + ex.Message; }
        }

        static string Sha(string path)
        {
            using (var s = File.OpenRead(path)) using (var h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
        }

        // ---------------- Klasör anlık görüntüsü ----------------
        class Snap
        {
            public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // göreli yol -> boyut|zaman
            public readonly HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        const int MaxFiles = 400000;

        static Snap TakeSnap(string root)
        {
            var s = new Snap();
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            int n = 0;
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                try
                {
                    foreach (var f in d.EnumerateFiles())
                    {
                        s.Files[Rel(root, f.FullName)] = f.Length + "|" + f.LastWriteTimeUtc.Ticks;
                        if (++n > MaxFiles) throw new InvalidOperationException("Oyun klasöründe çok fazla dosya var (" + MaxFiles + "+).");
                    }
                    foreach (var sub in d.EnumerateDirectories())
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        s.Dirs.Add(Rel(root, sub.FullName));
                        stack.Push(sub);
                    }
                }
                catch (InvalidOperationException) { throw; }
                catch { }
            }
            return s;
        }

        static string Rel(string root, string full) { return full.Substring(root.TrimEnd('\\').Length + 1); }

        /// <summary>Kurulumun değiştirebileceği dosyalar: exe klasöründeki ayar / DLL / eklenti dosyaları.</summary>
        static readonly string[] BackupExt = { ".dll", ".ini", ".conf", ".addon64", ".addon32", ".json", ".fx", ".fxh", ".cfg" };
        const long MaxBackupFile = 96L * 1024 * 1024, MaxBackupTotal = 1024L * 1024 * 1024;

        static int Backup(string root, string backupDir)
        {
            int n = 0; long total = 0;
            foreach (var f in new DirectoryInfo(root).EnumerateFiles())
            {
                if (!BackupExt.Contains(f.Extension.ToLowerInvariant()) || f.Length > MaxBackupFile) continue;
                if (total + f.Length > MaxBackupTotal) break;
                string dst = Path.Combine(backupDir, f.Name);
                Directory.CreateDirectory(backupDir);
                f.CopyTo(dst, true);
                total += f.Length; n++;
            }
            // reshade-shaders gibi önceden var olan ReShade klasörlerindeki ayarlar da
            foreach (var name in new[] { "reshade-shaders", "host64" })
            {
                string sd = Path.Combine(root, name);
                if (!Directory.Exists(sd)) continue;
                foreach (var f in new DirectoryInfo(sd).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (f.Length > MaxBackupFile || total + f.Length > MaxBackupTotal) continue;
                    string dst = Path.Combine(backupDir, Rel(root, f.FullName));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    f.CopyTo(dst, true);
                    total += f.Length; n++;
                }
            }
            return n;
        }

        static string Q(string s) { return "'" + (s ?? "").Replace("'", "''") + "'"; }

        public class Result { public Record Record; public string Error, Log = ""; public int Fails, Warns; public List<string> Problems = new List<string>(); }

        /// <summary>
        /// Kurar. Görünür bir PowerShell penceresi açılır (betik soru sorabilir, sonunda Enter bekler);
        /// pencere kapanana kadar bekler. Arka plan iş parçacığında çağrılmalıdır.
        /// </summary>
        public static Result Install(string game, string exe, Action<string> progress) { return Install(game, exe, progress, null, false); }
        public static Result Install(string game, string exe, Action<string> progress, Action<string> testRunner) { return Install(game, exe, progress, testRunner, false); }

        /// <param name="testRunner">Yalnızca tanı testi: betik yerine oyun klasörünü değiştiren sahte kurulum.</param>
        /// <param name="helper">
        /// 64-bit yardımcı işlem modu: NGX + OptiScaler DLSS-NR oyunun içinde değil, ayrı bir D3D12 işleminde (host64\) çalışır.
        /// DirectX 11 oyunlarında (ör. God of War) DLSS-NR oyunun kendi işleminde devreye girmeyebilir; bu mod onu çözer.
        /// </param>
        public static Result Install(string game, string exe, Action<string> progress, Action<string> testRunner, bool helper)
        {
            var res = new Result();
            try
            {
                string err = testRunner != null ? null : EnsureScript(progress);
                if (err != null) { res.Error = err; return res; }
                string root = Path.GetDirectoryName(exe);
                var rec = new Record
                {
                    Id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Regex.Replace(Path.GetFileNameWithoutExtension(exe), "[^A-Za-z0-9]", ""),
                    Game = game, Exe = exe, Dir = root, Date = DateTime.Now, Helper = helper,
                };
                Directory.CreateDirectory(InstallsDir);

                progress("Oyun klasörü listeleniyor (geri alma için)…");
                var before = TakeSnap(root);
                progress("Değişebilecek dosyalar yedekleniyor…");
                Backup(root, Path.Combine(rec.BackupDir, "backup"));

                rec.Log = Path.Combine(rec.BackupDir, "kurulum.log");
                string wrapper = Path.Combine(rec.BackupDir, "kur.ps1");
                Directory.CreateDirectory(CacheDir);
                // -NoElevate: sistem geneline (HKLM Vulkan katmanı, Defender istisnası) hiçbir şey yazılmaz.
                // -Downloads: önbellek yalnızca yöneticilerin yazabildiği klasörde (yönetici olarak kopyalanan DLL'ler değiştirilemesin).
                string body =
                    "$Host.UI.RawUI.WindowTitle = 'CoreTune - DLSS 5 kurulumu: ' + " + Q(game) + "\r\n" +
                    "Write-Host ''\r\n" +
                    "Write-Host '  CoreTune: DLSS5-Feeder " + FeederVersion + " resmi kurulum betigi calistiriliyor.' -ForegroundColor Cyan\r\n" +
                    "Write-Host '  Sorulari yanitlayin; bitince pencereyi Enter ile kapatin. CoreTune sonra kurulumu kaydeder.' -ForegroundColor Cyan\r\n" +
                    "Write-Host ''\r\n" +
                    "try { Start-Transcript -LiteralPath " + Q(rec.Log) + " -Force | Out-Null } catch { }\r\n" +
                    "try { & " + Q(ScriptPath) + " -GameExe " + Q(exe) + " -Consumer OptiScaler -OptiScalerFork Feeder -HelperMode " + (helper ? "Yes" : "No") + " -NoElevate -Downloads " + Q(CacheDir) + " }\r\n" +
                    "catch { Write-Host ('[FAIL] ' + $_.Exception.Message) -ForegroundColor Red; try { [void](Read-Host '  Kapatmak icin Enter') } catch { } }\r\n" +
                    "finally { try { Stop-Transcript | Out-Null } catch { } }\r\n";
                File.WriteAllText(wrapper, body, new UTF8Encoding(true));

                if (testRunner != null) testRunner(root);
                else RunScript(wrapper, root, progress);

                progress("Kurulum sonucu karşılaştırılıyor…");
                var after = TakeSnap(root);
                foreach (var kv in after.Files)
                {
                    string old;
                    if (!before.Files.TryGetValue(kv.Key, out old)) rec.Added.Add(kv.Key);
                    else if (old != kv.Value) rec.Modified.Add(kv.Key);
                }
                foreach (var k in before.Files.Keys) if (!after.Files.ContainsKey(k)) rec.Removed.Add(k);
                foreach (var d in after.Dirs) if (!before.Dirs.Contains(d)) rec.AddedDirs.Add(d);
                foreach (var k in before.Files.Keys) if (k.IndexOf('\\') < 0) rec.Before.Add(k);

                ReadLog(rec.Log, res);
                if (rec.Added.Count + rec.Modified.Count + rec.Removed.Count > 0) { rec.Save(); res.Record = rec; }
                else { try { Directory.Delete(rec.BackupDir, true); } catch { } }
            }
            catch (Exception ex) { res.Error = ex.Message; }
            return res;
        }

        static void RunScript(string wrapper, string root, Action<string> progress)
        {
            progress("Kurulum penceresi açıldı — sorulara oradan yanıt verin…");
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + wrapper + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = false,
                WorkingDirectory = root,
            };
            using (var p = Process.Start(psi)) p.WaitForExit();
        }

        static void ReadLog(string log, Result res)
        {
            try
            {
                if (!File.Exists(log)) return;
                res.Log = log;
                foreach (var l in File.ReadAllLines(log))
                {
                    string t = l.Trim();
                    if (t.StartsWith("[FAIL]")) { res.Fails++; if (res.Problems.Count < 8) res.Problems.Add(t); }
                    else if (t.StartsWith("[WARN]")) { res.Warns++; if (res.Problems.Count < 8) res.Problems.Add(t); }
                }
            }
            catch { }
        }

        /// <summary>Kurulumu geri alır. Geri alınamayan dosyaların listesini döndürür (boşsa tamamen geri alındı).</summary>
        public static List<string> Uninstall(Record r, Action<string> progress)
        {
            var left = new List<string>();
            string bak = Path.Combine(r.BackupDir, "backup");
            // Önce geri yükleme: betiğin ".disabled-by-installer" yaptığı dosyalar, eklenenler silinmeden geri adlandırılmalı.
            progress("Değişen dosyalar yedekten geri yükleniyor…");
            foreach (var rel in r.Modified.Concat(r.Removed))
            {
                string f = Path.Combine(r.Dir, rel), b = Path.Combine(bak, rel);
                try
                {
                    if (File.Exists(b)) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.Copy(b, f, true); continue; }
                    // Betik çakışan dosyaları "<ad>.disabled-by-installer" yapar: geri adlandır
                    string dis = f + ".disabled-by-installer";
                    if (!File.Exists(f) && File.Exists(dis)) { File.Move(dis, f); continue; }
                    if (r.Removed.Contains(rel) || !IsHarmless(rel)) left.Add(rel + " — yedeği yok (oyunu Steam / Epic'ten 'dosya bütünlüğünü doğrula' ile onarın)");
                }
                catch (Exception ex) { left.Add(rel + " — geri yüklenemedi: " + ex.Message); }
            }
            progress("Eklenen dosyalar siliniyor…");
            foreach (var rel in r.Added)
            {
                string f = Path.Combine(r.Dir, rel);
                try { if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } }
                catch (Exception ex) { left.Add(rel + " — silinemedi: " + ex.Message); }
            }
            // Mod oyun çalışırken de dosya yazar (günlükler, Feeder ayarı, NGX günlükleri); bunlar kurulum kaydında yoktur.
            // 1) Kurulumun oluşturduğu klasörler (host64, reshade-shaders…) önceden yoktu: içindekilerle birlikte silinir.
            foreach (var d in r.AddedDirs.Where(x => !r.AddedDirs.Any(y => y != x && x.StartsWith(y + "\\", StringComparison.OrdinalIgnoreCase))))
            {
                string full = Path.Combine(r.Dir, d);
                try { if (Directory.Exists(full)) { foreach (var f in Directory.GetFiles(full, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(full, true); } }
                catch (Exception ex) { left.Add(d + "\\ — klasör silinemedi: " + ex.Message); }
            }
            // 2) Exe klasöründe modun çalışırken yazdığı bilinen dosyalar (kurulumdan önce yoksa).
            var before = new HashSet<string>(r.Before, StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var f in Directory.GetFiles(r.Dir))
                {
                    string n = Path.GetFileName(f);
                    if (before.Contains(n) || r.Modified.Contains(n, StringComparer.OrdinalIgnoreCase) || r.Removed.Contains(n, StringComparer.OrdinalIgnoreCase)) continue;
                    if (!IsModRuntimeFile(n)) continue;
                    try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch (Exception ex) { left.Add(n + " — silinemedi: " + ex.Message); }
                }
            }
            catch { }
            if (left.Count == 0)
            {
                try { File.Delete(r.File_); } catch { }
                try { Directory.Delete(r.BackupDir, true); } catch { }
            }
            else
            {
                // Kayıt tutulur ama artık yalnızca geri alınamayanları gösterir
                try { File.Move(r.File_, r.File_ + ".kismi"); } catch { }
            }
            return left;
        }

        /// <summary>ReShade / DLSS5-Feeder / OptiScaler / NVIDIA NGX / dgVoodoo'nun oyun çalışırken oluşturduğu dosyalar.</summary>
        static bool IsModRuntimeFile(string n)
        {
            return Regex.IsMatch(n, @"^(dlss5-feed.*\.(log|cfg|txt)|ReShade.*\.(log|ini|bak.*)|ReShadePreset.*|OptiScaler.*\.(log|ini)|nvngx.*\.log|nvsdk_ngx.*\.log|dgVoodoo.*\.log|.*\.disabled-by-installer)$", RegexOptions.IgnoreCase);
        }

        /// <summary>Oyunun kendi yazdığı günlük / önbellek dosyaları (oyun kurulumdan sonra açıldıysa) geri yüklenmeye değmez.</summary>
        static bool IsHarmless(string rel)
        {
            string e = Path.GetExtension(rel).ToLowerInvariant();
            return e == ".log" || e == ".tmp" || e == ".cache" || rel.IndexOf("\\logs\\", StringComparison.OrdinalIgnoreCase) >= 0 || rel.StartsWith("logs\\", StringComparison.OrdinalIgnoreCase);
        }

        // ---------------- DLSS 5 gerçekten çalışıyor mu? ----------------
        public enum NrState { NotRun, Working, NotActive, EffectOff }

        static string PresetPath(string dir) { return Path.Combine(dir, "ReShadePreset.ini"); }

        /// <summary>ReShade'de DLSS5_Feed tekniği açık mı? (Home menüsünde işareti kaldırılırsa Feeder hiç kare göndermez.) Dosya yoksa null.</summary>
        public static bool? FeedTechniqueOn(string dir)
        {
            try
            {
                string p = PresetPath(dir);
                if (!File.Exists(p)) return null;
                var line = File.ReadAllLines(p).FirstOrDefault(l => l.StartsWith("Techniques=", StringComparison.OrdinalIgnoreCase));
                if (line == null) return false;
                return line.Substring(11).Split(',').Any(x => x.Trim().StartsWith("DLSS5_Feed@", StringComparison.OrdinalIgnoreCase));
            }
            catch { return null; }
        }

        /// <summary>ReShadePreset.ini'de DLSS5_Feed tekniğini açar / kapatır (diğer teknikler korunur).</summary>
        public static void SetFeedTechnique(string dir, bool on)
        {
            string p = PresetPath(dir);
            if (!File.Exists(p)) return;
            var bytes = File.ReadAllBytes(p);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var lines = File.ReadAllLines(p).ToList();
            int i = lines.FindIndex(l => l.StartsWith("Techniques=", StringComparison.OrdinalIgnoreCase));
            var list = i >= 0 ? lines[i].Substring(11).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToList() : new List<string>();
            list.RemoveAll(x => x.StartsWith("DLSS5_Feed@", StringComparison.OrdinalIgnoreCase));
            if (on) list.Insert(0, "DLSS5_Feed@DLSS5_Feed.fx"); // Feeder ilk sırada çalışmalı
            string nl = "Techniques=" + string.Join(",", list.ToArray());
            if (i >= 0) lines[i] = nl; else lines.Insert(0, nl);
            File.WriteAllLines(p, lines.ToArray(), new UTF8Encoding(bom));
        }
        public class NrCheck { public NrState State; public double ModelMs; public DateTime When; public string Detail = ""; }

        static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs)) return sr.ReadToEnd();
        }

        /// <summary>
        /// Oyun bir kez çalıştırıldıktan sonra günlüklere bakar: OptiScaler.log'da DLSS-NR GPU süresi varsa neural model
        /// gerçekten her karede çalışıyordur. Feeder çalışmış ama bu satır yoksa model devreye girmemiştir (yalnızca DLAA).
        /// </summary>
        public static NrCheck CheckNr(Record r)
        {
            var c = new NrCheck { State = NrState.NotRun };
            try
            {
                if (FeedTechniqueOn(r.Dir) == false)
                {
                    c.State = NrState.EffectOff;
                    c.Detail = "ReShade'de 'DLSS5_Feed' efekti kapalı (Home menüsünde işareti kaldırılmış olabilir); Feeder kare göndermez. " +
                               "Neural Rendering Ayarları'nda anahtarı açıp Kaydet'e basın ya da oyunda Home → DLSS5_Feed'i işaretleyin.";
                    return c;
                }
                var logs = new[] { Path.Combine(r.Dir, "OptiScaler.log"), Path.Combine(r.Dir, @"host64\OptiScaler.log") }
                    .Where(File.Exists).Select(p => new FileInfo(p)).Where(f => f.LastWriteTime >= r.Date).OrderByDescending(f => f.LastWriteTime).ToList();
                var feeds = new[] { Path.Combine(r.Dir, "dlss5-feed.log"), Path.Combine(r.Dir, @"host64\dlss5-feed-host.log") }
                    .Where(File.Exists).Select(p => new FileInfo(p)).Where(f => f.LastWriteTime >= r.Date).ToList();
                if (logs.Count == 0 && feeds.Count == 0) return c;
                c.When = logs.Concat(feeds).Max(f => f.LastWriteTime);
                foreach (var f in logs)
                {
                    var ms = Regex.Matches(ReadShared(f.FullName), @"DLSS-NR GPU window: \d+ samples, total mean [\d.]+ / p99 [\d.]+ ms, model mean ([\d.]+)");
                    if (ms.Count > 0)
                    {
                        c.State = NrState.Working;
                        double.TryParse(ms[ms.Count - 1].Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out c.ModelMs);
                        return c;
                    }
                }
                c.State = NrState.NotActive;
                c.Detail = "Oyun çalıştı ama OptiScaler DLSS-NR modeli hiç çalışmadı (yalnızca DLSS/DLAA). " +
                           (r.Helper ? "Yardımcı modda da devreye girmedi — oyun bu yöntemle desteklenmiyor olabilir; Kurulum Kaydı ve dlss5-feed günlüğüne bakın."
                                     : "DirectX 11 oyunlarında sık görülür: 'Yardımcı Modda Yeniden Kur' ile model ayrı bir DirectX 12 işleminde çalıştırılır.");
            }
            catch { }
            return c;
        }

        // ---------------- Neural Rendering ayarları (OptiScaler.ini → [DlssNr]) ----------------
        /// <summary>
        /// OptiScaler DLSS-NR'ın ayarları. null = "auto" (OptiScaler'ın varsayılanı). Oyun içindeki
        /// menüdeki (Alt+C / Insert) ayarların aynısı; oyun bir sonraki açılışında okur.
        /// </summary>
        public class NrSettings
        {
            public bool? Enabled, AutoMask;
            public int? Style, Passes;          // Style: 0 Standart, 1 Doğal, 2 Sinematik
            public double? Intensity, LocalStructure, LocalTone, SkinStructure;
        }

        public const string NrSection = "DlssNr";
        public static readonly string[] StyleNames = { "Standart", "Doğal (Natural)", "Sinematik" };

        /// <summary>OptiScaler.ini'yi bulur: 64-bit oyunda exe'nin yanında, 32-bit oyunda host64\ içinde.</summary>
        public static string FindOptiIni(string exe)
        {
            try
            {
                string d = Path.GetDirectoryName(exe);
                foreach (var p in new[] { Path.Combine(d, "OptiScaler.ini"), Path.Combine(d, @"host64\OptiScaler.ini") })
                    if (File.Exists(p)) return p;
            }
            catch { }
            return null;
        }

        static string IniGet(List<string> lines, string section, string key)
        {
            bool inSec = false;
            foreach (var raw in lines)
            {
                string l = raw.Trim();
                if (l.StartsWith("[")) { inSec = l.Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase); continue; }
                if (!inSec || l.StartsWith(";")) continue;
                int i = l.IndexOf('=');
                if (i > 0 && l.Substring(0, i).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return l.Substring(i + 1).Trim();
            }
            return null;
        }

        /// <summary>Yalnızca verilen bölümdeki anahtarı değiştirir (OptiScaler.ini'de birçok bölümde "Enabled" vardır); yoksa bölümün sonuna ekler.</summary>
        static void IniSet(List<string> lines, string section, string key, string value)
        {
            int secStart = -1, secEnd = lines.Count;
            for (int n = 0; n < lines.Count; n++)
            {
                string l = lines[n].Trim();
                if (!l.StartsWith("[")) continue;
                if (secStart >= 0) { secEnd = n; break; }
                if (l.Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase)) secStart = n;
            }
            if (secStart < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim() != "") lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + "=" + value);
                return;
            }
            for (int n = secStart + 1; n < secEnd; n++)
            {
                string l = lines[n].Trim();
                if (l.StartsWith(";")) continue;
                int i = l.IndexOf('=');
                if (i > 0 && l.Substring(0, i).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) { lines[n] = key + "=" + value; return; }
            }
            int at = secEnd;
            while (at > secStart + 1 && lines[at - 1].Trim() == "") at--; // bölüm sonundaki boş satırların önüne
            lines.Insert(at, key + "=" + value);
        }

        static bool? B(string v) { if (v == null) return null; v = v.ToLowerInvariant(); return v == "true" || v == "1" ? true : v == "false" || v == "0" ? (bool?)false : null; }
        static int? I(string v) { int x; return v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : (int?)null; }
        static double? D(string v) { double x; return v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? x : (double?)null; }

        public static NrSettings ReadNr(string ini)
        {
            var lines = File.ReadAllLines(ini).ToList();
            Func<string, string> g = k => IniGet(lines, NrSection, k);
            return new NrSettings
            {
                Enabled = B(g("Enabled")), AutoMask = B(g("AutoMask")),
                Style = I(g("Style")), Passes = I(g("Passes")),
                Intensity = D(g("Intensity")), LocalStructure = D(g("LocalStructure")), LocalTone = D(g("LocalTone")), SkinStructure = D(g("SkinStructure")),
            };
        }

        public static void WriteNr(string ini, NrSettings s)
        {
            var bytes = File.ReadAllBytes(ini);
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
            bool trailing = lines.Count > 0 && lines[lines.Count - 1] == "";
            if (trailing) lines.RemoveAt(lines.Count - 1);
            var c = CultureInfo.InvariantCulture;
            Func<double?, double, double, string> num = (v, lo, hi) => v.HasValue ? Math.Max(lo, Math.Min(hi, v.Value)).ToString("0.00", c) : "auto";
            IniSet(lines, NrSection, "Enabled", s.Enabled.HasValue ? (s.Enabled.Value ? "true" : "false") : "auto");
            IniSet(lines, NrSection, "Style", s.Style.HasValue ? Math.Max(0, Math.Min(2, s.Style.Value)).ToString(c) : "auto");
            IniSet(lines, NrSection, "Passes", s.Passes.HasValue ? Math.Max(1, Math.Min(3, s.Passes.Value)).ToString(c) : "auto");
            IniSet(lines, NrSection, "Intensity", num(s.Intensity, 0, 2));
            IniSet(lines, NrSection, "LocalStructure", num(s.LocalStructure, 0, 2));
            IniSet(lines, NrSection, "LocalTone", num(s.LocalTone, 0, 2));
            IniSet(lines, NrSection, "SkinStructure", num(s.SkinStructure, -1, 2));
            IniSet(lines, NrSection, "AutoMask", s.AutoMask.HasValue ? (s.AutoMask.Value ? "true" : "false") : "auto");
            string outText = string.Join(nl, lines.ToArray()) + (trailing ? nl : "");
            var enc = new UTF8Encoding(bom);
            string tmp = ini + ".coretune.tmp";
            File.WriteAllText(tmp, outText, enc);
            File.Copy(tmp, ini, true);
            File.Delete(tmp);
        }

        public static bool IsRunning(string exe)
        {
            try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length > 0; } catch { return false; }
        }
    }
}
