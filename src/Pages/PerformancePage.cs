using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Management;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoreTune
{
    public class PerformancePage : PageBase
    {
        public override string PageTitle { get { return "Performans"; } }
        public override string PageSubtitle { get { return "Tek tıkla oyun performansı — her değişiklik açıklanır ve tek tıkla geri alınabilir"; } }

        Card quick, powerCard;
        TextBlock quickText;
        readonly List<PresetTile> tiles = new List<PresetTile>();
        FlatButton bRestore, bExplain, bUpdate;

        void UpdatePauseButton()
        {
            var until = UpdatePause.PausedUntil;
            bUpdate.Text = until.HasValue ? "Güncellemeleri Sürdür (" + until.Value.ToString("dd.MM") + "'e kadar duraklatıldı)" : "Güncellemeleri 7 Gün Duraklat";
            bUpdate.Tint = until.HasValue ? (Color?)Theme.Warn : null;
            bUpdate.AutoWidth();
            bUpdate.Invalidate();
            quick.PerformLayout();
        }

        void ToggleUpdatePause()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (UpdatePause.PausedUntil.HasValue)
            {
                UpdatePause.Resume();
                Status("Windows Update yeniden etkin.");
            }
            else
            {
                if (MessageBox.Show("Windows Update 7 gün boyunca duraklatılacak.\n\nNeden: Oyun / turnuva haftasında güncellemelerin arka planda inmesini, " +
                    "kurulmasını ve beklenmedik yeniden başlatmaları önler.\n\nNe yapılır: Windows Ayarlar → Windows Update → ‘Güncellemeleri duraklat’ ile birebir aynı ayar yazılır. " +
                    "7 gün sonra Windows otomatik olarak güncellemeye devam eder; istediğiniz an ‘Sürdür’ diyebilirsiniz.\n\nNot: Güvenlik güncellemeleri de bekletilir — uzun süre duraklatmayın.\n\nDevam edilsin mi?",
                    "Güncellemeleri Duraklat", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
                UpdatePause.Pause(7);
                Status("Windows Update 7 gün duraklatıldı.");
            }
            UpdatePauseButton();
        }
        FlatButton bUltimate, bPowerCpl, bPowerInfo;
        readonly List<PlanButton> plans = new List<PlanButton>();
        TweakListCard gameCard, sysCard;

        // ---- CPU Güç & Isı ----
        Card cpuCard;
        TextBlock cpuLive, cpuDiag;
        FlatButton bCpuQuality, bCpuDefault, bCpuCool, bCpuSilent, bCpuWhy, bIdleTest, bAutoGame;
        FlatButton[] cpuButtons;

        // ---- Sağlık Kontrolleri ----
        Card healthCard;
        TextBlock healthText;
        FlatButton bStability, bDisplaySettings, bExport, bImport;
        FlatButton[] healthButtons;
        readonly System.Windows.Forms.Timer cpuTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly CpuWakers wakers = new CpuWakers();
        CpuPower.Mode cpuMode = CpuPower.Mode.Default;
        int minState = -1;
        volatile bool cpuBusy;

        // ---- Tek Tıkla Performans (sade görünüm) ----
        Card simpleCard;
        TextBlock simpleHead, simpleList, simpleNote;
        FlatButton bSimpleQuality, bSimpleReset, bSimpleWhat;
        FlatButton[] simpleButtons;
        volatile bool simpleBusy;
        readonly List<PerfModeRow> modeRows = new List<PerfModeRow>();
        PerfMode curMode = PerfMode.None;
        ComboBox plansCombo;
        TextBlock plansLabel;
        List<PowerPlan> planList = new List<PowerPlan>();
        bool plansLoading;
        TweakListCard svcCard;

        public PerformancePage()
        {
            // ---- Performans Modları: tek seçimlik, her biri açma/kapama anahtarlı; güç planı modun parçasıdır ----
            simpleCard = new Card { Title = "Performans Modları", Subtitle = "birini açın — güç planı, işlemci ve Windows ayarları birlikte ayarlanır" };
            simpleHead = new TextBlock("Durum kontrol ediliyor…") { Font = Theme.H2, Color = Theme.Text };
            simpleList = new TextBlock("") { Font = Theme.Small, Color = Theme.TextDim };
            simpleNote = new TextBlock("Hiçbir mod oyunlarınızın grafik ayarlarına veya çözünürlüğe dokunmaz. Açık modun anahtarını kapatmak her şeyi " +
                "Windows varsayılanına döndürür. Her ayarın tek tek açıklaması aşağıdaki listelerde (ⓘ).") { Font = Theme.Small };
            modeRows.Add(new PerfModeRow(PerfMode.Max, "Maksimum Performans", "YENİ", Theme.Accent2,
                "Her milisaniye için: Kaliteli Performans'ın hepsi + Windows animasyonları ve saydamlık kapalı, güç kısıtlama yok, telemetri ve gereksiz hizmetler kapalı.",
                "Güç planı: Nihai Performans  •  CPU: turbo Agresif, EPP 0  •  Windows görünümü sadeleşir"));
            modeRows.Add(new PerfModeRow(PerfMode.Quality, "Kaliteli Performans", "ÖNERİLEN", Theme.Good,
                "Oyun için en iyi denge: işlemci oyunda bekletmeden tam hıza çıkar, Windows oyuna öncelik verir. Windows'un görünümü değişmez.",
                "Güç planı: Yüksek Performans  •  CPU: turbo Agresif, EPP 0"));
            if (HasBattery())
                modeRows.Add(new PerfModeRow(PerfMode.Laptop, "Dizüstü Oyun", null, Theme.Warn,
                    "Pil ömrünü ve ısıyı artırmayan oyun ayarları; güç kısıtlama açık kalır.",
                    "Güç planı: değiştirilmez"));
            modeRows.Add(new PerfModeRow(PerfMode.Default, "Windows Varsayılanı", null, Theme.Accent,
                "CoreTune'un yaptığı her şey geri alınır.",
                "Güç planı: Dengeli  •  CPU: Windows ayarı"));
            modeRows.Add(new PerfModeRow(PerfMode.Cool, "Boşta Serin", null, Theme.Accent,
                "Masaüstünde daha serin ve sessiz; turbo ani yüklerde geç devreye girer — hızlı oyunlarda FPS düşebilir.",
                "Güç planı: Dengeli  •  CPU: turbo Verimli Agresif, EPP %50"));
            modeRows.Add(new PerfModeRow(PerfMode.Silent, "Sessiz (Turbo Kapalı)", null, Theme.Warn,
                "İşlemci taban hızında kalır: çok serin ve sessiz, oyunlarda %10–20+ performans kaybı. Gece / film / ofis için.",
                "Güç planı: Dengeli  •  CPU: turbo kapalı"));
            foreach (var r in modeRows)
            {
                var row = r;
                row.First = row == modeRows[0];
                row.Toggle.CheckedChanged += (s, e) => ModeToggled(row);
                simpleCard.Controls.Add(row);
            }

            bSimpleQuality = new FlatButton("Kaliteli Performans", true, "") { Visible = false }; // iş kilidi (SetOpButtons) uyumluluğu
            bSimpleReset = new FlatButton("Her Şeyi Sıfırla", false, "");
            bSimpleWhat = new FlatButton("Modlar ne değiştiriyor?", false, "");
            bSimpleReset.Click += (s, e) => RevertAll();
            bSimpleWhat.Click += (s, e) => MessageBox.Show(MaxText() + "\n\n──────────\n\n" + QualityText() + "\n\n──────────\n\n" + CpuModesText(),
                "Performans Modları", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // Güç planı artık ayrı bir kart değil: modların içinde. Gelişmiş araçlar kartın altında.
            bUltimate = new FlatButton("", false, "") { Visible = false };
            plansCombo = DarkInput.Combo(false);
            plansCombo.Width = Theme.S(260);
            plansCombo.SelectedIndexChanged += (s, e) => PlanPicked();
            plansLabel = new TextBlock("Etkin güç planı:") { Font = Theme.BodyBold, Wrap = false, Color = Theme.Text };
            bPowerInfo = new FlatButton("Güç planları ne değiştirir?", false, "");
            bPowerCpl = new FlatButton("Gelişmiş Güç Ayarları", false, "");
            bPowerInfo.Click += (s, e) => ShowPowerInfo(false);
            bPowerCpl.Click += (s, e) => Shell.Open("control.exe", "powercfg.cpl");

            bRestore = new FlatButton("Geri Yükleme Noktası", false, "");
            bExplain = new FlatButton("Ayrıntılı açıklamaları sor", false, "");
            bRestore.Click += (s, e) => CreateRestorePointUi();
            bExplain.Click += (s, e) =>
            {
                bool cur = Settings.Bool("confirmTweaks", true);
                Settings.Set("confirmTweaks", !cur);
                UpdateExplainBtn();
                Status(!cur ? "Ayar açılmadan önce açıklama gösterilecek." : "Ayarlar sorulmadan uygulanacak (ⓘ ile açıklamayı her zaman görebilirsiniz).");
            };
            bUpdate = new FlatButton("Güncellemeleri 7 Gün Duraklat", false, "");
            bUpdate.Click += (s, e) => ToggleUpdatePause();
            simpleButtons = new[] { bSimpleReset, bSimpleWhat, bPowerInfo, bPowerCpl, bRestore, bUpdate, bExplain };
            simpleCard.Controls.AddRange(new Control[] { simpleHead, simpleList, simpleNote }); // güç planı seçicisi yok: mod anahtarları planı seçer
            simpleCard.Controls.AddRange(simpleButtons);
            simpleCard.Arrange = ArrangeSimple;
            Controls.Add(simpleCard);
            quick = simpleCard;       // eski kod yolları (UpdateExplainBtn / UpdatePauseButton) bu kartı yeniden yerleştirir
            powerCard = simpleCard;

            // ---- İşlemci: canlı ölçüm ve ek araçlar (modlar yukarıda) ----
            cpuCard = new Card { Title = "İşlemci (canlı)", Subtitle = "frekans, yük, sıcaklık ve işlemciyi uyandıran programlar" };
            cpuLive = new TextBlock("Ölçülüyor…") { Font = Theme.BodyBold, Color = Theme.Text, Wrap = false };
            cpuDiag = new TextBlock("") { Font = Theme.Small };
            bCpuDefault = new FlatButton("", false, "");
            bCpuCool = new FlatButton("", false, "");
            bCpuSilent = new FlatButton("", false, "");
            bCpuQuality = new FlatButton("", false, "");
            bCpuWhy = new FlatButton("Bu modlar ne yapar?", false, "");
            bCpuWhy.Click += (s, e) => MessageBox.Show(CpuModesText(), "CPU Modları", MessageBoxButtons.OK, MessageBoxIcon.Information);
            bIdleTest = new FlatButton("Boşta Testi (5 dk)", false, "");
            bIdleTest.Click += (s, e) => ToggleIdleTest();
            bAutoGame = new FlatButton("Oyunda tam performans", false, "");
            bAutoGame.Click += (s, e) =>
            {
                CpuPower.AutoGame = !CpuPower.AutoGame;
                UpdateAutoGameBtn();
                Status(CpuPower.AutoGame ? "Profili olan bir oyun açılınca Serin/Sessiz mod geçici olarak kapatılacak." : "Oyun sırasında CPU modu değiştirilmeyecek.");
            };
            cpuButtons = new[] { bAutoGame, bIdleTest, bCpuWhy };
            cpuCard.Controls.Add(cpuLive);
            cpuCard.Controls.Add(cpuDiag);
            cpuCard.Controls.AddRange(cpuButtons);
            cpuCard.Arrange = ArrangeCpu;
            Controls.Add(cpuCard);
            cpuTimer.Tick += (s, e) => SampleCpu();

            healthCard = new Card { Title = "Sağlık Kontrolleri", Subtitle = "yalnızca okur — hiçbir ayarı değiştirmez" };
            healthText = new TextBlock("Ekran kontrol ediliyor…") { Font = Theme.Small };
            bStability = new FlatButton("Kararlılık Kontrolü (WHEA / mavi ekran)", true, "");
            bDisplaySettings = new FlatButton("Ekran Ayarlarını Aç", false, "");
            bExport = new FlatButton("Ayarları Dışa Aktar", false, "");
            bImport = new FlatButton("Ayarları İçe Aktar", false, "");
            bStability.Click += (s, e) => RunStability();
            bDisplaySettings.Click += (s, e) => Shell.Open("ms-settings:display-advanced");
            bExport.Click += (s, e) => ExportSettings();
            bImport.Click += (s, e) => ImportSettings();
            healthButtons = new[] { bStability, bDisplaySettings, bExport, bImport };
            healthCard.Controls.Add(healthText);
            healthCard.Controls.AddRange(healthButtons);
            healthCard.Arrange = ArrangeHealth;
            Controls.Add(healthCard);

            gameCard = new TweakListCard("Oyun Optimizasyonları", "ⓘ ile her ayarın ne yaptığını görün", TweakEngine.Group("game"));
            sysCard = new TweakListCard("Sistem Optimizasyonları", "arka plan yükünü azaltın", TweakEngine.Group("system"));
            svcCard = new TweakListCard("Gereksiz Windows Hizmetleri", "hizmet silinmez — devre dışı bırakılır, anahtarı kapatınca geri gelir", TweakEngine.Group("services"));
            Controls.Add(gameCard);
            Controls.Add(sysCard);
            Controls.Add(svcCard);
        }

        void UpdateExplainBtn()
        {
            bExplain.Text = Settings.Bool("confirmTweaks", true) ? "Açıklama: AÇIK" : "Açıklama: KAPALI";
            bExplain.AutoWidth();
            bExplain.Invalidate();
            quick.PerformLayout();
        }

        // ================= Performans Modları =================

        static Catalog.Preset PresetOf(string id) { return Catalog.Presets().First(p => p.Id == id); }

        void RefreshSimple()
        {
            if (simpleBusy) return;
            simpleBusy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var m = CpuPower.Mode.Default;
                List<PowerPlan> list = new List<PowerPlan>();
                bool fullNow = false, anyBackup = false;
                int qDone = 0, qTotal = 0, mDone = 0, mTotal = 0, lDone = 0, lTotal = 0;
                try { m = CpuPower.Current(); } catch { }
                try { fullNow = CpuPower.FullPerformanceNow; } catch { }
                try { list = PowerPlans.List(); } catch { }
                try
                {
                    var q = PresetTweaks(PresetOf("quality")); qTotal = q.Count; qDone = q.Count(t => t.IsApplied());
                    var mx = PresetTweaks(PresetOf("max")); mTotal = mx.Count; mDone = mx.Count(t => t.IsApplied());
                    var lp = PresetTweaks(PresetOf("laptop")); lTotal = lp.Count; lDone = lp.Count(t => t.IsApplied());
                    anyBackup = TweakEngine.All.Any(t => TweakEngine.HasBackup(t));
                }
                catch { }
                Ui(() => { simpleBusy = false; ShowSimple(m, fullNow, list, anyBackup, qDone, qTotal, mDone, mTotal, lDone, lTotal); });
            });
        }

        void ShowSimple(CpuPower.Mode m, bool fullNow, List<PowerPlan> list, bool anyBackup, int qDone, int qTotal, int mDone, int mTotal, int lDone, int lTotal)
        {
            var plan = list.FirstOrDefault(p => p.Active);
            bool planUlt = plan != null && (plan.Guid == PowerPlans.Ultimate || PowerPlans.IsUltimateName(plan.Name));
            bool planHigh = plan != null && plan.Guid == PowerPlans.High;
            bool planBal = plan != null && plan.Guid == PowerPlans.Balanced;
            bool cpuLimited = m == CpuPower.Mode.Cool || m == CpuPower.Mode.Silent;
            bool cpuFull = !cpuLimited && (m == CpuPower.Mode.Quality || fullNow);

            // Hangi mod açık? Gerçek değerlere bakılır (ad / kayıt değil).
            if (m == CpuPower.Mode.Cool) curMode = PerfMode.Cool;
            else if (m == CpuPower.Mode.Silent) curMode = PerfMode.Silent;
            else if (cpuFull && planUlt && mTotal > 0 && mDone == mTotal) curMode = PerfMode.Max;
            else if (cpuFull && (planHigh || planUlt) && qTotal > 0 && qDone == qTotal) curMode = PerfMode.Quality;
            else if (HasBattery() && lTotal > 0 && lDone == lTotal) curMode = PerfMode.Laptop;
            else if (m == CpuPower.Mode.Default && !anyBackup && (planBal || plan == null)) curMode = PerfMode.Default;
            else curMode = PerfMode.None;

            foreach (var r in modeRows) r.SetOn(r.Mode == curMode);

            var cur = modeRows.FirstOrDefault(r => r.Mode == curMode);
            if (curMode == PerfMode.Max || curMode == PerfMode.Quality) { simpleHead.Text = "✓ " + cur.Title + " açık — oyun için tam performans"; simpleHead.Color = Theme.Good; }
            else if (curMode == PerfMode.Cool || curMode == PerfMode.Silent) { simpleHead.Text = "⚠ " + cur.Title + " açık — işlemci kısılmış, oyunda FPS düşük olur"; simpleHead.Color = Theme.Warn; }
            else if (curMode == PerfMode.Laptop) { simpleHead.Text = "✓ Dizüstü Oyun açık"; simpleHead.Color = Theme.Good; }
            else if (curMode == PerfMode.Default) { simpleHead.Text = "○ Windows varsayılanı — performans ayarı yapılmamış"; simpleHead.Color = Theme.TextDim; }
            else { simpleHead.Text = "◐ Özel ayarlar — bir modu açarak toparlayın"; simpleHead.Color = Theme.Accent; }

            string cpuText = cpuFull ? "oyunda tam hıza çıkıyor (turbo tam açık)" :
                             m == CpuPower.Mode.Cool ? "serin modda — turbo geç devreye giriyor" :
                             m == CpuPower.Mode.Silent ? "turbo kapalı — taban hızda" :
                             "Windows'un standart ayarı (enerji tasarrufu biraz öncelikli)";
            simpleList.Text = "Güç planı: " + (plan != null ? plan.Name : "bilinmiyor") + "    •    İşlemci: " + cpuText + "    •    Oyun ayarları: " + qDone + " / " + qTotal + " açık    •    Maksimum ek ayarları: " + Math.Max(0, mDone - qDone) + " / " + Math.Max(0, mTotal - qTotal);

            // Güç planı seçici (modların içinde)
            plansLoading = true;
            try
            {
                planList = list;
                plansCombo.Items.Clear();
                foreach (var p in list) plansCombo.Items.Add(p.Name + (p.Guid == PowerPlans.Ultimate || PowerPlans.IsUltimateName(p.Name) ? "  (Maksimum)" : p.Guid == PowerPlans.High ? "  (Kaliteli)" : p.Guid == PowerPlans.Balanced ? "  (Varsayılan / Serin / Sessiz)" : ""));
                int ai = list.FindIndex(p => p.Active);
                if (ai >= 0) plansCombo.SelectedIndex = ai;
            }
            finally { plansLoading = false; }
            PerformLayout();
            simpleCard.PerformLayout();
        }

        void PlanPicked()
        {
            if (plansLoading || plansCombo.SelectedIndex < 0 || plansCombo.SelectedIndex >= planList.Count) return;
            var p = planList[plansCombo.SelectedIndex];
            if (p.Active) return;
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); RefreshSimple(); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { PowerPlans.SetActive(p.Guid); } catch { }
                Ui(() => { Status("Güç planı: " + p.Name); RefreshSimple(); RefreshCpuMode(); });
            });
        }

        public static string MaxText()
        {
            return "Maksimum Performans — her milisaniye için.\n\n" +
                   "1) Önce CoreTune'un daha önce yaptığı her şey sıfırlanır.\n\n" +
                   "2) Sonra şunlar açılır:\n" +
                   "• Kaliteli Performans'ın tüm ayarları (oyun önceliği, Oyun Modu, HAGS, fare 1:1, yapışkan tuş uyarısı kapalı, ağ gecikmesi…)\n" +
                   "• Güç planı: Nihai Performans — çekirdekler hiç uyumaz, işlemci her an en yüksek hıza hazır.\n" +
                   "• İşlemci: turbo Agresif, EPP 0.\n" +
                   "• Windows animasyonları ve saydamlık kapalı, güç kısıtlama (Power Throttling) kapalı.\n" +
                   "• Telemetri ve gereksiz hizmetler kapalı (WAP Push, Haritalar, Faks, Mağaza tanıtım, Hata bildirimi, Insider, Media Player paylaşımı, Bağlantı izleme).\n\n" +
                   "Değişmeyenler: oyun grafikleri ve çözünürlük.\n" +
                   "Bedeli: Windows arayüzü sadeleşir; bilgisayar boştayken daha sıcak çalışır ve daha çok elektrik harcar.\n" +
                   "Geri almak için: modun anahtarını kapatın veya ‘Her Şeyi Sıfırla’.";
        }

        /// <summary>Mod satırındaki anahtar tıklandı: kapalıysa o modu uygular, açıksa Windows varsayılanına döner.</summary>
        void ModeToggled(PerfModeRow row)
        {
            bool wantOn = row.Toggle.Checked;
            if (!wantOn)
            {
                // Açık modu kapatmak = her şeyi sıfırla (Windows varsayılanı zaten açıksa yapılacak bir şey yok)
                if (row.Mode == PerfMode.Default) { RefreshSimple(); return; }
                RevertAll();
                RefreshSimple();
                return;
            }
            switch (row.Mode)
            {
                case PerfMode.Quality: ApplyQualityPerformance(); break;
                case PerfMode.Max: ApplyMaxPerformance(); break;
                case PerfMode.Default: RevertAll(); break;
                case PerfMode.Cool: ApplyCool(CpuPower.Mode.Cool); break;
                case PerfMode.Silent: ApplyCool(CpuPower.Mode.Silent); break;
                case PerfMode.Laptop: ApplyPreset(PresetOf("laptop")); break;
            }
            RefreshSimple(); // iptal edildiyse anahtarlar gerçek duruma döner
        }

        void ApplyMaxPerformance()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (MessageBox.Show(MaxText() + "\n\nDevam edilsin mi?", "Maksimum Performans", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            if (!BeginOp()) return;
            Status("Maksimum Performans uygulanıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string res, err = null;
                try { res = Optimizer.ApplyMaxPerformance(); } catch (Exception ex) { res = null; err = ex.Message; }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    Status(err == null ? "Maksimum Performans açık: " + res : "Maksimum Performans uygulanamadı: " + err);
                    if (err == null)
                        MessageBox.Show("Maksimum Performans açıldı.\n\n• " + res + "\n\n⟳ Animasyon, HAGS, güç kısıtlama ve Nagle ayarlarının tam etkili olması için bilgisayarı bir kez yeniden başlatın.",
                            "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        void ApplyCool(CpuPower.Mode m)
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (MessageBox.Show(CpuPower.ModeName(m) + " açılacak: güç planı Dengeli yapılır ve işlemci modu uygulanır. Oyun / Windows ayarlarınız korunur.\n\n" + CpuModesText() + "\n\nDevam edilsin mi?",
                    CpuPower.ModeName(m), MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            if (!BeginOp()) return;
            Status(CpuPower.ModeName(m) + " uygulanıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string res, err = null;
                try { res = Optimizer.ApplyCoolMode(m); } catch (Exception ex) { res = null; err = ex.Message; }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    Status(err == null ? CpuPower.ModeName(m) + " açık: " + res : CpuPower.ModeName(m) + " uygulanamadı: " + err);
                });
            });
        }

        int SimpleHeight(int width)
        {
            int w = width - Theme.S(36);
            return simpleCard.HeaderHeight - Theme.S(4) + simpleHead.MeasureHeight(w) + Theme.S(6) + simpleList.MeasureHeight(w) + Theme.S(10) +
                   modeRows.Sum(r => r.Height) + Theme.S(12) +
                   simpleNote.MeasureHeight(w) + Theme.S(12) + FlowRows(simpleButtons, w) * (bSimpleReset.Height + Theme.S(8)) + Theme.S(10);
        }

        void ArrangeSimple()
        {
            int p = simpleCard.Pad, w = simpleCard.Width - p * 2, y = simpleCard.HeaderHeight - Theme.S(4);
            int h = simpleHead.MeasureHeight(w);
            simpleHead.SetBounds(p, y, w, h); y += h + Theme.S(6);
            h = simpleList.MeasureHeight(w);
            simpleList.SetBounds(p, y, w, h); y += h + Theme.S(10);
            foreach (var r in modeRows) { r.SetBounds(1, y, simpleCard.Width - 2, r.Height); y += r.Height; }
            y += Theme.S(12);

            h = simpleNote.MeasureHeight(w);
            simpleNote.SetBounds(p, y, w, h); y += h + Theme.S(12);
            FlowButtons(simpleButtons, p, simpleCard.Width - p, ref y);
        }

        public override void Activated()
        {
            RefreshSimple();
            gameCard.RefreshStates();
            sysCard.RefreshStates();
            svcCard.RefreshStates();
            UpdateExplainBtn();
            UpdatePauseButton();
            RefreshCpuMode();
            UpdateAutoGameBtn();
            RefreshDisplay();
            wakers.Sample(0); // ilk örnek: sonraki ölçüm buna göre fark alır
            cpuTimer.Start();
        }

        void UpdateAutoGameBtn()
        {
            bAutoGame.Text = "Oyun açılınca serin modu kapat: " + (CpuPower.AutoGame ? "AÇIK" : "KAPALI");
            bAutoGame.Tint = CpuPower.AutoGame ? (Color?)Theme.Accent : null;
            bAutoGame.AutoWidth();
            bAutoGame.Invalidate();
            PerformLayout();
        }

        // ================= Boşta testi =================

        void ToggleIdleTest()
        {
            if (IdleTest.Running)
            {
                IdleTest.Cancel();
                Status("Boşta testi iptal ediliyor…");
                return;
            }
            if (MessageBox.Show("5 dakika boyunca işlemcinin ortalama frekansı, sıcaklığı, gücü ve onu en çok uyandıran programlar ölçülecek.\n\n" +
                    "Doğru sonuç için: oyunları, tarayıcıyı ve Ryzen Master / HWiNFO gibi izleme programlarını kapatın ve test bitene kadar bilgisayara dokunmayın.\n\n" +
                    "Sonuç kaydedilir; farklı modlarda (Varsayılan / Boşta Serin / Sessiz) test edip karşılaştırabilirsiniz.\n\nBaşlatılsın mı?",
                    "Boşta Testi", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            bIdleTest.Text = "Testi Durdur";
            bIdleTest.AutoWidth();
            PerformLayout();
            IdleTest.Run(CpuPower.ModeName(cpuMode), r => Ui(() =>
            {
                bIdleTest.Text = "Boşta Testi (5 dk)";
                bIdleTest.AutoWidth();
                PerformLayout();
                if (r == null) { Status("Boşta testi iptal edildi."); return; }
                Status("Boşta testi bitti: " + r.Line());
                var hist = IdleTest.History();
                string msg = "Sonuç (" + r.Mode + "):\n" + r.Line() + "\n\nEn çok uyandıranlar (ortalama CPU payı):\n" + (r.Culprits == "" ? "—" : r.Culprits);
                var others = hist.Skip(1).Take(6).ToList();
                if (others.Count > 0) msg += "\n\nÖnceki testler:\n" + string.Join("\n", others.Select(x => x.Line()).ToArray());
                var prevOther = hist.Skip(1).FirstOrDefault(x => x.Mode != r.Mode);
                if (prevOther != null && r.Temp > 0 && prevOther.Temp > 0)
                    msg += "\n\n" + prevOther.Mode + " → " + r.Mode + ": " + (r.Temp - prevOther.Temp).ToString("+0.0;-0.0") + " °C, " +
                           (r.Watt > 0 && prevOther.Watt > 0 ? (r.Watt - prevOther.Watt).ToString("+0.0;-0.0") + " W" : "");
                msg += "\n\nİpucu: Listede gereksiz bir program varsa ‘Başlangıç’ sayfasından açılışta çalışmasını kapatabilirsiniz.";
                MessageBox.Show(msg, "Boşta Testi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }));
        }

        // ================= Sağlık kontrolleri =================

        bool displayOk = true;

        void RefreshDisplay()
        {
            List<DisplayCheck.Info> list;
            try { list = DisplayCheck.Check(); } catch { list = new List<DisplayCheck.Info>(); }
            var sb = new System.Text.StringBuilder();
            displayOk = true;
            foreach (var d in list)
            {
                if (d.Ok) sb.Append("✓ Ekran " + d.Device + ": " + d.W + "×" + d.H + " @ " + d.Hz + " Hz — bu çözünürlükte desteklenen en yüksek hız.\n");
                else
                {
                    displayOk = false;
                    sb.Append("⚠ Ekran " + d.Device + ": " + d.W + "×" + d.H + " @ " + d.Hz + " Hz çalışıyor ama " + d.MaxHz + " Hz destekliyor! " +
                              "Windows Ayarlar → Ekran → Gelişmiş ekran → ‘Yenileme hızı’ndan " + d.MaxHz + " Hz seçin; oyunlar çok daha akıcı görünür.\n");
                }
            }
            if (list.Count == 0) sb.Append("Ekran bilgisi okunamadı.\n");
            sb.Append("Kararlılık kontrolü, Windows olay günlüğünde son 30 günün WHEA (donanım hatası), mavi ekran ve beklenmedik kapanma kayıtlarını tarar — " +
                      "Curve Optimizer / undervolt sonrası kararsızlığı erken yakalamak için.");
            healthText.Text = sb.ToString();
            bDisplaySettings.Visible = !displayOk;
            PerformLayout();
        }

        void RunStability()
        {
            bStability.Enabled = false;
            Status("Olay günlüğü taranıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = Stability.Check(30);
                Ui(() =>
                {
                    bStability.Enabled = true;
                    Status(r.Error != null ? "Olay günlüğü okunamadı." : r.Bad ? "Kararlılık: dikkat gerektiren kayıt var." : "Kararlılık: sorun kaydı yok.");
                    MessageBox.Show(Stability.Describe(r), "Kararlılık Kontrolü", MessageBoxButtons.OK,
                        r.Error != null || r.Bad ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                });
            });
        }

        void ExportSettings()
        {
            using (var d = new SaveFileDialog { Filter = "CoreTune ayarları (*.ctsettings)|*.ctsettings", FileName = "CoreTune-ayarlar-" + DateTime.Now.ToString("yyyyMMdd") + ".ctsettings" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    SettingsTransfer.Export(d.FileName);
                    Status("Ayarlar dışa aktarıldı: " + d.FileName);
                    MessageBox.Show("Ayarlar ve oyun profilleri kaydedildi.\n\nFormat sonrası veya başka bir bilgisayarda ‘Ayarları İçe Aktar’ ile geri yükleyebilirsiniz. " +
                        "(Bu bilgisayara özel orijinal değer yedekleri dosyaya dahil edilmez.)", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("Kaydedilemedi: " + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        void ImportSettings()
        {
            using (var d = new OpenFileDialog { Filter = "CoreTune ayarları (*.ctsettings)|*.ctsettings|Tüm dosyalar|*.*" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    int s, p;
                    string err = SettingsTransfer.Import(d.FileName, out s, out p);
                    if (err != null) { MessageBox.Show(err, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    Status("İçe aktarıldı: " + s + " ayar, " + p + " oyun profili.");
                    MessageBox.Show(s + " ayar ve " + p + " oyun profili içe aktarıldı.\n\nTüm ayarların etkili olması için CoreTune'u yeniden başlatın.\n" +
                        "Not: Performans ayarları (Windows tweak'leri) dosyaya dahil değildir; onları ‘Hazır Profiller’den tek tıkla uygulayabilirsiniz.",
                        "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show("Okunamadı: " + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        static int FlowRows(IEnumerable<FlatButton> buttons, int w)
        {
            int x = 0, rows = 1;
            foreach (var b in buttons.Where(b => b.Visible))
            {
                if (x > 0 && x + b.Width > w) { rows++; x = 0; }
                x += b.Width + Theme.S(10);
            }
            return rows;
        }

        static void FlowButtons(IEnumerable<FlatButton> buttons, int p, int right, ref int y)
        {
            int x = p;
            foreach (var b in buttons.Where(b => b.Visible))
            {
                if (x > p && x + b.Width > right) { x = p; y += b.Height + Theme.S(8); }
                b.Location = new Point(x, y); x += b.Width + Theme.S(10);
            }
        }

        int HealthHeight(int width)
        {
            int w = width - Theme.S(36);
            return healthCard.HeaderHeight - Theme.S(4) + healthText.MeasureHeight(w) + Theme.S(12) +
                   FlowRows(healthButtons, w) * (bStability.Height + Theme.S(8)) + Theme.S(10);
        }

        void ArrangeHealth()
        {
            int p = healthCard.Pad, w = healthCard.Width - p * 2, y = healthCard.HeaderHeight - Theme.S(4);
            int th = healthText.MeasureHeight(w);
            healthText.SetBounds(p, y, w, th);
            y += th + Theme.S(12);
            FlowButtons(healthButtons, p, healthCard.Width - p, ref y);
        }

        public override void Deactivated() { cpuTimer.Stop(); }

        // ================= CPU Güç & Isı =================

        void RefreshCpuMode()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var m = CpuPower.Current();
                int mn = CpuPower.MinStatePct;
                Ui(() => { cpuMode = m; minState = mn; UpdateCpuButtons(); });
            });
        }

        void UpdateCpuButtons()
        {
            bCpuQuality.Text = cpuMode == CpuPower.Mode.Quality ? "✓ Kaliteli Performans" : "Kaliteli Performans";
            bCpuQuality.AutoWidth();
            bCpuDefault.Tint = cpuMode == CpuPower.Mode.Default ? (Color?)Theme.Good : null;
            bCpuCool.Tint = cpuMode == CpuPower.Mode.Cool ? (Color?)Theme.Good : null;
            bCpuSilent.Tint = cpuMode == CpuPower.Mode.Silent ? (Color?)Theme.Good : null;
            foreach (var b in new[] { bCpuQuality, bCpuDefault, bCpuCool, bCpuSilent }) b.Invalidate();
            cpuCard.PerformLayout();
            RefreshSimple();
        }

        /// <summary>Tepsi menüsünden mod değişince sayfadaki düğmeler de güncellensin.</summary>
        public void CpuModeChangedExternally() { RefreshCpuMode(); }

        void SampleCpu()
        {
            if (cpuBusy || !Visible) return;
            cpuBusy = true;
            var s = HwMonitor.Latest;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<CpuWakers.Item> top;
                try { top = wakers.Sample(4); } catch { top = new List<CpuWakers.Item>(); }
                Ui(() => { cpuBusy = false; ShowCpu(s, top); });
            });
        }

        void ShowCpu(Snapshot s, List<CpuWakers.Item> top)
        {
            string live = "Şu an:";
            if (s != null)
            {
                if (s.CpuMhz > 0) live += "  " + (s.CpuMhz / 1000f).ToString("0.00") + " GHz";
                if (s.CpuPct >= 0) live += "   •   %" + s.CpuPct.ToString("0") + " yük";
                if (s.CpuTemp > 0) live += "   •   " + s.CpuTemp.ToString("0") + " °C";
                if (s.CpuPower > 0) live += "   •   " + s.CpuPower.ToString("0") + " W";
            }
            live += "   •   Mod: " + CpuPower.ModeName(cpuMode) + (CpuPower.GameBoostActive ? " (oyun sırasında askıda)" : "");
            if (IdleTest.Running) live += "   •   Boşta testi: " + (IdleTest.Seconds - IdleTest.Elapsed) / 60 + ":" + ((IdleTest.Seconds - IdleTest.Elapsed) % 60).ToString("00") + " kaldı";
            cpuLive.Text = live;

            var sb = new System.Text.StringBuilder();
            if (top.Count > 0)
                sb.Append("İşlemciyi en çok uyandıranlar: " + string.Join(",  ", top.Select(t => t.Name + " %" + t.Pct.ToString("0.0")).ToArray()) + "\n\n");

            if (minState > 5)
                sb.Append("⚠ Güç planınız ‘En düşük işlemci durumu’nu %" + minState + " tutuyor — bu yüzden frekans boştayken hiç düşmez. " +
                          "Yüksek/Nihai Performans planları bunu yapar; günlük kullanımda ‘Dengeli’ planı seçin.\n");
            if (top.Any(t => t.Name.IndexOf("Ryzen Master", StringComparison.OrdinalIgnoreCase) >= 0 || t.Name.StartsWith("HWiNFO", StringComparison.OrdinalIgnoreCase)))
                sb.Append("⚠ İzleme programları (Ryzen Master, HWiNFO) sensörleri sürekli sorgulayarak çekirdekleri kendileri uyandırır; ölçümü kapalıyken yapın.\n");

            sb.Append("Neden normal: Ryzen 7000 işlemciler en ufak işte (fare hareketi, Discord, tarayıcı) milisaniyeliğine tam turboya (4+ GHz) çıkıp hemen geri iner; " +
                      "izleme programları bu anlık zirveyi gösterir. Zen 4'ün kalın kapağı ve yüksek SoC gücü (EXPO/DDR5) yüzünden boşta 45–55 °C de normaldir. " +
                      "Yine de daha serin/sessiz bir masaüstü istiyorsanız aşağıdaki modları kullanın.");
            cpuDiag.Text = sb.ToString();
            PerformLayout();
        }

        static string CpuModesText()
        {
            return "Hangisini seçmeliyim?\n\n" +
                   "• Kaliteli Performans — OYUN İÇİN BUNU SEÇİN. İşlemci oyunda bekletmeden en yüksek hıza çıkar; görüntü kalitesi değişmez.\n\n" +
                   "• Boşta Serin — Masaüstünde daha serin ve sessiz. Ama işlemci ani yüklerde turboya geç çıkar: " +
                   "CS2 gibi hızlı oyunlarda FPS belirgin düşebilir. Oyun oynarken kullanmayın.\n\n" +
                   "• Sessiz (Turbo Kapalı) — İşlemci taban hızında kalır. Çok serin ve sessiz, ama oyunlarda %10–20 ve daha fazla performans kaybı. " +
                   "Gece / ofis / film için.\n\n" +
                   "• Windows Varsayılanı — Yedeklenen orijinal değerler geri yazılır.\n\n" +
                   "Not: Modlar yalnızca etkin güç planına uygulanır. Başka plana geçerseniz modu yeniden seçin. " +
                   "Orijinal değerler ilk değişiklikte yedeklenir.";
        }

        public static string QualityText()
        {
            return "Kaliteli Performans — görüntüyü bozmadan, tek tıkla en yüksek performans.\n\n" +
                   "1) Önce CoreTune'un daha önce yaptığı her şey sıfırlanır (serin/sessiz modlar dahil).\n\n" +
                   "2) Sonra şunlar açılır:\n" +
                   "• İşlemci: Oyunda bekletmeden en yüksek hıza çıkar. (Teknik: turbo ‘Agresif’, EPP %0)\n" +
                   "• Güç planı: Yüksek Performans — Windows enerji tasarrufu için işlemciyi yavaşlatmaz.\n" +
                   "• Oyun ayarları: Windows oyuna öncelik verir, arka planda video kaydı ve gereksiz işler durur, " +
                   "fare 1:1 olur, internet paketleri bekletilmeden gönderilir.\n\n" +
                   "Değişmeyenler: oyun grafikleri, çözünürlük, Windows'un görünümü.\n" +
                   "Bedeli: bilgisayar boştayken biraz daha sıcak ve biraz daha fazla elektrik harcar.\n" +
                   "Geri almak için: ‘Her Şeyi Sıfırla’.";
        }

        void ApplyQualityPerformance()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (MessageBox.Show(QualityText() + "\n\nDevam edilsin mi?", "Kaliteli Performans", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            if (!BeginOp()) return;
            Status("Kaliteli Performans uygulanıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string res, err = null;
                try { res = Optimizer.ApplyQualityPerformance(); } catch (Exception ex) { res = null; err = ex.Message; }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    Status(err == null ? "Kaliteli Performans açık: " + res : "Kaliteli Performans uygulanamadı: " + err);
                    if (err == null)
                        MessageBox.Show("Kaliteli Performans açıldı.\n\n• " + res + "\n\n⟳ HAGS ve Nagle ayarlarının tam etkili olması için bilgisayarı bir kez yeniden başlatın.",
                            "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        void SetCpuMode(CpuPower.Mode m)
        {
            if (m == cpuMode) return;
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (m != CpuPower.Mode.Default &&
                MessageBox.Show(CpuPower.ModeName(m) + " modu etkin güç planına uygulanacak.\n\n" + CpuModesText() + "\n\nDevam edilsin mi?",
                    "CPU Modu", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            foreach (var b in new[] { bCpuDefault, bCpuCool, bCpuSilent }) b.Enabled = false;
            Status("CPU modu uygulanıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                try { CpuPower.Apply(m); } catch (Exception ex) { err = ex.Message; }
                var cur = CpuPower.Current();
                int mn = CpuPower.MinStatePct;
                Ui(() =>
                {
                    foreach (var b in new[] { bCpuDefault, bCpuCool, bCpuSilent }) b.Enabled = true;
                    cpuMode = cur; minState = mn;
                    UpdateCpuButtons();
                    Status(err == null ? "CPU modu: " + CpuPower.ModeName(cur) : "CPU modu uygulanamadı: " + err);
                });
            });
        }

        int CpuHeight(int width)
        {
            int w = width - Theme.S(36);
            return cpuCard.HeaderHeight - Theme.S(4) + Theme.S(24) + Theme.S(8) + cpuDiag.MeasureHeight(w) + Theme.S(12) +
                   FlowRows(cpuButtons, w) * (bCpuDefault.Height + Theme.S(8)) + Theme.S(10);
        }

        void ArrangeCpu()
        {
            int p = cpuCard.Pad, w = cpuCard.Width - p * 2, y = cpuCard.HeaderHeight - Theme.S(4);
            cpuLive.SetBounds(p, y, w, Theme.S(24));
            y += Theme.S(24) + Theme.S(8);
            int dh = cpuDiag.MeasureHeight(w);
            cpuDiag.SetBounds(p, y, w, dh);
            y += dh + Theme.S(12);
            FlowButtons(cpuButtons, p, cpuCard.Width - p, ref y);
        }

        void ShowPowerInfo(bool offer)
        {
            using (var d = new PowerInfoDialog(offer))
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                string n = PowerPlans.EnableUltimate();
                if (n != null) Status("Güç planı etkinleştirildi: " + n);
                else MessageBox.Show("Nihai Performans planı oluşturulamadı. Bazı dizüstü bilgisayarlar (Modern Standby) bu planı desteklemez.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                LoadPlans();
            }
        }

        /// <summary>Güç planı listesi artık Performans Modları kartının içindeki seçicide; durumla birlikte yenilenir.</summary>
        void LoadPlans() { RefreshSimple(); }

        int PowerHeight(int width)
        {
            int w = width - Theme.S(36), gap = Theme.S(10), bw = Theme.S(230);
            int perRow = Math.Max(1, (w + gap) / (bw + gap));
            int rows = Math.Max(1, (plans.Count + perRow - 1) / perRow);
            return Theme.S(46) + rows * (Theme.S(62) + gap) + Theme.S(6) + Theme.S(36) + Theme.S(18);
        }

        void ArrangePower()
        {
            int p = powerCard.Pad, w = powerCard.Width - p * 2, gap = Theme.S(10), bw = Theme.S(230);
            int perRow = Math.Max(1, (w + gap) / (bw + gap));
            bw = (w - gap * (perRow - 1)) / perRow;
            int x = p, y = powerCard.HeaderHeight - Theme.S(4), col = 0;
            foreach (var b in plans)
            {
                b.SetBounds(x, y, bw, Theme.S(62));
                col++; x += bw + gap;
                if (col >= perRow) { col = 0; x = p; y += Theme.S(62) + gap; }
            }
            if (col != 0) y += Theme.S(62) + gap;
            y += Theme.S(6);
            x = p;
            foreach (var b in new[] { bUltimate, bPowerInfo, bPowerCpl }) { if (!b.Visible) continue; b.Location = new Point(x, y); x += b.Width + Theme.S(10); }
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int sh = SimpleHeight(W);
            Place(simpleCard, x, y, W, sh);
            y += sh + Gap;
            // Sıra: 1) Performans Modları (güç planı dahil)  2) İşlemci (canlı)  3) Tek tek ayarlar  4) Gereksiz hizmetler  5) Sağlık
            int ch = CpuHeight(W);
            Place(cpuCard, x, y, W, ch);
            y += ch + Gap;
            if (W > Theme.S(1100))
            {
                int cw = (W - Gap) / 2;
                Place(gameCard, x, y, cw, gameCard.PreferredHeight);
                Place(sysCard, x + cw + Gap, y, cw, sysCard.PreferredHeight);
                y += Math.Max(gameCard.PreferredHeight, sysCard.PreferredHeight) + Gap;
            }
            else
            {
                Place(gameCard, x, y, W, gameCard.PreferredHeight);
                y += gameCard.PreferredHeight + Gap;
                Place(sysCard, x, y, W, sysCard.PreferredHeight);
                y += sysCard.PreferredHeight + Gap;
            }
            Place(svcCard, x, y, W, svcCard.PreferredHeight);
            y += svcCard.PreferredHeight + Gap;
            int hh = HealthHeight(W);
            Place(healthCard, x, y, W, hh);
            y += hh;
            return y;
        }

        static bool? hasBattery;
        static bool HasBattery()
        {
            if (hasBattery.HasValue) return hasBattery.Value;
            bool b = false;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT BatteryStatus FROM Win32_Battery"))
                using (var r = s.Get()) b = r.Count > 0;
            }
            catch { b = SystemInformation.PowerStatus.BatteryChargeStatus != BatteryChargeStatus.NoSystemBattery; }
            hasBattery = b;
            return b;
        }

        static List<Tweak> PresetTweaks(Catalog.Preset pr)
        {
            return pr.Ids.Select(id => TweakEngine.All.FirstOrDefault(t => t.Id == id)).Where(t => t != null && t.Available).ToList();
        }

        public static bool PresetOn(Catalog.Preset pr)
        {
            var ts = PresetTweaks(pr);
            return ts.Count > 0 && ts.All(t => t.IsApplied());
        }

        /// <summary>Profil kutucuğu anahtar gibi çalışır: kapalıysa açar, açıksa kapatır.</summary>
        void TogglePreset(Catalog.Preset pr)
        {
            if (PresetOn(pr)) RevertPreset(pr); else ApplyPreset(pr);
        }

        /// <summary>
        /// Profili kapatır: yalnızca bu profilin EK ayarları geri alınır; ‘Kaliteli Performans’ın ayarları korunur.
        /// </summary>
        void RevertPreset(Catalog.Preset pr)
        {
            var keep = new HashSet<string>(Catalog.Presets().First(p => p.Id == "quality").Ids);
            var list = PresetTweaks(pr).Where(t => !keep.Contains(t.Id) && t.IsApplied()).ToList();
            bool planBack = pr.Power == 2;
            string msg = pr.Title + " kapatılacak.\n\n" +
                (list.Count > 0 ? "Geri alınacak ayarlar:\n• " + string.Join("\n• ", list.Select(t => t.Title).ToArray()) + "\n\n" : "") +
                (planBack ? "Güç planı: Yüksek Performans'a dönülür.\n\n" : "") +
                "Kaliteli Performans ayarları (oyun önceliği, Oyun Modu, HAGS…) korunur.\nHepsini kapatmak için üstteki ‘Her Şeyi Sıfırla’yı kullanın.\n\nDevam edilsin mi?";
            if (MessageBox.Show(msg, "Profili Kapat", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            if (!BeginOp()) return;
            Status(pr.Title + " kapatılıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int ok = 0;
                foreach (var t in list) { try { TweakEngine.Revert(t); ok++; } catch { } }
                if (planBack)
                {
                    try
                    {
                        if (PowerPlans.List().Any(p => p.Guid == PowerPlans.High)) PowerPlans.SetActive(PowerPlans.High);
                        else PowerPlans.SetActive(PowerPlans.Balanced);
                    }
                    catch { }
                }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    Status(pr.Title + " kapatıldı: " + ok + " ayar geri alındı.");
                });
            });
        }

        void ApplyPreset(Catalog.Preset pr)
        {
            bool restore;
            using (var d = new PresetDialog(pr))
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                restore = d.CreateRestorePoint;
            }
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            var list = pr.Ids.Select(id => TweakEngine.All.FirstOrDefault(t => t.Id == id)).Where(t => t != null && t.Available && !t.IsApplied()).ToList();
            if (!BeginOp()) return;
            Status(restore ? "Geri yükleme noktası oluşturuluyor…" : "Profil uygulanıyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string rpErr = restore ? RestorePoint.Create() : null;
                int ok = 0;
                foreach (var t in list) { try { TweakEngine.Apply(t); ok++; } catch { } }
                string plan = null;
                if (pr.Power == 2) plan = PowerPlans.EnableUltimate();
                else if (pr.Power == 1) { PowerPlans.SetActive(PowerPlans.High); plan = "Yüksek Performans"; }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    bool restart = list.Any(t => t.Restart);
                    string msg = pr.Title + " uygulandı.\n\n• " + ok + " ayar değiştirildi" + (list.Count == 0 ? " (hepsi zaten uygulanmıştı)" : "") +
                                 (plan != null ? "\n• Güç planı: " + plan : "") +
                                 (restore ? (rpErr == null ? "\n• Geri yükleme noktası oluşturuldu" : "\n• Geri yükleme noktası oluşturulamadı (" + rpErr + ")") : "") +
                                 (restart ? "\n\n⟳ Bazı ayarların tam etkili olması için bilgisayarı yeniden başlatın." : "");
                    Status(pr.Title + " uygulandı: " + ok + " ayar.");
                    MessageBox.Show(msg, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        void RevertAll()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            int count = TweakEngine.All.Count(t => TweakEngine.HasBackup(t));
            if (MessageBox.Show("CoreTune'un yaptığı HER ŞEY sıfırlanacak:\n\n• CoreTune'un değiştirdiği " + count + " ayar orijinal değerine döner\n" +
                "• Tüm güç planlarındaki CPU modu (Boşta Serin / Sessiz / Kaliteli Performans) Windows varsayılanına döner\n" +
                "• Güç planı: Dengeli\n\nDevam edilsin mi?",
                "Tümünü Geri Al", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            if (!BeginOp()) return;
            Status("Her şey sıfırlanıyor…");
            // powercfg çağrıları saniyeler sürebilir; pencere donmasın diye arka planda çalışır.
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = null;
                try { Optimizer.ResetAll(); } catch (Exception ex) { err = ex.Message; }
                Ui(() =>
                {
                    EndOp();
                    Activated();
                    Status(err == null ? "Her şey sıfırlandı: ayarlar, CPU modu ve güç planı (Dengeli)." : "Sıfırlama tamamlanamadı: " + err);
                });
            });
        }

        // Ayar değiştiren uzun işlemler (Kaliteli Performans, profil uygula / kapat, sıfırla) aynı anda çalışmaz.
        int opBusy;

        bool BeginOp()
        {
            if (Interlocked.CompareExchange(ref opBusy, 1, 0) != 0)
            {
                MessageBox.Show("Başka bir işlem sürüyor. Bitmesini bekleyin.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            SetOpButtons(false);
            return true;
        }

        void EndOp()
        {
            SetOpButtons(true);
            Interlocked.Exchange(ref opBusy, 0);
        }

        void SetOpButtons(bool on)
        {
            bCpuQuality.Enabled = bSimpleQuality.Enabled = bSimpleReset.Enabled = on;
            foreach (var t in tiles) t.Enabled = on;
            foreach (var r in modeRows) r.Toggle.Enabled = on;
            plansCombo.Enabled = on;
        }

        void CreateRestorePointUi()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Geri yükleme noktası için yönetici izni gerekir.", "CoreTune"); return; }
            bRestore.Enabled = false;
            bRestore.Text = "Oluşturuluyor…";
            Status("Sistem geri yükleme noktası oluşturuluyor (bu işlem 1 dakika sürebilir)…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = RestorePoint.Create();
                Ui(() =>
                {
                    bRestore.Enabled = true;
                    bRestore.Text = "Geri Yükleme Noktası Oluştur";
                    if (err == null)
                    {
                        Status("Geri yükleme noktası oluşturuldu.");
                        MessageBox.Show("Geri yükleme noktası başarıyla oluşturuldu.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else if (MessageBox.Show("Geri yükleme noktası oluşturulamadı (" + err + ").\n\nBüyük olasılıkla C: sürücüsü için Sistem Koruması kapalı. Sistem Koruması ayarları açılsın mı?",
                            "CoreTune", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        Shell.Open("SystemPropertiesProtection.exe");
                });
            });
        }
    }

    public static class RestorePoint
    {
        /// <summary>Sistem geri yükleme noktası oluşturur; hata yoksa null.</summary>
        public static string Create()
        {
            try
            {
                TweakEngine.Write(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
                var scope = new ManagementScope(@"\\localhost\root\default");
                using (var cls = new ManagementClass(scope, new ManagementPath("SystemRestore"), null))
                {
                    var inp = cls.GetMethodParameters("CreateRestorePoint");
                    inp["Description"] = "CoreTune - " + DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                    inp["RestorePointType"] = 12;
                    inp["EventType"] = 100;
                    var o = cls.InvokeMethod("CreateRestorePoint", inp, null);
                    uint rv = Convert.ToUInt32(o["ReturnValue"]);
                    return rv == 0 ? null : "Hata kodu " + rv;
                }
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    /// <summary>Performans Modları kartında bir satır: renkli işaret, başlık, rozet, açıklama, güç planı satırı ve açma/kapama anahtarı.</summary>
    public class PerfModeRow : Control
    {
        public readonly PerfMode Mode;
        public readonly string Title, Badge, Desc, Plan;
        public readonly Color Accent;
        public readonly ToggleSwitch Toggle;
        public bool First;
        bool on;

        public PerfModeRow(PerfMode mode, string title, string badge, Color accent, string desc, string plan)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Mode = mode; Title = title; Badge = badge; Accent = accent; Desc = desc; Plan = plan;
            BackColor = Theme.Card;
            Height = Theme.S(74);
            Toggle = new ToggleSwitch { BackColor = Theme.Card };
            Controls.Add(Toggle);
        }

        /// <summary>Gerçek duruma göre anahtarı ayarlar (olay tetiklemez).</summary>
        public void SetOn(bool v)
        {
            on = v;
            Toggle.Checked = v;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Toggle != null) Toggle.Location = new Point(Width - Toggle.Width - Theme.S(18), (Height - Toggle.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18);
            if (on)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.FillRound(g, new RectangleF(Theme.S(6), Theme.S(3), Width - Theme.S(12), Height - Theme.S(6)), Theme.Sf(8), Gfx.Mix(Accent, Theme.Card, 0.88f));
                g.SmoothingMode = SmoothingMode.None;
            }
            else if (!First) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, pad, 0, Width - pad, 0);
            // sol renk çubuğu
            using (var b = new SolidBrush(on ? Accent : Gfx.Mix(Accent, Theme.Card, 0.6f))) g.FillRectangle(b, pad - Theme.S(8), Theme.S(14), Theme.S(3), Height - Theme.S(28));
            int textW = Width - pad * 2 - Toggle.Width - Theme.S(20);
            var tsz = TextRenderer.MeasureText(Title, Theme.BodyBold);
            TextRenderer.DrawText(g, Title, Theme.BodyBold, new Rectangle(pad, Theme.S(9), textW, Theme.S(22)), on ? Accent : Theme.Text, Gfx.L);
            int px = pad + Math.Min(tsz.Width, textW) + Theme.S(6);
            if (!string.IsNullOrEmpty(Badge)) { Gfx.Pill(g, Badge, Accent, px, Theme.S(11)); px += Gfx.PillWidth(Badge) + Theme.S(6); }
            if (on) Gfx.Pill(g, "AÇIK", Theme.Good, px, Theme.S(11));
            TextRenderer.DrawText(g, Desc, Theme.Small, new Rectangle(pad, Theme.S(31), textW, Theme.S(20)), Theme.TextDim, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, Plan, Theme.Small, new Rectangle(pad, Theme.S(50), textW, Theme.S(18)), on ? Accent : Theme.TextFaint, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Hazır profil kutucuğu.</summary>
    public class PresetTile : Control
    {
        readonly Catalog.Preset p;
        bool hover;

        public PresetTile(Catalog.Preset preset)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            p = preset;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, Theme.Sf(10), hover && Enabled ? Theme.Hover : Theme.Elevated);
            using (var path = Gfx.Round(r, Theme.Sf(10))) using (var pen = new Pen(hover ? p.Accent : Theme.Border, hover ? Theme.Sf(1.5f) : 1f)) g.DrawPath(pen, path);
            int pad = Theme.S(14);
            var tweaks = p.Ids.Select(id => TweakEngine.All.FirstOrDefault(t => t.Id == id)).Where(t => t != null && t.Available).ToList();
            int done = tweaks.Count(t => t.IsApplied());
            bool on = tweaks.Count > 0 && done == tweaks.Count;

            // Anahtar (switch): sağ üstte
            int sw = Theme.S(40), sh = Theme.S(22);
            var track = new RectangleF(Width - pad - sw, Theme.S(13), sw, sh);
            Gfx.FillRound(g, track, sh / 2f, on ? p.Accent : Theme.Track);
            float kd = sh - Theme.Sf(6);
            float kx = on ? track.Right - kd - Theme.Sf(3) : track.X + Theme.Sf(3);
            using (var kb = new SolidBrush(on ? Color.White : Theme.TextDim)) g.FillEllipse(kb, kx, track.Y + Theme.Sf(3), kd, kd);
            g.SmoothingMode = SmoothingMode.None;

            int textW = Width - pad * 2 - Theme.S(34) - sw - Theme.S(8);
            TextRenderer.DrawText(g, p.Glyph, Theme.IconFont, new Rectangle(pad, Theme.S(12), Theme.S(26), Theme.S(26)), p.Accent, Gfx.C);
            TextRenderer.DrawText(g, p.Title, Theme.BodyBold, new Rectangle(pad + Theme.S(34), Theme.S(10), textW, Theme.S(20)), Theme.Text, Gfx.L);
            TextRenderer.DrawText(g, p.Subtitle, Theme.Small, new Rectangle(pad + Theme.S(34), Theme.S(29), textW, Theme.S(16)), p.Accent, Gfx.L);
            TextRenderer.DrawText(g, p.Summary, Theme.Small, new Rectangle(pad, Theme.S(54), Width - pad * 2, Theme.S(64)), Theme.TextDim,
                TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            string foot = on ? "AÇIK  •  kapatmak için tıklayın" : "KAPALI  •  açmak için tıklayın (" + done + " / " + tweaks.Count + " ayar açık)";
            TextRenderer.DrawText(g, foot, Theme.Small, new Rectangle(pad, Height - Theme.S(26), Width - pad * 2, Theme.S(18)), on ? Theme.Good : Theme.TextDim, Gfx.L);
        }
    }
}
