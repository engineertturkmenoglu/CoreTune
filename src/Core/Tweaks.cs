using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace CoreTune
{
    public class RegVal
    {
        public RegistryHive Hive;
        public string Path, Name;
        public object Value;
        public RegistryValueKind Kind;
        public object Default; // null => değeri sil

        public string Key { get { return (Hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM") + "|" + Path + "|" + Name; } }
    }

    public class Tweak
    {
        public string Id, Title, Desc, Group;
        public bool Restart, Recommended, Caution;
        /// <summary>Kullanıcıya gösterilen ayrıntılar: neden, kazanç, olası yan etki, görüntü kalitesine etkisi.</summary>
        public string Why = "", Gain = "", Risk = "", Quality = "Etkilemez — oyun grafik ayarlarına dokunulmaz.";
        public bool AffectsWindowsLook;
        public List<RegVal> Values = new List<RegVal>();
        public Action AfterApply, AfterRevert;

        public bool Available { get { return Values.Count > 0; } }

        public bool IsApplied()
        {
            if (Values.Count == 0) return false;
            foreach (var v in Values) if (!TweakEngine.Matches(v)) return false;
            return true;
        }

        Tweak Add(RegistryHive h, string path, string name, object val, RegistryValueKind kind, object def)
        {
            var r = new RegVal();
            r.Hive = h; r.Path = path; r.Name = name; r.Value = val; r.Kind = kind; r.Default = def;
            Values.Add(r);
            return this;
        }

        public Tweak Dw(RegistryHive h, string path, string name, int val, object def) { return Add(h, path, name, val, RegistryValueKind.DWord, def); }
        public Tweak Sz(RegistryHive h, string path, string name, string val, object def) { return Add(h, path, name, val, RegistryValueKind.String, def); }
    }

    /// <summary>Kayıt defteri ayarlarını uygular, orijinal değerleri yedekler ve geri alır.</summary>
    public static class TweakEngine
    {
        public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CoreTune");
        static string BackupFile { get { return Path.Combine(DataDir, "backup.txt"); } }
        static readonly object sync = new object();

        static RegistryKey Base(RegistryHive h) { return RegistryKey.OpenBaseKey(h, RegistryView.Registry64); }

        public static object Read(RegistryHive h, string path, string name)
        {
            try
            {
                using (var b = Base(h))
                using (var k = b.OpenSubKey(path))
                {
                    if (k == null) return null;
                    return k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                }
            }
            catch { return null; }
        }

        static RegistryValueKind KindOf(RegistryHive h, string path, string name)
        {
            try
            {
                using (var b = Base(h))
                using (var k = b.OpenSubKey(path))
                    return k == null ? RegistryValueKind.Unknown : k.GetValueKind(name);
            }
            catch { return RegistryValueKind.Unknown; }
        }

        public static bool Matches(RegVal v)
        {
            object cur = Read(v.Hive, v.Path, v.Name);
            if (cur == null) return false;
            if (v.Kind == RegistryValueKind.DWord)
            {
                if (cur is int) return (int)cur == (int)v.Value;
                return false;
            }
            return string.Equals(cur.ToString(), v.Value.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        public static void Write(RegistryHive h, string path, string name, object val, RegistryValueKind kind)
        {
            using (var b = Base(h))
            using (var k = b.CreateSubKey(path))
                k.SetValue(name, val, kind);
        }

        public static void Delete(RegistryHive h, string path, string name)
        {
            using (var b = Base(h))
            using (var k = b.OpenSubKey(path, true))
                if (k != null) k.DeleteValue(name, false);
        }

        // ---- yedek dosyası ----
        static Dictionary<string, string> LoadBackup()
        {
            var d = new Dictionary<string, string>();
            try
            {
                if (File.Exists(BackupFile))
                    foreach (var line in File.ReadAllLines(BackupFile, Encoding.UTF8))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
                    }
            }
            catch { }
            return d;
        }

        static void SaveBackup(Dictionary<string, string> d)
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllLines(BackupFile, d.Select(kv => kv.Key + "=" + kv.Value).ToArray(), Encoding.UTF8);
        }

        static string Serialize(object val, RegistryValueKind kind)
        {
            if (val == null) return "NONE";
            string data;
            if (kind == RegistryValueKind.DWord) data = ((int)val).ToString();
            else if (kind == RegistryValueKind.QWord) data = ((long)val).ToString();
            else if (kind == RegistryValueKind.Binary) data = Convert.ToBase64String((byte[])val);
            else if (kind == RegistryValueKind.MultiString) data = Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join("\n", (string[])val)));
            else data = Convert.ToBase64String(Encoding.UTF8.GetBytes(val.ToString()));
            return kind.ToString() + "|" + data;
        }

        static void Restore(string key, string ser)
        {
            var parts = key.Split('|');
            if (parts.Length < 3) return;
            var hive = parts[0] == "HKCU" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            string path = parts[1], name = parts[2];
            if (ser == "NONE") { Delete(hive, path, name); return; }
            int i = ser.IndexOf('|');
            var kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), ser.Substring(0, i));
            string data = ser.Substring(i + 1);
            object val;
            if (kind == RegistryValueKind.DWord) val = int.Parse(data);
            else if (kind == RegistryValueKind.QWord) val = long.Parse(data);
            else if (kind == RegistryValueKind.Binary) val = Convert.FromBase64String(data);
            else if (kind == RegistryValueKind.MultiString) val = Encoding.UTF8.GetString(Convert.FromBase64String(data)).Split('\n');
            else val = Encoding.UTF8.GetString(Convert.FromBase64String(data));
            Write(hive, path, name, val, kind);
        }

        public static void Apply(Tweak t)
        {
            lock (sync)
            {
                var bk = LoadBackup();
                foreach (var v in t.Values)
                {
                    if (!bk.ContainsKey(v.Key))
                    {
                        object cur = Read(v.Hive, v.Path, v.Name);
                        bk[v.Key] = cur == null ? "NONE" : Serialize(cur, KindOf(v.Hive, v.Path, v.Name));
                    }
                }
                SaveBackup(bk);
                foreach (var v in t.Values) Write(v.Hive, v.Path, v.Name, v.Value, v.Kind);
            }
            if (t.AfterApply != null) try { t.AfterApply(); } catch { }
        }

        public static void Revert(Tweak t)
        {
            lock (sync)
            {
                var bk = LoadBackup();
                foreach (var v in t.Values)
                {
                    string ser;
                    if (bk.TryGetValue(v.Key, out ser))
                    {
                        Restore(v.Key, ser);
                        bk.Remove(v.Key);
                    }
                    else if (v.Default == null) Delete(v.Hive, v.Path, v.Name);
                    else Write(v.Hive, v.Path, v.Name, v.Default, v.Kind);
                }
                SaveBackup(bk);
            }
            if (t.AfterRevert != null) try { t.AfterRevert(); } catch { }
        }

        /// <summary>Bu ayarın en az bir değeri CoreTune tarafından değiştirilmiş (yedeği alınmış) mı?</summary>
        public static bool HasBackup(Tweak t)
        {
            lock (sync)
            {
                var bk = LoadBackup();
                return t.Values.Any(v => bk.ContainsKey(v.Key));
            }
        }

        /// <summary>Yedekteki tüm orijinal değerleri geri yükler (kaldırıcı tarafından kullanılır).</summary>
        public static int RevertAllFromBackup()
        {
            lock (sync)
            {
                var bk = LoadBackup();
                // Yalnızca katalogdaki ayarlara ait anahtarlar geri yüklenir; yedek dosyasına başka bir
                // kayıt defteri yolu eklenmiş olsa bile (ör. IFEO "Debugger") yönetici olarak yazılmaz.
                var known = new HashSet<string>(All.SelectMany(t => t.Values).Select(v => v.Key), StringComparer.OrdinalIgnoreCase);
                int n = 0;
                foreach (var kv in bk)
                {
                    if (!known.Contains(kv.Key)) continue;
                    try { Restore(kv.Key, kv.Value); n++; } catch { }
                }
                SaveBackup(new Dictionary<string, string>());
                return n;
            }
        }

        // ---- katalog ----
        static List<Tweak> all;
        public static List<Tweak> All { get { if (all == null) all = Catalog.Build(); return all; } }
        public static IEnumerable<Tweak> Group(string g) { return All.Where(t => t.Group == g); }
    }

    public static class Catalog
    {
        const RegistryHive CU = RegistryHive.CurrentUser;
        const RegistryHive LM = RegistryHive.LocalMachine;
        const string SysProfile = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        const string GameCfg = @"System\GameConfigStore";

        static Tweak T(string group, string id, string title, string desc)
        {
            var t = new Tweak();
            t.Group = group; t.Id = id; t.Title = title; t.Desc = desc;
            return t;
        }

        public static List<Tweak> Build()
        {
            var L = new List<Tweak>();
            Tweak t;

            // ================= OYUN =================
            t = T("game", "game_mode", "Windows Oyun Modu",
                "Oyun sırasında Windows Update ve arka plan işlerini kısıtlar, CPU/GPU kaynaklarını oyuna ayırır.");
            t.Recommended = true;
            t.Dw(CU, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, null)
             .Dw(CU, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1, null);
            L.Add(t);

            t = T("game", "game_dvr", "Arka plan oyun kaydını (Game DVR) kapat",
                "Xbox Game Bar'ın sürekli arka planda video kaydı tutmasını engeller; FPS düşüşlerini ve takılmaları azaltır.");
            t.Recommended = true;
            t.Dw(CU, GameCfg, "GameDVR_Enabled", 0, 1)
             .Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, null)
             .Dw(LM, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, null);
            L.Add(t);

            t = T("game", "hags", "Donanım hızlandırmalı GPU zamanlaması (HAGS)",
                "GPU bellek yönetimini ekran kartına devreder; giriş gecikmesini azaltır, DLSS Frame Generation için gereklidir.");
            t.Recommended = true; t.Restart = true;
            t.Dw(LM, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, null);
            L.Add(t);

            t = T("game", "mmcss_games", "Oyunlara yüksek CPU / GPU önceliği",
                "Multimedya zamanlayıcısında (MMCSS) oyun görevlerine en yüksek GPU önceliğini ve 'Yüksek' zamanlama sınıfını verir.");
            t.Recommended = true;
            t.Dw(LM, SysProfile + @"\Tasks\Games", "GPU Priority", 8, 8)
             .Dw(LM, SysProfile + @"\Tasks\Games", "Priority", 6, 2)
             .Sz(LM, SysProfile + @"\Tasks\Games", "Scheduling Category", "High", "Medium")
             .Sz(LM, SysProfile + @"\Tasks\Games", "SFIO Priority", "High", "Normal");
            L.Add(t);

            t = T("game", "sys_resp", "Arka plan CPU rezervini kaldır",
                "Windows'un multimedya dışı işler için ayırdığı %20'lik CPU payını (SystemResponsiveness) sıfırlar.");
            t.Recommended = true;
            t.Dw(LM, SysProfile, "SystemResponsiveness", 0, 20);
            L.Add(t);

            t = T("game", "mouse_accel", "Fare ivmesini kapat (1:1 nişan)",
                "'İşaretçi hassasiyetini artır' seçeneğini kapatır. FPS oyunlarında kas hafızası için tutarlı nişan sağlar.");
            t.Recommended = true;
            t.Sz(CU, @"Control Panel\Mouse", "MouseSpeed", "0", "1")
             .Sz(CU, @"Control Panel\Mouse", "MouseThreshold1", "0", "6")
             .Sz(CU, @"Control Panel\Mouse", "MouseThreshold2", "0", "10");
            t.AfterApply = () => Native.SetMouse(0, 0, 0);
            t.AfterRevert = () =>
            {
                int sp = ParseInt(TweakEngine.Read(CU, @"Control Panel\Mouse", "MouseSpeed"), 1);
                int t1 = ParseInt(TweakEngine.Read(CU, @"Control Panel\Mouse", "MouseThreshold1"), 6);
                int t2 = ParseInt(TweakEngine.Read(CU, @"Control Panel\Mouse", "MouseThreshold2"), 10);
                Native.SetMouse(sp, t1, t2);
            };
            L.Add(t);

            t = T("game", "sticky_keys", "Yapışkan tuşlar uyarısını kapat",
                "Oyunda Shift'e 5 kez basınca çıkan 'Yapışkan Tuşlar' penceresini ve Filtre / İki Durumlu Tuşlar kısayollarını kapatır.");
            t.Recommended = true;
            t.Sz(CU, @"Control Panel\Accessibility\StickyKeys", "Flags", "506", "510")
             .Sz(CU, @"Control Panel\Accessibility\Keyboard Response", "Flags", "122", "126")
             .Sz(CU, @"Control Panel\Accessibility\ToggleKeys", "Flags", "58", "62");
            t.AfterApply = Native.ApplyAccessibilityFlags;
            t.AfterRevert = Native.ApplyAccessibilityFlags;
            L.Add(t);

            t = T("game", "fso", "Tam ekran optimizasyonlarını kapat",
                "Eski DirectX 9/11 oyunlarında gerçek (exclusive) tam ekranı zorlar. Modern oyunlarda gerekmez; sorun yaşarsanız deneyin.");
            t.Caution = true;
            t.Dw(CU, GameCfg, "GameDVR_FSEBehaviorMode", 2, null)
             .Dw(CU, GameCfg, "GameDVR_HonorUserFSEBehaviorMode", 1, null)
             .Dw(CU, GameCfg, "GameDVR_FSEBehavior", 2, null)
             .Dw(CU, GameCfg, "GameDVR_DXGIHonorFSEWindowsCompatible", 1, null);
            L.Add(t);

            // ================= SİSTEM =================
            t = T("system", "power_throttle", "Güç kısıtlamayı (Power Throttling) kapat",
                "Windows'un arka plandaki uygulamaların CPU hızını düşürmesini engeller. Dizüstünde pil süresini kısaltabilir.");
            t.Restart = true;
            t.Dw(LM, @"SYSTEM\CurrentControlSet\Control\Power\PowerThrottling", "PowerThrottlingOff", 1, null);
            L.Add(t);

            t = T("system", "visual_fx", "Animasyonları ve görsel efektleri azalt",
                "Pencere/görev çubuğu animasyonlarını ve menü gecikmesini kapatır; arayüz daha çevik hissedilir.");
            t.Restart = true;
            t.Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 3, null)
             .Sz(CU, @"Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", "1")
             .Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", 0, null)
             .Sz(CU, @"Control Panel\Desktop", "MenuShowDelay", "0", "400");
            L.Add(t);

            t = T("system", "transparency", "Şeffaflık efektlerini kapat",
                "Başlat menüsü ve görev çubuğundaki bulanık cam efektini kapatır; zayıf GPU'larda kaynak kazandırır.");
            t.Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, 1);
            L.Add(t);

            t = T("system", "bg_apps", "Arka plan uygulamalarını kısıtla",
                "Mağaza (UWP) uygulamalarının arka planda çalışmasını engeller; RAM ve CPU tasarrufu sağlar.");
            t.Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, null)
             .Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\Search", "BackgroundAppGlobalToggle", 0, null);
            L.Add(t);

            t = T("system", "startup_delay", "Başlangıç gecikmesini kaldır",
                "Windows açılışta başlangıç uygulamalarını birkaç saniye bekletir; bu bekleme süresini kaldırır.");
            t.Dw(CU, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", 0, null);
            L.Add(t);

            t = T("system", "telemetry", "Telemetri ve veri toplamayı azalt",
                "Bağlı Kullanıcı Deneyimi (DiagTrack) hizmetini kapatır ve tanılama verisini en aza indirir.");
            t.Restart = true;
            t.Dw(LM, @"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", 4, 2)
             .Dw(LM, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, null);
            t.AfterApply = () => Shell.Run("sc", "stop DiagTrack", 15000);
            t.AfterRevert = () => Shell.Run("sc", "start DiagTrack", 15000);
            L.Add(t);

            const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
            t = T("system", "ads", "Öneri ve reklam bildirimlerini kapat",
                "Başlat menüsü önerilerini, 'ipuçları ve püf noktaları' bildirimlerini ve sessiz uygulama yüklemelerini kapatır.");
            t.Dw(CU, Cdm, "SubscribedContent-338388Enabled", 0, null)
             .Dw(CU, Cdm, "SubscribedContent-338389Enabled", 0, null)
             .Dw(CU, Cdm, "SystemPaneSuggestionsEnabled", 0, null)
             .Dw(CU, Cdm, "SilentInstalledAppsEnabled", 0, null)
             .Dw(CU, Cdm, "SoftLandingEnabled", 0, null);
            L.Add(t);

            // ================= AĞ =================
            t = T("network", "nagle", "Nagle algoritmasını kapat",
                "TCP paketlerinin biriktirilmeden anında gönderilmesini sağlar; TCP kullanan oyunlarda (MMO, MOBA) gecikmeyi azaltabilir.");
            t.Recommended = true; t.Restart = true;
            try
            {
                const string ifRoot = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces";
                using (var b = RegistryKey.OpenBaseKey(LM, RegistryView.Registry64))
                using (var root = b.OpenSubKey(ifRoot))
                {
                    if (root != null)
                        foreach (var name in root.GetSubKeyNames())
                        {
                            using (var k = root.OpenSubKey(name))
                            {
                                if (k == null) continue;
                                string dhcp = k.GetValue("DhcpIPAddress") as string;
                                string[] ip = k.GetValue("IPAddress") as string[];
                                bool has = (!string.IsNullOrEmpty(dhcp) && dhcp != "0.0.0.0") ||
                                           (ip != null && ip.Any(x => !string.IsNullOrEmpty(x) && x != "0.0.0.0"));
                                if (!has) continue;
                                t.Dw(LM, ifRoot + "\\" + name, "TcpAckFrequency", 1, null)
                                 .Dw(LM, ifRoot + "\\" + name, "TCPNoDelay", 1, null);
                            }
                        }
                }
            }
            catch { }
            L.Add(t);

            t = T("network", "net_throttle", "Ağ kısıtlamasını kapat",
                "Multimedya oynatılırken Windows'un ağ paketlerini sınırlamasını (NetworkThrottlingIndex) kaldırır.");
            t.Recommended = true;
            t.Dw(LM, SysProfile, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), 10);
            L.Add(t);

            t = T("network", "delivery_opt", "Güncellemelerin P2P paylaşımını kapat",
                "Windows Update'in internetteki diğer bilgisayarlara yükleme yapmasını engeller; bant genişliği oyuna kalır.");
            t.Recommended = true;
            t.Dw(LM, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, null);
            L.Add(t);

            foreach (var x in L) Details(x);

            // ================= GEREKSİZ HİZMETLER =================
            // Hizmet silinmez: başlangıç türü "Devre dışı" yapılır ve durdurulur. Orijinal başlangıç türü yedeklenir,
            // anahtar kapatılınca geri yazılır ve (otomatikse) hizmet yeniden başlatılır.
            Svc(L, "svc_dmwappush", "WAP Push İleti Yönlendirme (dmwappushservice)", true, false, 3, new[] { "dmwappushservice" },
                "Telemetri verisini Microsoft'a taşıyan yardımcı hizmet.",
                "Arka planda tanılama verisi yönlendirmesi durur.", "Yok. Telefon/MDM yönetimli kurumsal cihazlarda kapatmayın.");
            Svc(L, "svc_maps", "İndirilen Haritalar Yöneticisi (MapsBroker)", true, false, 2, new[] { "MapsBroker" },
                "Windows Haritalar uygulaması için çevrimdışı harita indirir ve günceller.",
                "Arka planda harita güncelleme kontrolü durur.", "Windows Haritalar'da çevrimdışı haritalar güncellenmez.");
            Svc(L, "svc_fax", "Faks (Fax)", true, false, 3, new[] { "Fax" },
                "Faks gönderip alma hizmeti; ev bilgisayarlarında kullanılmaz.",
                "Kullanılmayan bir hizmet kapanır.", "Faks gönderip alamazsınız.");
            Svc(L, "svc_retaildemo", "Mağaza Tanıtım Modu (RetailDemo)", true, false, 3, new[] { "RetailDemo" },
                "Mağazalardaki tanıtım bilgisayarları için deneme modu.",
                "Kullanılmayan bir hizmet kapanır.", "Yok.");
            Svc(L, "svc_wer", "Windows Hata Bildirimi (WerSvc)", true, false, 3, new[] { "WerSvc" },
                "Program çöktüğünde hata raporu toplayıp Microsoft'a gönderir.",
                "Oyun / program çöktüğünde arka planda rapor toplama ve gönderme yapılmaz (çökme sonrası takılma azalır).", "Çökme raporları Microsoft'a gitmez; Olay Görüntüleyicisi kayıtları çalışmaya devam eder.");
            Svc(L, "svc_insider", "Windows Insider Hizmeti (wisvc)", true, false, 3, new[] { "wisvc" },
                "Windows Insider (önizleme) programı için.",
                "Kullanılmayan bir hizmet kapanır.", "Windows Insider programına katılamazsınız.");
            Svc(L, "svc_wmpnet", "Windows Media Player Ağ Paylaşımı (WMPNetworkSvc)", true, false, 3, new[] { "WMPNetworkSvc" },
                "Media Player kitaplığını ağdaki diğer cihazlarla paylaşır.",
                "Kullanılmayan bir hizmet kapanır.", "Media Player kitaplığı ağda paylaşılmaz.");
            Svc(L, "svc_trkwks", "Dağıtılmış Bağlantı İzleme (TrkWks)", true, false, 2, new[] { "TrkWks" },
                "Ağdaki bilgisayarlar arasında taşınan dosyaların kısayollarını izler.",
                "Arka planda küçük bir disk/ağ etkinliği durur.", "Ağ paylaşımında taşınan bir dosyanın eski kısayolu kendiliğinden düzelmez.");
            Svc(L, "svc_pca", "Program Uyumluluk Yardımcısı (PcaSvc)", false, false, 2, new[] { "PcaSvc" },
                "Eski programlarda uyumluluk sorunu algılayıp öneri gösterir.",
                "Program başlatırken yapılan uyumluluk denetimi kalkar.", "Çok eski programlar için 'uyumluluk modunda çalıştır' önerisi çıkmaz.");
            Svc(L, "svc_sysmain", "SysMain (Superfetch)", false, true, 2, new[] { "SysMain" },
                "Sık kullandığınız programları önceden RAM'e yükler.",
                "SSD'li sistemlerde arka plan disk / RAM kullanımı azalır; bazı sistemlerde oyun içi takılmalar azalır.", "HDD (mekanik disk) kullanıyorsanız programlar daha yavaş açılabilir — HDD'de kapatmayın.");
            Svc(L, "svc_search", "Windows Arama Dizinleyicisi (WSearch)", false, true, 2, new[] { "WSearch" },
                "Dosyaları arka planda tarayıp arama dizini oluşturur.",
                "Arka planda disk taraması ve CPU kullanımı durur.", "Başlat menüsünde ve Dosya Gezgini'nde dosya / e-posta araması belirgin şekilde yavaşlar.");
            Svc(L, "svc_geo", "Konum Hizmeti (lfsvc)", false, true, 3, new[] { "lfsvc" },
                "Uygulamalara bilgisayarın konumunu verir.",
                "Arka planda konum sorgulama durur.", "Hava Durumu, Haritalar ve saat dilimi otomatik konum bulamaz.");
            Svc(L, "svc_spooler", "Yazdırma Biriktiricisi (Spooler)", false, true, 2, new[] { "Spooler" },
                "Yazıcıya gönderilen işleri sıraya koyar.",
                "Yazıcınız yoksa gereksiz bir hizmet kapanır (geçmişte güvenlik açıkları da çıkmıştı).", "Yazıcı veya 'PDF olarak yazdır' KULLANILAMAZ. Yazıcınız varsa kapatmayın.");
            Svc(L, "svc_xbox", "Xbox Live hizmetleri", false, true, 3, new[] { "XblAuthManager", "XblGameSave", "XboxNetApiSvc" },
                "Xbox uygulaması, Game Pass ve Xbox Live oturum / bulut kayıtları için.",
                "Xbox uygulaması kullanmıyorsanız arka plan hizmetleri kapanır.", "Game Pass / Xbox uygulaması oyunları, bulut kayıtları ve Xbox Live oturumu ÇALIŞMAZ. Xbox kumandası etkilenmez.");
            return L;
        }

        /// <summary>Bir veya birkaç Windows hizmetini "Devre dışı" yapan ayar. Hizmet bu bilgisayarda yoksa listeye eklenmez.</summary>
        static void Svc(List<Tweak> L, string id, string title, bool recommended, bool caution, int defStart, string[] names, string why, string gain, string risk)
        {
            const string root = @"SYSTEM\CurrentControlSet\Services\";
            var present = names.Where(n => TweakEngine.Read(LM, root + n, "Start") != null).ToArray();
            if (present.Length == 0) return;
            var t = T("services", id, title, why);
            t.Recommended = recommended; t.Caution = caution;
            foreach (var n in present) t.Dw(LM, root + n, "Start", 4, defStart);
            t.Why = why + " Hizmet silinmez; yalnızca başlangıç türü 'Devre dışı' yapılır ve durdurulur.";
            t.Gain = gain;
            t.Risk = risk + " Anahtarı kapatınca hizmet eski başlangıç türüne döner.";
            t.AfterApply = () => { foreach (var n in present) Shell.Run("sc", "stop " + n, 15000); };
            t.AfterRevert = () =>
            {
                foreach (var n in present)
                {
                    var v = TweakEngine.Read(LM, root + n, "Start");
                    if (v is int && (int)v == 2) Shell.Run("sc", "start " + n, 15000);
                }
            };
            L.Add(t);
        }

        /// <summary>Her ayar için "neden / ne kazandırır / yan etki / kalite" açıklamaları.</summary>
        static void Details(Tweak t)
        {
            switch (t.Id)
            {
                case "game_mode":
                    t.Why = "Windows, oyun sırasında arka planda güncelleme kurabilir, sürücü yükleyebilir veya bildirim gösterebilir; bunlar anlık takılmalara yol açar.";
                    t.Gain = "Oyun algılandığında Windows Update yüklemeleri ve bazı arka plan işleri ertelenir, CPU iş parçacıkları önceliklendirilir. Özellikle orta/düşük seviye işlemcilerde daha istikrarlı kare süresi.";
                    t.Risk = "Yok denecek kadar az. Çok nadiren bazı eski oyunlarda kararsızlık bildirilmiştir; öyle olursa kapatın.";
                    break;
                case "game_dvr":
                    t.Why = "Xbox Game Bar'ın 'arka plan kaydı' açıkken oyunun son dakikaları sürekli videoya kaydedilir; bu GPU kodlayıcısını ve diski sürekli meşgul eder.";
                    t.Gain = "Arka planda sürekli video kaydı durur; bazı sistemlerde %2-10 FPS kazancı ve daha az takılma.";
                    t.Risk = "Win+Alt+G ile 'son 30 saniyeyi kaydet' özelliği çalışmaz. Game Bar'ın kendisi (ses, performans widget'ları) çalışmaya devam eder. NVIDIA ShadowPlay / Instant Replay etkilenmez.";
                    break;
                case "hags":
                    t.Why = "Varsayılanda GPU'nun iş sırasını Windows (CPU) yönetir. HAGS bu görevi ekran kartının kendi zamanlayıcısına devreder.";
                    t.Gain = "CPU yükü ve giriş gecikmesi biraz azalır; NVIDIA DLSS 3/4 Frame Generation ve AMD AFMF için gereklidir.";
                    t.Risk = "Eski GPU/sürücülerde bazen kararsızlık veya video oynatmada sorun yapabilir. Desteklenmeyen GPU'da Windows ayarı yok sayar. Yeniden başlatma gerekir.";
                    break;
                case "mmcss_games":
                    t.Why = "Windows'un 'Multimedya Sınıf Zamanlayıcısı' oyun görevlerine varsayılanda orta öncelik verir.";
                    t.Gain = "Oyun iş parçacıklarına daha yüksek CPU ve GPU önceliği verilir; arka planda yük varken bile oyun daha az etkilenir.";
                    t.Risk = "Çok ağır arka plan işi (ör. oyun oynarken video render) varsa o iş biraz yavaşlayabilir.";
                    break;
                case "sys_resp":
                    t.Why = "Windows, multimedya dışı arka plan işleri için CPU zamanının %20'sini ayırır (SystemResponsiveness = 20).";
                    t.Gain = "Bu rezerv sıfırlanır; oyun ve ses gibi multimedya görevleri CPU'yu daha kesintisiz kullanır.";
                    t.Risk = "Pratikte yok. Windows bazı sürümlerde değeri en az 10 olarak uygular.";
                    break;
                case "mouse_accel":
                    t.Why = "'İşaretçi hassasiyetini artır' açıkken fareyi hızlı oynattığınızda imleç daha fazla yol alır; aynı el hareketi farklı mesafe demektir.";
                    t.Gain = "Fare hareketi 1:1 olur — FPS oyunlarında nişan tutarlılığı ve kas hafızası gelişir.";
                    t.Risk = "Masaüstünde imleç ilk başta daha yavaş hissedilebilir; Windows fare hızını veya DPI'ı artırabilirsiniz. Ham giriş (raw input) kullanan oyunlarda oyun içi fark olmayabilir.";
                    break;
                case "sticky_keys":
                    t.Why = "Oyunlarda Shift tuşuna arka arkaya 5 kez basınca Windows 'Yapışkan Tuşlar' penceresini açar ve oyun masaüstüne düşer; Shift'i 8 sn basılı tutmak 'Filtre Tuşları'nı, Num Lock'u 5 sn basılı tutmak 'İki Durumlu Tuşlar'ı açar.";
                    t.Gain = "Bu kısayollar ve uyarı pencereleri bir daha çıkmaz; oyun ortasında masaüstüne atılmazsınız. Anında etkili olur.";
                    t.Risk = "Yok. Bu erişilebilirlik özelliklerine ihtiyacınız varsa Ayarlar → Erişilebilirlik → Klavye'den yine açabilirsiniz; yalnızca kısayolları kapanır.";
                    break;
                case "fso":
                    t.Why ="Windows 10/11 tam ekran oyunları aslında 'optimize edilmiş kenarlıksız' modda çalıştırır.";
                    t.Gain = "Bazı eski DirectX 9/11 oyunlarında gerçek özel tam ekran zorlanarak giriş gecikmesi azalabilir.";
                    t.Risk = "Modern oyunlarda genellikle fark yaratmaz; Alt+Tab yavaşlar, bazı oyunlarda HDR/Auto HDR çalışmayabilir. Sadece sorun yaşadığınız eski oyunlar için.";
                    break;
                case "power_throttle":
                    t.Why = "Windows, arka planda kalan programların CPU'sunu enerji tasarrufu için kısar (Power Throttling / EcoQoS).";
                    t.Gain = "Arka planda çalışan yayın (OBS), Discord, ses yazılımı gibi uygulamalar oyun sırasında yavaşlamaz.";
                    t.Risk = "Dizüstünde pil ömrü kısalır, biraz daha fazla ısı. Masaüstü PC'de sorun yok. Yeniden başlatma gerekir.";
                    break;
                case "visual_fx":
                    t.Why = "Pencere açma/kapama animasyonları, menü gecikmesi (400 ms) ve görev çubuğu animasyonları GPU/CPU'ya küçük ama sürekli yük bindirir.";
                    t.Gain = "Masaüstü ve menüler anında açılır; zayıf sistemlerde arayüz belirgin şekilde akıcılaşır. Oyun içi FPS'e etkisi çok küçüktür.";
                    t.Risk = "Windows arayüzü daha 'sade' görünür (animasyonlar yok). Oturum kapatıp açınca tam uygulanır.";
                    t.Quality = "Oyun grafiklerine dokunmaz; yalnızca Windows arayüzünün animasyonları kapanır.";
                    t.AffectsWindowsLook = true;
                    break;
                case "transparency":
                    t.Why = "Başlat menüsü, görev çubuğu ve Ayarlar'daki bulanık 'cam' (akrilik/Mica) efekti sürekli GPU ile hesaplanır.";
                    t.Gain = "Zayıf/tümleşik ekran kartlarında küçük GPU kazancı ve biraz daha az güç tüketimi.";
                    t.Risk = "Görev çubuğu ve menüler düz renk görünür.";
                    t.Quality = "Oyun grafiklerine dokunmaz; yalnızca Windows arayüzündeki saydamlık kapanır.";
                    t.AffectsWindowsLook = true;
                    break;
                case "bg_apps":
                    t.Why = "Mağaza (UWP) uygulamaları — Hava Durumu, Haberler, Fotoğraflar vb. — açık olmasalar bile arka planda çalışıp güncellenebilir.";
                    t.Gain = "Daha az RAM ve CPU kullanımı, daha az arka plan ağ trafiği.";
                    t.Risk = "Bu uygulamaların canlı kutucukları ve bildirimleri, siz açana kadar güncellenmez. Masaüstü programlar (Discord, Steam vb.) etkilenmez.";
                    break;
                case "startup_delay":
                    t.Why = "Windows, açılışta başlangıç programlarını bilerek birkaç saniye bekletir.";
                    t.Gain = "Masaüstü açıldıktan sonra başlangıç programları beklemeden yüklenir.";
                    t.Risk = "Çok sayıda başlangıç programı varsa açılıştan hemen sonraki birkaç saniye daha yoğun olabilir.";
                    break;
                case "telemetry":
                    t.Why = "'Bağlı Kullanıcı Deneyimleri ve Telemetri' (DiagTrack) hizmeti kullanım verilerini toplayıp Microsoft'a gönderir.";
                    t.Gain = "Arka planda veri toplama ve gönderme azalır; küçük CPU/disk/ağ tasarrufu ve gizlilik.";
                    t.Risk = "Windows Insider programı ve bazı uyumluluk teşhisleri düzgün çalışmayabilir. Güncellemeler normal şekilde gelmeye devam eder.";
                    break;
                case "ads":
                    t.Why = "Windows, Başlat menüsünde 'önerilen uygulamalar' gösterir, ipucu bildirimleri gönderir ve bazı uygulamaları sessizce yükleyebilir.";
                    t.Gain = "Oyun sırasında araya giren ipucu bildirimleri ve istenmeyen uygulama yüklemeleri durur.";
                    t.Risk = "Yok. Windows'un 'ipuçları' önerilerini görmezsiniz.";
                    break;
                case "nagle":
                    t.Why = "Nagle algoritması küçük TCP paketlerini biriktirip toplu gönderir; bu internet verimliliği için iyi ama gecikmeye kötüdür.";
                    t.Gain = "TCP kullanan oyunlarda (birçok MMO, MOBA, bazı battle royale'ler) komutlar biriktirilmeden anında gönderilir; birkaç ms daha düşük ve daha istikrarlı gecikme. UDP kullanan oyunlar (çoğu FPS) etkilenmez.";
                    t.Risk = "Çok yavaş bağlantılarda büyük dosya indirmeleri biraz daha az verimli olabilir. Yeniden başlatma gerekir.";
                    break;
                case "net_throttle":
                    t.Why = "Windows, müzik/video oynatılırken ağ paketlerini kısar (NetworkThrottlingIndex = 10) ki ses takılmasın — bu eski donanımlar için tasarlanmış bir önlemdir.";
                    t.Gain = "Oyun oynarken arka planda müzik/Discord açık olsa bile ağ trafiği kısılmaz; ping dalgalanması azalabilir.";
                    t.Risk = "Çok eski/zayıf sistemlerde nadiren ses takılması yapabilir.";
                    break;
                case "delivery_opt":
                    t.Why = "Windows Update, indirdiği güncellemeleri internetteki diğer bilgisayarlara da yükler (P2P paylaşım); bu yükleme bant genişliğinizi kullanır.";
                    t.Gain = "Oyun sırasında arka planda başkalarına güncelleme yüklenmez; özellikle düşük yükleme hızlı (upload) bağlantılarda ping artışı önlenir.";
                    t.Risk = "Yok. Güncellemeler doğrudan Microsoft sunucularından indirilmeye devam eder.";
                    break;
            }
        }

        // ---------------- Hazır profiller ----------------
        public class Preset
        {
            public string Id, Title, Subtitle, Summary, Glyph;
            public string[] Ids;
            public int Power; // 0 değiştirme, 1 Yüksek Performans, 2 Nihai Performans
            public System.Drawing.Color Accent;
        }

        public static List<Preset> Presets()
        {
            return new List<Preset> {
                new Preset { Id = "quality", Title = "Kaliteyi Koruyan Performans", Glyph = "", Accent = Theme.Good,
                    Subtitle = "Görüntüden ödün vermeden",
                    Summary = "Oyun önceliği, gecikme ve arka plan ayarları. Windows'un görünümüne ve oyun grafiklerine dokunmaz. Güç planı: Yüksek Performans.",
                    Ids = new[] { "game_mode", "game_dvr", "hags", "mmcss_games", "sys_resp", "mouse_accel", "sticky_keys", "bg_apps", "startup_delay", "ads", "nagle", "net_throttle", "delivery_opt" },
                    Power = 1 },
                new Preset { Id = "max", Title = "Maksimum Performans", Glyph = "", Accent = Theme.Accent2,
                    Subtitle = "Her milisaniye için",
                    Summary = "Kaliteli Performans'ın hepsi + Windows animasyonları/saydamlık kapatma, güç kısıtlamayı kaldırma, telemetri ve gereksiz hizmetler. Güç planı: Nihai Performans.",
                    Ids = new[] { "game_mode", "game_dvr", "hags", "mmcss_games", "sys_resp", "mouse_accel", "sticky_keys", "bg_apps", "startup_delay", "ads", "nagle", "net_throttle", "delivery_opt",
                                  "visual_fx", "transparency", "power_throttle", "telemetry",
                                  "svc_dmwappush", "svc_maps", "svc_fax", "svc_retaildemo", "svc_wer", "svc_insider", "svc_wmpnet", "svc_trkwks" },
                    Power = 2 },
                new Preset { Id = "laptop", Title = "Dizüstü Oyun", Glyph = "", Accent = Theme.Warn,
                    Subtitle = "Pil ve ısı dengesi",
                    Summary = "Pil ömrünü ve ısıyı artırmayan oyun ayarları. Güç planı değiştirilmez, güç kısıtlama açık kalır.",
                    Ids = new[] { "game_mode", "game_dvr", "hags", "mmcss_games", "mouse_accel", "sticky_keys", "ads", "net_throttle", "delivery_opt" },
                    Power = 0 },
            };
        }

        static int ParseInt(object o, int def)
        {
            int v;
            return o != null && int.TryParse(o.ToString(), out v) ? v : def;
        }
    }
}
