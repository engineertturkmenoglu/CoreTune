using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>
    /// DLSS 5 Modu sekmesi: DLSS 5'i desteklemeyen oyunlara DLSS5-Feeder'ın resmî kurulum betiğiyle
    /// ReShade + DLSS 5 neural rendering kurar, hile korumalı oyunları engeller ve tek tıkla geri alır.
    /// </summary>
    public class DlssModPage : PageBase
    {
        public override string PageTitle { get { return "DLSS 5 Modu"; } }
        public override string PageSubtitle { get { return "DLSS 5'i desteklemeyen oyunlarda DLSS 5 neural rendering — tek tıkla kur, tek tıkla geri al"; } }

        class Row
        {
            public string Name = "", Source = "", Exe = "";
            public string AntiCheat, Foreign;
            public Dlss5Mod.Record Record;
            public bool HasNativeDlss;
            public Dlss5Mod.NrCheck Nr;
        }

        Card infoCard, listCard, nrCard;
        // Neural Rendering ayarları
        ToggleSwitch tEnabled, tAutoMask;
        ComboBox cbStyle, cbPasses;
        TrackBar trIntensity, trStructure, trTone, trSkin;
        TextBlock lEnabled, lAutoMask, lStyle, lPasses, lIntensity, lStructure, lTone, lSkin, vIntensity, vStructure, vTone, vSkin, nrNote;
        FlatButton bSave, bDefaults, bIni;
        string nrIni;
        Dlss5Mod.NrSettings nr;
        bool nrLoading;
        TextBlock info, gpuLine, hint;
        FlatButton bInstall, bRemove, bPick, bLog, bRefresh, bProject, bHelper;
        ListView lv;
        List<Row> rows = new List<Row>();
        readonly List<string> manual = new List<string>();
        bool loaded, busy;
        Dlss.GpuSupport gpu;

        public DlssModPage()
        {
            // ---- Bilgi / uyarı ----
            infoCard = new Card { Title = "Nasıl çalışır?", Subtitle = "DLSS5-Feeder " + Dlss5Mod.FeederVersion + " (MIT, açık kaynak)" };
            info = new TextBlock(
                "Seçtiğiniz oyunun klasörüne ReShade, DLSS5-Feeder ve OptiScaler DLSS-NR kurulur. Feeder, oyunun görüntüsü, derinlik bilgisi ve " +
                "hareket vektörlerinden bir DLSS çağrısı üretir; OptiScaler bu çağrıya DLSS 5 neural rendering uygular. Kurduktan sonra aşağıdaki " +
                "\"Neural Rendering Ayarları\"ndan açıp kapatabilir, stili (Standart / Doğal / Sinematik) ve gücünü seçebilirsiniz. Oyun içinde: " +
                "Alt+C → DLSS 5 Feeder menüsü, Insert → OptiScaler menüsü, Home → ReShade.\n\n" +
                "Kurulumu DLSS5-Feeder projesinin resmî betiği yapar. CoreTune bu betiği sabit bir sürümde ve SHA-256 parmak iziyle doğrulayarak çalıştırır. " +
                "Değişiklikler yalnızca oyun klasöründe olur (sistem geneline hiçbir şey yazılmaz). Kurulumdan önce klasörün dosya listesi ve yedeği alınır; " +
                "\"Kaldır\" eklenen her dosyayı siler, değişeni geri yükler.") { Font = Theme.Small };
            gpuLine = new TextBlock("Ekran kartı okunuyor…") { Font = Theme.BodyBold };
            hint = new TextBlock(
                "⚠ Çok oyunculu ve hile korumalı oyunlarda (EasyAntiCheat, BattlEye, Vanguard, VAC, FACEIT…) KULLANMAYIN — oyuna DLL eklemek hesabınızın " +
                "yasaklanmasına yol açabilir. CoreTune bilinen hile korumalarını algılayıp kurulumu engeller, ama her oyunu tanıyamaz; sorumluluk sizdedir. " +
                "Vulkan oyunları sistem genelinde bir ReShade katmanı gerektirdiği için desteklenmez.") { Font = Theme.Small, Color = Theme.Warn };
            bProject = new FlatButton("Proje Sayfası (GitHub)", false, "");
            bProject.Click += (s, e) => Shell.Open(Dlss5Mod.ProjectUrl);
            infoCard.Controls.AddRange(new Control[] { gpuLine, info, hint, bProject });
            infoCard.Arrange = () =>
            {
                int p = infoCard.Pad, w = infoCard.Width - p * 2, y = infoCard.HeaderHeight - Theme.S(4);
                int h1 = gpuLine.MeasureHeight(w); gpuLine.SetBounds(p, y, w, h1); y += h1 + Theme.S(8);
                int h2 = info.MeasureHeight(w); info.SetBounds(p, y, w, h2); y += h2 + Theme.S(8);
                int h3 = hint.MeasureHeight(w); hint.SetBounds(p, y, w, h3); y += h3 + Theme.S(10);
                bProject.Location = new Point(p, y);
            };
            Controls.Add(infoCard);

            // ---- Oyun listesi ----
            listCard = new Card { Title = "Oyunlar", Subtitle = "taranıyor…" };
            lv = new DarkListView
            {
                View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
                BorderStyle = BorderStyle.None, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Theme.Body,
                OwnerDraw = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            lv.Columns.Add("Oyun", 260);
            lv.Columns.Add("Kaynak", 80);
            lv.Columns.Add("DLSS 5 Modu", 260);
            lv.Columns.Add("Klasör", 300);
            lv.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Theme.Elevated)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.BodyBold, new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), Theme.TextDim, Gfx.L);
            };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += (s, e) =>
            {
                using (var b = new SolidBrush(e.Item.Selected ? Color.FromArgb(0, 70, 95) : (e.ItemIndex % 2 == 0 ? Theme.Card : Color.FromArgb(26, 30, 41))))
                    e.Graphics.FillRectangle(b, e.Bounds);
                var r = e.Item.Tag as Row;
                Color c = Theme.Text;
                if (e.ColumnIndex == 2 && r != null)
                    c = r.Record != null ? (r.Nr != null && (r.Nr.State == Dlss5Mod.NrState.NotActive || r.Nr.State == Dlss5Mod.NrState.EffectOff) ? Theme.Warn : Theme.Good) : r.AntiCheat != null ? Theme.Bad : r.Foreign != null ? Theme.Warn : Theme.TextFaint;
                else if (e.ColumnIndex >= 1) c = Theme.TextDim;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, e.ColumnIndex == 0 ? Theme.BodyBold : Theme.Body,
                    new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), c, Gfx.L);
            };
            lv.SelectedIndexChanged += (s, e) => { UpdateButtons(); if (nrCard != null) LoadNr(Selected); };
            lv.HandleCreated += (s, e) => Native.DarkScroll(lv);
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, Theme.S(30)) };

            bInstall = new FlatButton("DLSS 5 Kur", true, "");
            bInstall.Click += (s, e) => Install();
            bRemove = new FlatButton("Kaldır", false, "") { Tint = Theme.Warn };
            bRemove.Click += (s, e) => Remove();
            bPick = new FlatButton("Exe Seç…", false, "");
            bPick.Click += (s, e) => PickExe();
            bLog = new FlatButton("Kurulum Kaydı", false, "");
            bLog.Click += (s, e) => { var r = Selected; if (r != null && r.Record != null && File.Exists(r.Record.Log)) Shell.Open("notepad.exe", "\"" + r.Record.Log + "\""); };
            bRefresh = new FlatButton("Yenile", false, "");
            bRefresh.Click += (s, e) => Reload(true);
            bHelper = new FlatButton("Yardımcı Modda Yeniden Kur", false, "") { Tint = Theme.Accent2, Visible = false };
            bHelper.Click += (s, e) => ReinstallHelper();
            listCard.Controls.AddRange(new Control[] { bInstall, bRemove, bHelper, bPick, bLog, bRefresh, lv });
            listCard.Arrange = () =>
            {
                int p = listCard.Pad, y = listCard.HeaderHeight - Theme.S(4), w = listCard.Width - p * 2, x = p;
                foreach (var b in new[] { bInstall, bRemove, bHelper, bPick, bLog, bRefresh }) { if (!b.Visible) continue; b.Location = new Point(x, y); x += b.Width + Theme.S(10); }
                y += bInstall.Height + Theme.S(12);
                lv.SetBounds(p, y, w, listCard.Height - y - Theme.S(16));
                if (lv.Columns.Count == 4)
                {
                    lv.Columns[1].Width = Theme.S(80);
                    lv.Columns[2].Width = Theme.S(280);
                    int rest = lv.ClientSize.Width - lv.Columns[1].Width - lv.Columns[2].Width;
                    lv.Columns[0].Width = Math.Max(Theme.S(180), rest * 45 / 100);
                    lv.Columns[3].Width = Math.Max(Theme.S(160), rest - lv.Columns[0].Width);
                }
            };
            Controls.Add(listCard);
            BuildNrCard();
            UpdateButtons();
        }

        // ---------- Neural Rendering ayar kartı ----------
        static TextBlock Lbl(string t, Font f) { return new TextBlock(t) { Font = f, Wrap = false, Color = Theme.Text }; }

        TrackBar Track(int min, int max)
        {
            var t = new TrackBar { Minimum = min, Maximum = max, TickStyle = TickStyle.None, SmallChange = 5, LargeChange = 25, AutoSize = false, BackColor = Theme.Card };
            t.ValueChanged += (s, e) => NrChanged(t);
            return t;
        }

        void BuildNrCard()
        {
            nrCard = new Card { Title = "Neural Rendering Ayarları", Subtitle = "listeden kurulu bir oyun seçin" };
            lEnabled = Lbl("Neural Rendering", Theme.BodyBold);
            tEnabled = new ToggleSwitch(); tEnabled.CheckedChanged += (s, e) => NrChanged(tEnabled);
            lStyle = Lbl("Stil", Theme.BodyBold);
            cbStyle = DarkInput.Combo(false); cbStyle.Items.AddRange(Dlss5Mod.StyleNames); cbStyle.SelectedIndexChanged += (s, e) => NrChanged(cbStyle);
            lPasses = Lbl("Model geçişleri", Theme.BodyBold);
            cbPasses = DarkInput.Combo(false); cbPasses.Items.AddRange(new object[] { "1 (normal)", "2 (2× maliyet)", "3 (3× maliyet)" }); cbPasses.SelectedIndexChanged += (s, e) => NrChanged(cbPasses);
            lIntensity = Lbl("Yoğunluk", Theme.Body); trIntensity = Track(0, 200); vIntensity = Lbl("", Theme.BodyBold);
            lStructure = Lbl("Yerel yapı (detay)", Theme.Body); trStructure = Track(0, 200); vStructure = Lbl("", Theme.BodyBold);
            lTone = Lbl("Yerel ton (ışık / kontrast)", Theme.Body); trTone = Track(0, 200); vTone = Lbl("", Theme.BodyBold);
            lSkin = Lbl("Cilt yapısı", Theme.Body); trSkin = Track(-100, 200); vSkin = Lbl("", Theme.BodyBold);
            lAutoMask = Lbl("Otomatik cilt maskesi", Theme.Body);
            tAutoMask = new ToggleSwitch(); tAutoMask.CheckedChanged += (s, e) => NrChanged(tAutoMask);
            nrNote = new TextBlock(
                "Değişiklikler oyunun bir sonraki açılışında geçerli olur. Oyun açıkken aynı ayarlar Alt+C (DLSS 5 Feeder) veya Insert (OptiScaler) " +
                "menüsünden anlık değiştirilebilir. Yoğunluk 0 = orijinal görüntü, 1 = modelin görüntüsü, 1'in üstü daha da güçlendirir. " +
                "Cilt yapısı -1 = modelin kendi varsayılanı.") { Font = Theme.Small };
            bSave = new FlatButton("Kaydet", true, ""); bSave.Click += (s, e) => SaveNr();
            bDefaults = new FlatButton("Varsayılana Dön", false, ""); bDefaults.Click += (s, e) => { nr = new Dlss5Mod.NrSettings { Enabled = true }; ShowNr(); NrDirty(true); };
            bIni = new FlatButton("OptiScaler.ini", false, ""); bIni.Click += (s, e) => { if (nrIni != null) Shell.Open("notepad.exe", "\"" + nrIni + "\""); };

            nrCard.Controls.AddRange(new Control[] { lEnabled, tEnabled, lStyle, cbStyle, lPasses, cbPasses, lIntensity, trIntensity, vIntensity, lStructure, trStructure, vStructure,
                lTone, trTone, vTone, lSkin, trSkin, vSkin, lAutoMask, tAutoMask, nrNote, bSave, bDefaults, bIni });
            nrCard.Arrange = () =>
            {
                int p = nrCard.Pad, w = nrCard.Width - p * 2, y = nrCard.HeaderHeight - Theme.S(4);
                int lw = Theme.S(200), rh = Theme.S(34), vw = Theme.S(56);
                Action<Control, Control, Control> row = (l, c, v) =>
                {
                    l.SetBounds(p, y, lw, rh);
                    if (c is ToggleSwitch) c.Location = new Point(p + lw, y + (rh - c.Height) / 2);
                    else if (c is ComboBox) { c.SetBounds(p + lw, y + (rh - c.Height) / 2, Theme.S(220), c.Height); }
                    else c.SetBounds(p + lw - Theme.S(6), y + Theme.S(4), Math.Min(Theme.S(420), w - lw - vw), Theme.S(28));
                    if (v != null) v.SetBounds(c.Right + Theme.S(8), y, vw, rh);
                    y += rh + Theme.S(4);
                };
                row(lEnabled, tEnabled, null);
                row(lStyle, cbStyle, null);
                row(lIntensity, trIntensity, vIntensity);
                row(lStructure, trStructure, vStructure);
                row(lTone, trTone, vTone);
                row(lSkin, trSkin, vSkin);
                row(lAutoMask, tAutoMask, null);
                row(lPasses, cbPasses, null);
                y += Theme.S(4);
                int nh = nrNote.MeasureHeight(w); nrNote.SetBounds(p, y, w, nh); y += nh + Theme.S(10);
                bSave.Location = new Point(p, y); bDefaults.Location = new Point(bSave.Right + Theme.S(10), y); bIni.Location = new Point(bDefaults.Right + Theme.S(10), y);
            };
            Controls.Add(nrCard);
            LoadNr(null);
        }

        int NrCardHeight(int w)
        {
            return nrCard.HeaderHeight - Theme.S(4) + 8 * (Theme.S(34) + Theme.S(4)) + Theme.S(4) + nrNote.MeasureHeight(Math.Max(100, w - nrCard.Pad * 2)) + Theme.S(10) + bSave.Height + Theme.S(18);
        }

        /// <summary>Seçili oyunun OptiScaler.ini'sini okur ve kartı doldurur.</summary>
        void LoadNr(Row r)
        {
            nrIni = r != null ? Dlss5Mod.FindOptiIni(r.Exe) : null;
            nr = null;
            if (nrIni != null) { try { nr = Dlss5Mod.ReadNr(nrIni); } catch (Exception ex) { Status("OptiScaler.ini okunamadı: " + ex.Message); nrIni = null; } }
            bool on = nr != null;
            foreach (Control c in nrCard.Controls) if (!(c is TextBlock)) c.Enabled = on;
            bIni.Enabled = on;
            if (r == null) nrCard.Subtitle = "listeden kurulu bir oyun seçin";
            else if (!on) nrCard.Subtitle = r.Name + " — OptiScaler DLSS-NR kurulu değil" + (r.Record != null ? " (eski RenoDX kurulumu: kaldırıp yeniden kurun)" : "");
            else nrCard.Subtitle = r.Name;
            if (nr == null) nr = new Dlss5Mod.NrSettings();
            ShowNr();
            NrDirty(false);
            nrCard.Invalidate();
        }

        static int ToTrack(double? v, double def) { return (int)Math.Round((v ?? def) * 100); }

        void ShowNr()
        {
            nrLoading = true;
            try
            {
                tEnabled.Checked = nr.Enabled ?? false;
                cbStyle.SelectedIndex = Math.Max(0, Math.Min(2, nr.Style ?? 0));
                cbPasses.SelectedIndex = Math.Max(0, Math.Min(2, (nr.Passes ?? 1) - 1));
                trIntensity.Value = Clamp(trIntensity, ToTrack(nr.Intensity, 1));
                trStructure.Value = Clamp(trStructure, ToTrack(nr.LocalStructure, 1));
                trTone.Value = Clamp(trTone, ToTrack(nr.LocalTone, 1));
                trSkin.Value = Clamp(trSkin, ToTrack(nr.SkinStructure, -1));
                tAutoMask.Checked = nr.AutoMask ?? true;
                ShowValues();
            }
            finally { nrLoading = false; }
            tEnabled.Invalidate(); tAutoMask.Invalidate();
        }

        static int Clamp(TrackBar t, int v) { return Math.Max(t.Minimum, Math.Min(t.Maximum, v)); }

        void ShowValues()
        {
            Func<double?, int, string> f = (v, tv) => v.HasValue ? (tv / 100.0).ToString("0.00") : "oto";
            vIntensity.Text = f(nr.Intensity, trIntensity.Value);
            vStructure.Text = f(nr.LocalStructure, trStructure.Value);
            vTone.Text = f(nr.LocalTone, trTone.Value);
            vSkin.Text = nr.SkinStructure.HasValue ? (trSkin.Value / 100.0).ToString("0.00") : "oto";
        }

        void NrChanged(Control c)
        {
            if (nrLoading || nr == null) return;
            if (c == tEnabled) nr.Enabled = tEnabled.Checked;
            else if (c == tAutoMask) nr.AutoMask = tAutoMask.Checked;
            else if (c == cbStyle) nr.Style = cbStyle.SelectedIndex;
            else if (c == cbPasses) nr.Passes = cbPasses.SelectedIndex + 1;
            else if (c == trIntensity) nr.Intensity = trIntensity.Value / 100.0;
            else if (c == trStructure) nr.LocalStructure = trStructure.Value / 100.0;
            else if (c == trTone) nr.LocalTone = trTone.Value / 100.0;
            else if (c == trSkin) nr.SkinStructure = trSkin.Value / 100.0;
            ShowValues();
            NrDirty(true);
        }

        void NrDirty(bool dirty)
        {
            bSave.Enabled = dirty && nrIni != null;
            bSave.Text = dirty ? "Kaydet" : "Kaydedildi";
            bSave.Invalidate();
        }

        void SaveNr()
        {
            if (nrIni == null || nr == null) return;
            try
            {
                Dlss5Mod.WriteNr(nrIni, nr);
                // Neural Rendering açıksa ReShade'deki DLSS5_Feed efekti de açık olmalı (Home menüsünde kapatılmış olabilir)
                var sel = Selected;
                if (sel != null && nr.Enabled == true && Dlss5Mod.FeedTechniqueOn(Path.GetDirectoryName(sel.Exe)) == false) Dlss5Mod.SetFeedTechnique(Path.GetDirectoryName(sel.Exe), true);
                var r = Selected;
                bool running = r != null && Dlss5Mod.IsRunning(r.Exe);
                Status("Neural Rendering ayarları kaydedildi" + (r != null ? ": " + r.Name : "") + (running ? " — oyunu yeniden başlatın" : ""));
                NrDirty(false);
                if (running)
                    MessageBox.Show("Ayarlar kaydedildi. Oyun şu an açık: yeni ayarlar oyunu yeniden başlatınca geçerli olur.\n\nOyun içindeki OptiScaler menüsünden \"Save INI\" yaparsanız oradaki ayarlar bunların üzerine yazılır.",
                        "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("OptiScaler.ini yazılamadı:\n" + ex.Message, "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public override void Activated()
        {
            if (!loaded) { loaded = true; Reload(true); }
        }

        protected override int Arrange(int width)
        {
            int W = width - M * 2, y = Theme.S(2), w = W - infoCard.Pad * 2;
            int ih = infoCard.HeaderHeight - Theme.S(4) + gpuLine.MeasureHeight(w) + Theme.S(8) + info.MeasureHeight(w) + Theme.S(8) + hint.MeasureHeight(w) + Theme.S(10) + bProject.Height + Theme.S(18);
            Place(infoCard, M, y, W, ih);
            y += ih + Gap;
            int lh = Theme.S(380);
            Place(listCard, M, y, W, lh);
            y += lh + Gap;
            int nh = NrCardHeight(W);
            Place(nrCard, M, y, W, nh);
            return y + nh;
        }

        // ---------- veri ----------
        void Reload(bool rescan)
        {
            if (busy) return;
            busy = true;
            listCard.Subtitle = "taranıyor…"; listCard.Invalidate();
            UpdateButtons();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var list = new List<Row>();
                try
                {
                    if (!SysInfo.Loaded) SysInfo.Load();
                    gpu = Dlss.Support();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var g in Dlss.ScanGames(null))
                    {
                        if (string.IsNullOrEmpty(g.Exe) || !seen.Add(g.Exe)) continue;
                        list.Add(new Row { Name = g.Name, Source = g.Source, Exe = g.Exe, HasNativeDlss = g.HasDlss });
                    }
                    foreach (var r in Dlss5Mod.Records())
                        if (seen.Add(r.Exe)) list.Add(new Row { Name = r.Game, Source = "Kayıt", Exe = r.Exe });
                    foreach (var m in manual)
                        if (seen.Add(m)) list.Add(new Row { Name = Path.GetFileNameWithoutExtension(m), Source = "Elle", Exe = m });
                    foreach (var r in list)
                    {
                        r.Record = Dlss5Mod.Find(r.Exe);
                        r.AntiCheat = Dlss5Mod.AntiCheat(r.Exe);
                        if (r.Record == null) r.Foreign = Dlss5Mod.ForeignInstall(r.Exe);
                        else r.Nr = Dlss5Mod.CheckNr(r.Record);
                    }
                }
                catch (Exception ex) { Status("Oyunlar okunamadı: " + ex.Message); }
                Ui(() =>
                {
                    busy = false;
                    rows = list.OrderByDescending(r => r.Record != null).ThenBy(r => r.AntiCheat != null).ThenBy(r => r.Name).ToList();
                    Fill();
                    FillGpu();
                });
            });
        }

        void FillGpu()
        {
            if (gpu == null) return;
            if (gpu.Dlss5) { gpuLine.Text = "✓ " + gpu.Gpu.Replace("NVIDIA ", "") + " — DLSS 5 neural rendering destekleniyor."; gpuLine.Color = Theme.Good; }
            else if (gpu.RtxGen > 0) { gpuLine.Text = "⚠ " + gpu.Gpu.Replace("NVIDIA ", "") + " — DLSS 5'in neural modeli yalnızca RTX 50 serisinde çalışır; kurulum olur ama neural efekt devreye girmez."; gpuLine.Color = Theme.Warn; }
            else { gpuLine.Text = "✗ " + (gpu.Gpu == "" ? "Ekran kartı" : gpu.Gpu) + " — DLSS 5 için NVIDIA GeForce RTX 50 serisi gerekir."; gpuLine.Color = Theme.Bad; }
            PerformLayout(); infoCard.Invalidate();
        }

        static string StatusText(Row r)
        {
            if (r.Record != null)
            {
                string m = r.Record.Helper ? " • yardımcı mod" : "";
                if (r.Nr != null && r.Nr.State == Dlss5Mod.NrState.Working) return "● DLSS 5 çalışıyor (model " + r.Nr.ModelMs.ToString("0.0") + " ms/kare)" + m;
                if (r.Nr != null && r.Nr.State == Dlss5Mod.NrState.NotActive) return "⚠ Kurulu ama DLSS 5 devreye girmedi" + m;
                if (r.Nr != null && r.Nr.State == Dlss5Mod.NrState.EffectOff) return "⚠ ReShade'de DLSS 5 efekti kapalı" + m;
                return "● Kurulu — oyunu bir kez açın" + m;
            }
            if (r.AntiCheat != null) return "⛔ Engelli — " + r.AntiCheat;
            if (r.Foreign != null) return "Başka araçla kurulmuş: " + r.Foreign;
            return r.HasNativeDlss ? "Kurulu değil (oyunda DLSS var)" : "Kurulu değil";
        }

        void Fill()
        {
            string sel = Selected != null ? Selected.Exe : null;
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (var r in rows)
            {
                var it = new ListViewItem(new[] { r.Name, r.Source, StatusText(r), Path.GetDirectoryName(r.Exe) }) { Tag = r };
                lv.Items.Add(it);
                if (r.Exe == sel) it.Selected = true;
            }
            lv.EndUpdate();
            int inst = rows.Count(r => r.Record != null), blocked = rows.Count(r => r.AntiCheat != null);
            listCard.Subtitle = rows.Count + " oyun  •  " + inst + " kurulu  •  " + blocked + " hile korumalı (engelli)";
            listCard.Invalidate();
            UpdateButtons();
            LoadNr(Selected);
        }

        Row Selected { get { return lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as Row : null; } }

        void UpdateButtons()
        {
            var r = Selected;
            bInstall.Enabled = !busy && r != null && r.Record == null && r.AntiCheat == null;
            bRemove.Enabled = !busy && r != null && r.Record != null;
            bLog.Enabled = r != null && r.Record != null && File.Exists(r.Record.Log);
            bHelper.Visible = r != null && r.Record != null && !r.Record.Helper && r.Nr != null && r.Nr.State == Dlss5Mod.NrState.NotActive;
            bHelper.Enabled = !busy;
            bPick.Enabled = bRefresh.Enabled = !busy;
            bInstall.Text = r != null && r.Foreign != null ? "Yine de Kur" : "DLSS 5 Kur";
            bInstall.AutoWidth();
            foreach (var b in new[] { bInstall, bRemove, bHelper, bPick, bLog, bRefresh }) b.Invalidate();
            if (listCard != null) listCard.PerformLayout();
        }

        void PickExe()
        {
            using (var d = new OpenFileDialog { Filter = "Oyun (*.exe)|*.exe", Title = "Oyunun .exe dosyasını seçin" })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                if (!manual.Contains(d.FileName, StringComparer.OrdinalIgnoreCase)) manual.Add(d.FileName);
                Reload(false);
            }
        }

        // ---------- kurulum ----------
        void Install()
        {
            var r = Selected;
            if (r == null || busy) return;
            if (!Native.IsAdmin()) { MessageBox.Show("Kurulum yönetici izni gerektirir. CoreTune'u yönetici olarak açın.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string ac = Dlss5Mod.AntiCheat(r.Exe);
            if (ac != null)
            {
                MessageBox.Show(r.Name + " hile koruması kullanıyor (" + ac + ").\n\nOyuna DLL eklemek hesabınızın yasaklanmasına yol açabileceği için kurulum engellendi.", "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                return;
            }
            if (Dlss5Mod.IsRunning(r.Exe)) { MessageBox.Show(r.Name + " açık. Kurmadan önce oyunu kapatın.", "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }

            string msg =
                r.Name + " için DLSS 5 neural rendering kurulsun mu?\n\n" +
                "Klasör: " + Path.GetDirectoryName(r.Exe) + "\n\n" +
                "Ne olacak:\n" +
                "  • DLSS5-Feeder " + Dlss5Mod.FeederVersion + " resmî kurulum betiği indirilir (SHA-256 doğrulanır) ve ayrı bir pencerede çalışır.\n" +
                "  • Betik ReShade (reshade.me), DLSS5-Feeder, OptiScaler DLSS-NR (~130 MB) ve NVIDIA NGX dosyalarını (GitHub) indirip oyun klasörüne kurar.\n" +
                "  • Sorular sorabilir; yanıtlayın, bitince pencereyi Enter ile kapatın.\n" +
                "  • Önce klasörün dosya listesi ve değişebilecek dosyaların yedeği alınır — \"Kaldır\" ile tamamen geri alınır.\n\n" +
                "⚠ Bu oyunu çevrimiçi / çok oyunculu oynuyorsanız KURMAYIN: ban riski vardır.\n" +
                (gpu != null && !gpu.Dlss5 ? "⚠ Ekran kartınız RTX 50 değil: neural efekt çalışmayacak.\n" : "") +
                (r.Foreign != null ? "⚠ Klasörde zaten " + r.Foreign + " var; betik mevcut dosyaları yedekleyip birleştirir.\n" : "") +
                (r.HasNativeDlss ? "ℹ Bu oyunda zaten DLSS var: DLSS 5 eklentisi oyunun kendi DLSS'ine bağlanır.\n" : "");
            if (MessageBox.Show(msg, "CoreTune — DLSS 5 kurulumu", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            busy = true; UpdateButtons();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = Dlss5Mod.Install(r.Name, r.Exe, m => Status(m));
                Ui(() =>
                {
                    busy = false;
                    if (res.Error != null)
                    {
                        Status("DLSS 5 kurulamadı.");
                        MessageBox.Show(res.Error, "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    else if (res.Record == null)
                    {
                        Status("DLSS 5: oyun klasöründe hiçbir şey değişmedi.");
                        MessageBox.Show("Kurulum oyun klasöründe hiçbir dosyayı değiştirmedi (iptal edilmiş ya da başarısız olmuş olabilir)." +
                            (res.Problems.Count > 0 ? "\n\n" + string.Join("\n", res.Problems.ToArray()) : ""), "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        var rec = res.Record;
                        string sum = rec.Added.Count + " dosya eklendi, " + rec.Modified.Count + " dosya değişti" + (rec.Removed.Count > 0 ? ", " + rec.Removed.Count + " dosya kaldırıldı / yeniden adlandırıldı" : "") + ".";
                        Status("DLSS 5 kuruldu: " + r.Name + " — " + sum);
                        string body = r.Name + " — " + sum + "\n\n" +
                            (res.Fails > 0 ? "Betik " + res.Fails + " hata bildirdi" + (res.Warns > 0 ? " ve " + res.Warns + " uyarı" : "") + ":\n" + string.Join("\n", res.Problems.ToArray()) + "\n\nAyrıntılar için \"Kurulum Kaydı\"na bakın. Çalışmazsa \"Kaldır\" ile geri alın.\n\n"
                                         : res.Warns > 0 ? "Betik " + res.Warns + " uyarı bildirdi:\n" + string.Join("\n", res.Problems.ToArray()) + "\n\n" : "Betik hata bildirmedi.\n\n") +
                            "Neural Rendering ayarları (aç/kapa, Doğal / Sinematik stil, yoğunluk) bu sekmenin altında.\nOyunda: Alt+C → DLSS 5 Feeder, Insert → OptiScaler, Home → ReShade.";
                        MessageBox.Show(body, "CoreTune — DLSS 5", MessageBoxButtons.OK, res.Fails > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    }
                    Reload(false);
                });
            });
        }

        /// <summary>
        /// DLSS 5 devreye girmeyen (çoğunlukla DirectX 11) oyunda: kurulumu geri alır ve 64-bit yardımcı işlem moduyla yeniden kurar.
        /// Bu modda NGX + OptiScaler DLSS-NR oyunun içinde değil, host64\ içindeki ayrı bir DirectX 12 işleminde çalışır.
        /// </summary>
        void ReinstallHelper()
        {
            var r = Selected;
            if (r == null || r.Record == null || busy) return;
            if (!Native.IsAdmin()) { MessageBox.Show("Kurulum yönetici izni gerektirir.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (Dlss5Mod.IsRunning(r.Exe)) { MessageBox.Show(r.Name + " açık. Önce oyunu kapatın.", "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show(r.Name + ": DLSS 5 modeli oyunun içinde devreye girmedi" + (r.Nr != null && r.Nr.Detail != "" ? "\n\n" + r.Nr.Detail : "") + "\n\n" +
                    "Yardımcı modda DLSS 5 ayrı bir DirectX 12 işleminde (host64\\dlss5-feed-host64.exe) çalışır — The Witcher 2'de çalışan yöntemle aynı.\n\n" +
                    "Ne olacak:\n  • Mevcut kurulum tamamen geri alınır (Kaldır ile aynı)\n  • Aynı betik yardımcı modla yeniden çalışır (indirilenler önbellekte, hızlı)\n\nDevam edilsin mi?",
                    "CoreTune — Yardımcı Mod", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            busy = true; UpdateButtons();
            var rec = r.Record;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<string> left;
                try { left = Dlss5Mod.Uninstall(rec, m => Status(m)); } catch (Exception ex) { left = new List<string> { ex.Message }; }
                Dlss5Mod.Result res = null;
                if (left.Count == 0) res = Dlss5Mod.Install(r.Name, r.Exe, m => Status(m), null, true);
                Ui(() =>
                {
                    busy = false;
                    if (left.Count > 0)
                        MessageBox.Show("Eski kurulum tamamen geri alınamadı, yeniden kurulum yapılmadı:\n\n" + string.Join("\n", left.Take(10).ToArray()), "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else if (res.Error != null)
                        MessageBox.Show(res.Error, "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    else if (res.Record == null)
                        MessageBox.Show("Yardımcı mod kurulumu oyun klasöründe hiçbir şey değiştirmedi." + (res.Problems.Count > 0 ? "\n\n" + string.Join("\n", res.Problems.ToArray()) : ""), "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                    {
                        Status("DLSS 5 yardımcı modda kuruldu: " + r.Name);
                        MessageBox.Show(r.Name + ": DLSS 5 yardımcı modda kuruldu." +
                            (res.Fails > 0 ? "\n\nBetik " + res.Fails + " hata bildirdi:\n" + string.Join("\n", res.Problems.ToArray()) : "") +
                            "\n\nOyunu açıp birkaç dakika oynayın, kapatın ve bu listede \"Yenile\"ye basın: durum sütunu DLSS 5'in gerçekten çalışıp çalışmadığını (model süresiyle) gösterir.",
                            "CoreTune — DLSS 5", MessageBoxButtons.OK, res.Fails > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                    }
                    Reload(false);
                });
            });
        }

        void Remove()
        {
            var r = Selected;
            if (r == null || r.Record == null || busy) return;
            if (Dlss5Mod.IsRunning(r.Exe)) { MessageBox.Show(r.Name + " açık. Kaldırmadan önce oyunu kapatın.", "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            var rec = r.Record;
            if (MessageBox.Show(r.Name + " için DLSS 5 kurulumu geri alınsın mı?\n\n" + rec.Added.Count + " eklenen dosya silinir, " + (rec.Modified.Count + rec.Removed.Count) + " dosya yedekten geri yüklenir.",
                "CoreTune — DLSS 5", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            busy = true; UpdateButtons();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<string> left;
                try { left = Dlss5Mod.Uninstall(rec, m => Status(m)); }
                catch (Exception ex) { left = new List<string> { ex.Message }; }
                Ui(() =>
                {
                    busy = false;
                    if (left.Count == 0) { Status("DLSS 5 kaldırıldı: " + r.Name); MessageBox.Show(r.Name + ": DLSS 5 kurulumu tamamen geri alındı.", "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Information); }
                    else
                    {
                        Status("DLSS 5 kısmen kaldırıldı: " + r.Name);
                        MessageBox.Show(r.Name + ": kurulum geri alındı, ancak şunlar geri alınamadı:\n\n" + string.Join("\n", left.Take(12).ToArray()) + (left.Count > 12 ? "\n… (" + (left.Count - 12) + " daha)" : ""),
                            "CoreTune — DLSS 5", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    Reload(false);
                });
            });
        }
    }
}
