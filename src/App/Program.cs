using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    static class Program
    {
        public const string Version = AppInfo.Version;

        static bool Has(string[] args, string a) { return args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase)); }

        [STAThread]
        static int Main(string[] args)
        {
            // Veri klasörü (yedek, ayarlar, sensör kütüphanesi) yönetici olarak okunduğu için önce kilitlenir.
            SecureFs.HardenDataDir(TweakEngine.DataDir);

            // Kaldırıcı tarafından çağrılır: tüm ayarları orijinal değerlerine döndür.
            if (Has(args, "--revert-all"))
            {
                // Her adım bağımsız: biri hata verse de diğerleri çalışır. Çıkış kodu yalnızca ayar geri yüklemesine bağlıdır.
                int rc = 0;
                try { SessionState.Recover(); } catch { }
                try { TweakEngine.RevertAllFromBackup(); } catch { rc = 1; }
                try { Games.RemoveGpuPrefs(); } catch { }
                try { Autostart.Set(false); } catch { }
                return rc;
            }
            // Tanı: FPS ölçümünü 10 sn çalıştırıp sonucu dosyaya yazar.
            int st = Array.FindIndex(args, x => x.Equals("--fps-selftest", StringComparison.OrdinalIgnoreCase));
            if (st >= 0) return FpsSelfTest(st + 1 < args.Length ? args[st + 1] : "fps-selftest.txt");
            int ss = Array.FindIndex(args, x => x.Equals("--sensor-selftest", StringComparison.OrdinalIgnoreCase));
            if (ss >= 0) return SensorSelfTest(ss + 1 < args.Length ? args[ss + 1] : "sensor-selftest.txt");
            int tc = Array.FindIndex(args, x => x.Equals("--temp-compare", StringComparison.OrdinalIgnoreCase));
            if (tc >= 0) return SelfTests.TempCompare(tc + 1 < args.Length ? args[tc + 1] : "temp-compare");
            int fa = Array.FindIndex(args, x => x.Equals("--fps-accuracy", StringComparison.OrdinalIgnoreCase));
            if (fa >= 0) return SelfTests.FpsAccuracy(fa + 1 < args.Length ? args[fa + 1] : "fps-accuracy.txt");
            int ra = Array.FindIndex(args, x => x.Equals("--render-app", StringComparison.OrdinalIgnoreCase));
            if (ra >= 0 && ra + 1 < args.Length) return RenderApp(args[ra + 1]);
            int rp = Array.FindIndex(args, x => x.Equals("--render-page", StringComparison.OrdinalIgnoreCase));
            if (rp >= 0 && rp + 2 < args.Length) return RenderPage(args[rp + 1], args[rp + 2]);
            int pf = Array.FindIndex(args, x => x.Equals("--perf-selftest", StringComparison.OrdinalIgnoreCase));
            if (pf >= 0) return PerfSelfTest(pf + 1 < args.Length ? args[pf + 1] : "perf-selftest.txt");
            int d5 = Array.FindIndex(args, x => x.Equals("--dlss5-selftest", StringComparison.OrdinalIgnoreCase));
            if (d5 >= 0) return Dlss5SelfTest(d5 + 1 < args.Length ? args[d5 + 1] : "dlss5-selftest.txt");
            int hw = Array.FindIndex(args, x => x.Equals("--hw-selftest", StringComparison.OrdinalIgnoreCase));
            if (hw >= 0) return HwSelfTest(hw + 1 < args.Length ? args[hw + 1] : "hw-selftest.txt");
            int ds = Array.FindIndex(args, x => x.Equals("--dlss-selftest", StringComparison.OrdinalIgnoreCase));
            if (ds >= 0) return DlssSelfTest(ds + 1 < args.Length ? args[ds + 1] : "dlss-selftest.txt");
            int dt = Array.FindIndex(args, x => x.Equals("--disk-selftest", StringComparison.OrdinalIgnoreCase));
            if (dt >= 0) return DiskSelfTest(dt + 1 < args.Length ? args[dt + 1] : "disk-selftest.txt");

            bool created;
            using (var mutex = new Mutex(true, "CoreTune_SingleInstance_Mutex", out created))
            {
                if (!created)
                {
                    if (!Has(args, "--tray"))
                        MessageBox.Show("CoreTune zaten çalışıyor (sistem tepsisindeki simgeye bakın).", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) =>
                    MessageBox.Show("Beklenmeyen bir hata oluştu:\n\n" + e.Exception.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Theme.Init();
                string unsafeTask = Autostart.RemoveIfUnsafe();
                if (unsafeTask != null)
                    MessageBox.Show("\"Windows ile birlikte başlat\" kapatıldı.\n\nGörev şu exe'yi UAC sormadan yönetici olarak çalıştırıyordu:\n" + unsafeTask +
                        "\n\nBu klasörü standart kullanıcılar da değiştirebildiği için güvenli değil. Seçeneği yeniden açmak için CoreTune'u kurulum dosyasıyla (Program Files) kurun.",
                        "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                // Önceki çalışma oyun sırasında kapandıysa (çökme, görev yöneticisi, güncelleme) geçici oyun ayarlarını geri al.
                try { SessionState.Recover(); } catch { }
                if (Settings.Bool("sensorsPendingDelete", false))
                {
                    try { if (Directory.Exists(Lhm.Dir)) Directory.Delete(Lhm.Dir, true); } catch { }
                    Settings.Set("sensorsPendingDelete", false);
                }
                HwMonitor.Start();
                MainForm.StartHidden = Has(args, "--tray");
                Application.Run(new MainForm());
                FpsTracker.Stop();
                Lhm.Stop();
            }
            return 0;
        }

        static int SensorSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Once: kutuphane=" + Lhm.LibAvailable + " PawnIO=" + Lhm.PawnIOInstalled);
            string err = SensorSetup.Install(m => sb.AppendLine("  > " + m));
            sb.AppendLine("Kurulum sonucu: " + (err ?? "BASARILI"));
            sb.AppendLine("Sonra: kutuphane=" + Lhm.LibAvailable + " PawnIO=" + Lhm.PawnIOInstalled);
            bool ok = Lhm.Start(true);
            sb.AppendLine("Lhm.Start=" + ok + " hata=" + Lhm.Error);
            for (int i = 0; i < 3; i++) { Thread.Sleep(1000); Lhm.Update(); }
            sb.AppendLine("CPU sicaklik=" + Lhm.CpuTemp.ToString("0.0") + " (" + Lhm.CpuSensorName + ") paket gucu=" + Lhm.CpuPower.ToString("0.0") + " W  GPU=" + Lhm.GpuTemp.ToString("0.0") + " hotspot=" + Lhm.GpuHotspot.ToString("0.0"));
            sb.AppendLine("--- sensorler ---");
            sb.AppendLine(Lhm.Dump());
            Lhm.Stop();
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        /// <summary>
        /// Tanı: bir sekmeyi ekran dışındaki bir pencerede çizip PNG olarak kaydeder (CoreTune açıkken de çalışır;
        /// yalnızca okur — sekmenin Activated() durumu okuması dışında hiçbir şey yapılmaz).
        /// </summary>
        static int RenderPage(string name, string outFile)
        {
            Application.EnableVisualStyles();
            Theme.Init();
            PageBase page = name.Equals("performans", StringComparison.OrdinalIgnoreCase) ? (PageBase)new PerformancePage() :
                            name.Equals("dlss5", StringComparison.OrdinalIgnoreCase) ? new DlssModPage() : null;
            if (page == null) return 2;
            var f = new Form { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-4000, 0), ClientSize = new System.Drawing.Size(1100, 2600), ShowInTaskbar = false, BackColor = Theme.Bg };
            f.Controls.Add(page);
            f.Show();
            page.Activated();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 9000) { Application.DoEvents(); Thread.Sleep(30); }
            page.PerformLayout();
            Application.DoEvents();
            int h = Math.Min(2600, Math.Max(page.DisplayRectangle.Height, page.AutoScrollMinSize.Height));
            using (var bmp = new System.Drawing.Bitmap(f.ClientSize.Width, h))
            {
                page.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.ClientSize.Width, h));
                bmp.Save(outFile, System.Drawing.Imaging.ImageFormat.Png);
            }
            f.Close();
            return 0;
        }

        /// <summary>
        /// Tanı: ana pencereyi önizleme modunda (tepsi / oyun izleyici / zamanlayıcı yok) ekran dışında açar ve her sekmeyi
        /// &lt;klasör&gt;\app_NN.png olarak kaydeder. Tasarım kontrolü için; ayar değiştirmez.
        /// </summary>
        static int RenderApp(string outDir)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.Init();
            HwMonitor.Start();
            MainForm.Preview = true;
            Directory.CreateDirectory(outDir);
            var f = new MainForm { StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(-6000, 0), ShowInTaskbar = false };
            f.Size = new System.Drawing.Size(Theme.S(1320), Theme.S(860));
            f.Show();
            Action<int> pump = ms => { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(20); } };
            pump(3000);
            int n = f.PageCount;
            for (int i = 0; i < n; i++)
            {
                f.ShowPage(i);
                pump(i == 0 ? 6000 : 3500);
                using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(Path.Combine(outDir, "app_" + i.ToString("00") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            f.Close();
            return 0;
        }

        /// <summary>Tanı: performans modları ve hizmet kataloğu (yalnızca okur; hiçbir ayarı değiştirmez).</summary>
        static int PerfSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            bool ok = true;
            Action<bool, string> Check = (c, w) => { sb.AppendLine((c ? "[ OK ] " : "[FAIL] ") + w); if (!c) ok = false; };
            var all = TweakEngine.All;
            var sticky = all.FirstOrDefault(t => t.Id == "sticky_keys");
            Check(sticky != null && sticky.Values.Count == 3, "Yapiskan tuslar ayari katalogda (3 kayit degeri)");
            if (sticky != null)
                foreach (var v in sticky.Values)
                    sb.AppendLine("    " + v.Path + "\\" + v.Name + " = " + (TweakEngine.Read(v.Hive, v.Path, v.Name) ?? "(yok)") + "  (hedef " + v.Value + ", varsayilan " + v.Default + ")  uygulanmis=" + TweakEngine.Matches(v));
            try { Native.ApplyAccessibilityFlags(); Check(true, "ApplyAccessibilityFlags mevcut degerlerle calisti (degisiklik yok)"); }
            catch (Exception ex) { Check(false, "ApplyAccessibilityFlags: " + ex.Message); }
            var svc = TweakEngine.Group("services").ToList();
            Check(svc.Count >= 8, "Gereksiz hizmetler: " + svc.Count + " ayar bu bilgisayarda mevcut");
            foreach (var t in svc)
                sb.AppendLine("    " + (t.Recommended ? "[onerilen] " : t.Caution ? "[duruma gore] " : "") + t.Title + " — " +
                    string.Join(", ", t.Values.Select(v => v.Path.Substring(v.Path.LastIndexOf('\\') + 1) + " Start=" + (TweakEngine.Read(v.Hive, v.Path, v.Name) ?? "?")).ToArray()));
            foreach (var pr in Catalog.Presets())
            {
                // Bu bilgisayarda kurulu olmayan hizmetler (ör. Faks) katalogda yoktur ve uygulanırken atlanır.
                var missing = pr.Ids.Where(id => !all.Any(t => t.Id == id)).ToArray();
                var bad = missing.Where(id => !id.StartsWith("svc_")).ToArray();
                Check(bad.Length == 0, "Profil '" + pr.Id + "': " + (pr.Ids.Length - missing.Length) + " ayar" +
                    (missing.Length > 0 ? " (bu bilgisayarda olmayan hizmet atlandı: " + string.Join(", ", missing) + ")" : "") + (bad.Length > 0 ? " — BULUNAMAYAN: " + string.Join(", ", bad) : ""));
            }
            var dup = all.SelectMany(t => t.Values.Select(v => new { t.Id, v.Key })).GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Where(g => g.Select(x => x.Id).Distinct().Count() > 1).ToList();
            Check(dup.Count == 0, "Iki farkli ayar ayni kayit degerini yazmiyor" + (dup.Count > 0 ? ": " + string.Join("; ", dup.Select(g => g.Key + " (" + string.Join(",", g.Select(x => x.Id).Distinct().ToArray()) + ")").ToArray()) : ""));
            var plans = PowerPlans.List();
            sb.AppendLine("Guc planlari: " + string.Join(" | ", plans.Select(p => p.Name + (p.Active ? " *" : "")).ToArray()));
            sb.AppendLine("CPU modu: " + CpuPower.ModeName(CpuPower.Current()) + ", tam performans=" + CpuPower.FullPerformanceNow);
            sb.AppendLine(ok ? "SONUC: BASARILI" : "SONUC: HATA VAR");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return ok ? 0 : 1;
        }

        /// <summary>
        /// Tanı: DLSS 5 modu — hile koruması algılama (gerçek oyunlar), resmî betiğin indirilip doğrulanması ve
        /// geçici bir sahte oyun klasöründe kur → kaldır döngüsünün klasörü birebir eski hâline getirdiği.
        /// Gerçek oyun klasörlerine dokunmaz; veriler geçici klasöre yazılır.
        /// </summary>
        static int Dlss5SelfTest(string outFile)
        {
            var sb = new StringBuilder();
            string tmp = Path.Combine(Path.GetTempPath(), "coretune-dlss5-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Dlss5Mod.TestRoot = Path.Combine(tmp, "data");
            bool allOk = true;
            Action<bool, string> Check = (ok, what) => { sb.AppendLine((ok ? "[ OK ] " : "[FAIL] ") + what); if (!ok) allOk = false; };
            try
            {
                sb.AppendLine("--- Hile korumasi (gercek oyunlar) ---");
                foreach (var g in Dlss.ScanGames(null))
                    sb.AppendLine("  " + g.Name + " -> " + (Dlss5Mod.AntiCheat(g.Exe) ?? "yok") + "   (" + g.Exe + ")");
                Check(Dlss5Mod.AntiCheat(@"C:\x\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe") != null, "cs2.exe engelleniyor");

                sb.AppendLine("--- Kurulu oyunlarda DLSS 5 gercekten calisiyor mu? (gunluklerden) ---");
                string testRoot = Dlss5Mod.TestRoot;
                Dlss5Mod.TestRoot = null; // gerçek kurulum kayıtları (yalnızca okunur)
                var realRecs = Dlss5Mod.Records();
                Dlss5Mod.TestRoot = testRoot;
                foreach (var rec in realRecs)
                {
                    var nc = Dlss5Mod.CheckNr(rec);
                    sb.AppendLine("  " + rec.Game + " -> " + nc.State + (nc.State == Dlss5Mod.NrState.Working ? " (model " + nc.ModelMs.ToString("0.00") + " ms)" : "") + (rec.Helper ? " [yardimci mod]" : ""));
                }

                sb.AppendLine("--- Resmi betik ---");
                string err = Dlss5Mod.EnsureScript(m => sb.AppendLine("  > " + m));
                Check(err == null, "Install-DLSS5Feeder.ps1 indirildi ve SHA-256 dogrulandi" + (err != null ? ": " + err : ""));

                sb.AppendLine("--- Kur / kaldir dongusu (sahte oyun klasoru) ---");
                string game = Path.Combine(tmp, "game");
                Directory.CreateDirectory(Path.Combine(game, "data"));
                File.WriteAllText(Path.Combine(game, "Game.exe"), "exe");
                File.WriteAllText(Path.Combine(game, "ReShade.ini"), "[GENERAL]\r\norijinal=1\r\n");
                File.WriteAllBytes(Path.Combine(game, "d3dcompiler_47.dll"), new byte[] { 1, 2, 3, 4 });
                File.WriteAllText(Path.Combine(game, @"data\level.pak"), "pak");
                Func<string> Fingerprint = () => string.Join("\n", Directory.GetFileSystemEntries(game, "*", SearchOption.AllDirectories).OrderBy(x => x)
                    .Select(p => p.Substring(game.Length) + (File.Exists(p) ? "=" + Convert.ToBase64String(System.Security.Cryptography.SHA1.Create().ComputeHash(File.ReadAllBytes(p))) : "/")).ToArray());
                string before = Fingerprint();

                var res = Dlss5Mod.Install("Sahte Oyun", Path.Combine(game, "Game.exe"), m => { }, root =>
                {
                    // Betiğin yaptıklarının taklidi: yeni DLL ve klasörler, birleştirilen ini + yedeği, çakışan dosyanın devre dışı bırakılması
                    File.WriteAllText(Path.Combine(root, "dxgi.dll"), "reshade");
                    File.WriteAllText(Path.Combine(root, "renodx-dlss5.addon64"), "addon");
                    Directory.CreateDirectory(Path.Combine(root, @"reshade-shaders\Shaders"));
                    File.WriteAllText(Path.Combine(root, @"reshade-shaders\Shaders\DLSS5_Feed.fx"), "fx");
                    File.Copy(Path.Combine(root, "ReShade.ini"), Path.Combine(root, "ReShade.ini.bak-20261119"));
                    File.AppendAllText(Path.Combine(root, "ReShade.ini"), "[ADDON]\r\nyeni=1\r\n");
                    File.Move(Path.Combine(root, "d3dcompiler_47.dll"), Path.Combine(root, "d3dcompiler_47.dll.disabled-by-installer"));
                    Directory.CreateDirectory(Path.Combine(root, "host64"));
                    File.WriteAllText(Path.Combine(root, @"host64\OptiScaler.ini"), "[DlssNr]\r\nEnabled=true\r\n");
                });
                // Oyun bir kez çalışmış gibi: modun sonradan yazdığı dosyalar (kayıtta yok) + oyunun kendi yeni dosyası
                File.WriteAllText(Path.Combine(game, "dlss5-feed.log"), "log");
                File.WriteAllText(Path.Combine(game, "dlss5-feed.cfg"), "enabled=1");
                File.WriteAllText(Path.Combine(game, "ReShade.log"), "log");
                File.WriteAllText(Path.Combine(game, @"host64\OptiScaler.log"), "log");
                File.WriteAllText(Path.Combine(game, @"host64\nvngx_dlss_310_9_1.log"), "log");
                File.WriteAllText(Path.Combine(game, @"data\save1.sav"), "oyuncunun kaydi");
                Check(res.Error == null && res.Record != null, "kurulum kaydedildi" + (res.Error != null ? ": " + res.Error : ""));
                if (res.Record != null)
                {
                    var r = res.Record;
                    sb.AppendLine("  eklenen: " + string.Join(", ", r.Added.ToArray()));
                    sb.AppendLine("  degisen: " + string.Join(", ", r.Modified.ToArray()));
                    sb.AppendLine("  kaldirilan: " + string.Join(", ", r.Removed.ToArray()));
                    sb.AppendLine("  yeni klasor: " + string.Join(", ", r.AddedDirs.ToArray()));
                    Check(r.Added.Count == 6 && r.Modified.Count == 1 && r.Removed.Count == 1 && r.AddedDirs.Count == 3, "fark dogru (6 eklenen, 1 degisen, 1 kaldirilan, 3 klasor)");
                    Check(Dlss5Mod.Find(Path.Combine(game, "Game.exe")) != null, "kayit bulunuyor (Kurulu durumu)");
                    var left = Dlss5Mod.Uninstall(Dlss5Mod.Find(Path.Combine(game, "Game.exe")), m => { });
                    foreach (var l in left) sb.AppendLine("  geri alinamadi: " + l);
                    Check(File.Exists(Path.Combine(game, @"data\save1.sav")), "oyunun kendi yeni dosyasina (kayit) dokunulmadi");
                    File.Delete(Path.Combine(game, @"data\save1.sav"));
                    string after = Fingerprint();
                    Check(left.Count == 0, "kaldirma eksiksiz (sonradan yazilan gunlukler / cfg / host64 dahil)");
                    Check(after == before, "klasor birebir eski haline dondu");
                    if (after != before) sb.AppendLine("  ONCE:\n" + before + "\n  SONRA:\n" + after);
                    Check(Dlss5Mod.Find(Path.Combine(game, "Game.exe")) == null, "kayit silindi (Kurulu degil)");
                }
            }
            catch (Exception ex) { Check(false, "istisna: " + ex); }

            try
            {
                sb.AppendLine("--- Neural Rendering ayarlari (gercek OptiScaler.ini, DLSS-NR fork) ---");
                Directory.CreateDirectory(tmp);
                string ini = Path.Combine(tmp, "OptiScaler.ini");
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                using (var wc = new System.Net.WebClient())
                    wc.DownloadFile("https://raw.githubusercontent.com/jlrouzies-fr/OptiScaler-DLSSNR-PreSR-Multipass/main/OptiScaler.ini", ini);
                var orig = File.ReadAllLines(ini);
                var s0 = Dlss5Mod.ReadNr(ini);
                Check(s0.Enabled == null && s0.Style == null && s0.Intensity == null, "varsayilanlar 'auto' okunuyor");
                Dlss5Mod.WriteNr(ini, new Dlss5Mod.NrSettings { Enabled = true, Style = 1, Intensity = 0.75, LocalStructure = 1.2, LocalTone = 0.5, SkinStructure = -1, AutoMask = false, Passes = 2 });
                var s1 = Dlss5Mod.ReadNr(ini);
                Check(s1.Enabled == true && s1.Style == 1 && s1.Intensity == 0.75 && s1.LocalStructure == 1.2 && s1.LocalTone == 0.5 && s1.SkinStructure == -1 && s1.AutoMask == false && s1.Passes == 2,
                    "yazilan degerler geri okunuyor (Dogal, yogunluk 0.75…)");
                var now = File.ReadAllLines(ini);
                int diff = 0; for (int i = 0; i < Math.Min(orig.Length, now.Length); i++) if (orig[i] != now[i]) diff++;
                Check(orig.Length == now.Length && diff == 8, "yalnizca [DlssNr] icindeki 8 satir degisti (satir sayisi ayni, degisen=" + diff + ")");
                int otherEnabled = now.Count(l => l.Trim() == "Enabled=auto");
                Check(otherEnabled == orig.Count(l => l.Trim() == "Enabled=auto") - 1, "diger bolumlerdeki 'Enabled' anahtarlarina dokunulmadi");
                // ReShade efekt listesi: DLSS5_Feed açılıp kapanırken diğer teknikler korunmalı
                File.WriteAllText(Path.Combine(tmp, "ReShadePreset.ini"), "Techniques=\r\nTechniqueSorting=DLSS5_Feed@DLSS5_Feed.fx\r\n\r\n[DLSS5_Feed.fx]\r\nMV_SCALE=1.0\r\n");
                Check(Dlss5Mod.FeedTechniqueOn(tmp) == false, "bos 'Techniques=' -> efekt KAPALI algilaniyor (God of War'daki durum)");
                Dlss5Mod.SetFeedTechnique(tmp, true);
                Check(Dlss5Mod.FeedTechniqueOn(tmp) == true && File.ReadAllText(Path.Combine(tmp, "ReShadePreset.ini")).Contains("MV_SCALE=1.0"), "efekt acildi, diger ayarlar korundu");
                File.WriteAllText(Path.Combine(tmp, "ReShadePreset.ini"), "Techniques=SMAA@SMAA.fx\r\n");
                Dlss5Mod.SetFeedTechnique(tmp, true);
                Check(File.ReadAllLines(Path.Combine(tmp, "ReShadePreset.ini"))[0] == "Techniques=DLSS5_Feed@DLSS5_Feed.fx,SMAA@SMAA.fx", "Feeder ilk siraya eklendi, kullanicinin SMAA efekti korundu");
                Dlss5Mod.WriteNr(ini, new Dlss5Mod.NrSettings { Enabled = true });
                var s2 = Dlss5Mod.ReadNr(ini);
                Check(s2.Style == null && s2.Intensity == null && s2.Enabled == true, "'Varsayilana don' degerleri tekrar auto yapiyor");
            }
            catch (Exception ex) { Check(false, "ini testi istisna: " + ex.Message); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
            sb.AppendLine(allOk ? "SONUC: BASARILI" : "SONUC: HATA VAR");
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return allOk ? 0 : 1;
        }

        /// <summary>Tanı: donanım izleyicisini 10 sn çalıştırıp her saniyenin GPU / CPU değerlerini nvidia-smi ile yan yana yazar.</summary>
        static int HwSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            HwMonitor.Start();
            for (int i = 0; i < 16; i++)
            {
                if (i == 4) { HwMonitor.SimulateDriverReset(); sb.AppendLine("--- surucu sifirlama taklidi (NVML kapatildi) ---"); }
                Thread.Sleep(1000);
                var s = HwMonitor.Latest;
                if (s == null) { sb.AppendLine("t=" + (i + 1) + " veri yok"); continue; }
                sb.AppendLine("t=" + (i + 1) + " gpuKaynak=" + HwMonitor.GpuSource + " gpuSicaklik=" + s.GpuTemp + " mhz=" + s.GpuMhz + " guc=" + s.GpuPower +
                    " kullanim=" + s.GpuPct + " | cpu=" + s.CpuTemp + " (" + HwMonitor.CpuTempSource + ") lhm=" + Lhm.Running + " lhmGpu=" + Lhm.GpuTemp);
            }
            string smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (File.Exists(smi)) sb.AppendLine("nvidia-smi: " + Shell.Run(smi, "--query-gpu=temperature.gpu,clocks.gr,power.draw,utilization.gpu,driver_version --format=csv,noheader", 5000));
            Lhm.Stop();
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        /// <summary>Tanı: GPU'nun DLSS desteğini ve oyunlardaki DLSS / FSR / XeSS kütüphanelerini dosyaya yazar.</summary>
        static int DlssSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            SysInfo.Load();
            foreach (var g in SysInfo.Gpus) sb.AppendLine("GPU: " + g.Name + " | " + g.Vendor + " | surucu " + g.Driver + " | RTX nesli=" + Dlss.RtxGeneration(g.Name));
            var s = Dlss.Support();
            sb.AppendLine("Secilen: " + s.Gpu + " SR=" + s.SuperRes + " RR=" + s.RayRecon + " FG=" + s.FrameGen + " MFG=" + s.MultiFrameGen + " DLSS5=" + s.Dlss5);
            sb.AppendLine("Not: " + s.Note);
            foreach (var n in new[] { "NVIDIA GeForce RTX 2060", "NVIDIA GeForce RTX 3080 Ti", "NVIDIA GeForce RTX 4070 Laptop GPU", "NVIDIA GeForce RTX 5090",
                                      "NVIDIA RTX A4000", "NVIDIA RTX 2000 Ada Generation", "NVIDIA RTX PRO 6000 Blackwell", "NVIDIA GeForce GTX 1660 SUPER", "AMD Radeon RX 7800 XT" })
                sb.AppendLine("  nesil(" + n + ") = " + Dlss.RtxGeneration(n));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var list = Dlss.ScanGames(null);
            sb.AppendLine("--- " + list.Count + " oyun, " + sw.ElapsedMilliseconds + " ms ---");
            foreach (var r in list)
            {
                sb.AppendLine(r.Name + " [" + r.Source + "] " + r.Dir);
                foreach (var kv in r.Libs) sb.AppendLine("    " + kv.Key + " = " + Dlss.Generation(kv.Value) + " (" + kv.Value.Version + ") " + kv.Value.Path);
            }
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        static int DiskSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            try
            {
                foreach (var d in DiskTools.Health())
                {
                    sb.AppendLine("Disk " + d.Number + ": " + d.Model + " | " + d.Media + " " + d.Bus + " | kaynak=" + d.Source);
                    sb.AppendLine("  saglik=" + d.HealthText + " sicaklik=" + d.TempC + " kullanilan%=" + d.PercentUsed + " omur%=" + d.LifePercent +
                        " yedek=" + d.AvailSpare + "/" + d.SpareThreshold + " kritik=" + d.CriticalWarning);
                    sb.AppendLine("  okunanTB=" + d.ReadTB.ToString("0.00") + " yazilanTB=" + d.WrittenTB.ToString("0.00") + " saat=" + d.PowerOnHours +
                        " dongu=" + d.PowerCycles + " guvensiz=" + d.UnsafeShutdowns + " medyaHata=" + d.MediaErrors);
                    sb.AppendLine("  notlar=" + string.Join(" ", d.Notes.ToArray()));
                }
            }
            catch (Exception ex) { sb.AppendLine("HEALTH EXC " + ex); }
            var r = DiskTools.Bench("C:\\", 512L * 1024 * 1024, (m, x) => sb.AppendLine("  > " + m), () => false);
            sb.AppendLine("bench: seqR=" + r.SeqRead.ToString("0") + " seqW=" + r.SeqWrite.ToString("0") + " 4kR=" + r.RndRead.ToString("0.0") + " (" + r.RndReadIops.ToString("0") + " IOPS) 4kW=" + r.RndWrite.ToString("0.0") + " err=" + r.Error);
            sb.AppendLine("tmp kaldi mi: " + File.Exists(@"C:\CoreTune_hiz_testi.tmp"));
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }

        static int FpsSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            FpsTracker.Diagnostics = true;
            bool ok = FpsTracker.Start();
            sb.AppendLine("start=" + ok + " error=" + FpsTracker.Error);
            for (int i = 0; i < 10; i++)
            {
                Thread.Sleep(1000);
                sb.AppendLine("t=" + (i + 1) + "s running=" + FpsTracker.Running + " events=" + FpsTracker.EventsSeen);
            }
            sb.AppendLine("--- histogram (saglayici#olay = adet) ---");
            lock (FpsTracker.Histogram)
                foreach (var kv in FpsTracker.Histogram.OrderByDescending(k => k.Value).Take(30)) sb.AppendLine(kv.Key + " = " + kv.Value);
            sb.AppendLine("--- son 1 sn kare gonderen islemler ---");
            foreach (var kv in FpsTracker.TopPresenters().Take(15))
            {
                int pid; int.TryParse(kv.Key.Substring(kv.Key.LastIndexOf('(') + 1).TrimEnd(')'), out pid);
                var s = FpsTracker.Stats(pid);
                sb.AppendLine(kv.Key + " : " + kv.Value + " kare/sn  fps=" + s.Fps.ToString("0.0") + " avg=" + s.Avg.ToString("0.0") + " low1=" + s.Low1.ToString("0.0"));
            }
            sb.AppendLine("target=" + FpsTracker.PickTarget(0));
            FpsTracker.Stop();
            Thread.Sleep(500);
            sb.AppendLine("stopped running=" + FpsTracker.Running);
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            return 0;
        }
    }
}
