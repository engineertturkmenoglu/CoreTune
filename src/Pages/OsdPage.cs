using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace CoreTune
{
    public class OsdPage : PageBase
    {
        public override string PageTitle { get { return "Ekran Göstergesi"; } }
        public override string PageSubtitle { get { return "MSI Afterburner tarzı oyun içi gösterge: FPS, CPU / GPU sıcaklığı, kullanım oranları ve RAM — tek tuşla aç / kapat"; } }

        Card mainCard, previewCard, lookCard, itemsCard;
        HotkeyBox hk;
        FlatButton bToggle;
        TextBlock hkInfo, tempInfo;
        OsdPreview preview;
        ComboBox cbCorner, cbSize, cbStyle, cbColor;
        CheckRow cColorize;
        readonly List<CheckRow> items = new List<CheckRow>();
        readonly List<TextBlock> groupLabels = new List<TextBlock>();
        System.Windows.Forms.Timer timer;
        Card sensorCard;
        TextBlock sensorText;
        FlatButton bSensor;
        ComboBox cbSensor;
        int sensorTick;
        bool sensorBusy;

        void UpdateSensorText()
        {
            if (sensorBusy) return;
            bool lib = Lhm.LibAvailable, drv = Lhm.PawnIOInstalled, real = HwMonitor.CpuTempReal;
            var s = HwMonitor.Latest;
            string t = "Durum: " + (real ? "✓ Gerçek CPU sıcaklığı okunuyor" : "~ CPU sıcaklığı yaklaşık (ACPI) gösteriliyor") +
                       (s != null && s.CpuTemp > 0 ? "  —  şu an " + (int)s.CpuTemp + " °C" + (s.CpuPower > 0 ? ", " + s.CpuPower.ToString("0") + " W" : "") : "") + "\n" +
                       "Kaynak: " + HwMonitor.CpuTempSource + "\n" +
                       (Lhm.Running && (Lhm.CpuTctl > 0 || Lhm.CpuCcd > 0)
                           ? "Tüm CPU sensörleri:  Tctl/Tdie (kontrol) " + (Lhm.CpuTctl > 0 ? (int)Lhm.CpuTctl + " °C" : "—") +
                             "   •   CCD / çekirdek (anlık) " + (Lhm.CpuCcd > 0 ? (int)Lhm.CpuCcd + " °C" : "—") + "\n" : "") +
                       "PawnIO sürücüsü: " + (drv ? "kurulu" : "kurulu değil") + "     LibreHardwareMonitor kütüphanesi: " + (lib ? "kurulu (" + SensorSetup.LhmVersion + ")" : "kurulu değil") + "\n\n" +
                       "Hangi sensör? Tctl/Tdie, AMD'nin resmî kontrol sıcaklığıdır (fanlar ve 95 °C ısı sınırı buna göre çalışır, HWiNFO'daki ‘CPU (Tctl/Tdie)’); yumuşatılmış olduğundan yavaş değişir. " +
                       "CCD, çekirdeklerin anlık kalıp sıcaklığıdır; yük gelince hemen yükselir. Başka bir programla karşılaştırırken aynı sensörü seçin.\n\n" +
                       "Neden gerekli? İşlemcinin gerçek çekirdek sıcaklığı (AMD: Tctl/Tdie, Intel: Package) yalnızca bir çekirdek sürücüsüyle okunabilir — " +
                       "MSI Afterburner, HWiNFO gibi programlar da kendi sürücülerini kurar. CoreTune açık kaynaklı ve imzalı PawnIO sürücüsünü ve LibreHardwareMonitor kütüphanesini kullanır. " +
                       "Kurulum isteğe bağlıdır ve buradan tek tıkla kaldırılabilir.";
            sensorText.Text = t;
            sensorText.Color = real ? Theme.Text : Theme.TextDim;
            bool installed = lib && drv;
            bSensor.Text = installed ? "Sensör Desteğini Kaldır" : "Gerçek Sensör Desteğini Kur";
            bSensor.Primary = !installed;
            bSensor.Glyph = installed ? "" : "";
            bSensor.AutoWidth();
            bSensor.Invalidate();
            sensorCard.PerformLayout();
        }

        void SensorAction()
        {
            if (!Native.IsAdmin()) { MessageBox.Show("Bu işlem yönetici izni gerektirir.", "CoreTune"); return; }
            bool installed = Lhm.LibAvailable && Lhm.PawnIOInstalled;
            if (installed)
            {
                var r = MessageBox.Show("Sensör kütüphanesi kaldırılacak ve CPU sıcaklığı yeniden yaklaşık değere döner.\n\n" +
                    "PawnIO sürücüsü de kaldırılsın mı?\n• Evet: sürücü de kaldırılır\n• Hayır: sürücü kalır (FanControl, LibreHardwareMonitor gibi başka programlar kullanıyor olabilir)",
                    "Sensör Desteğini Kaldır", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                bool removeDriver = r == DialogResult.Yes;
                sensorBusy = true;
                bSensor.Enabled = false;
                bSensor.Text = "Kaldırılıyor…"; bSensor.AutoWidth(); bSensor.Invalidate();
                // PawnIO kaldırıcısı 1 dakikaya kadar sürebilir; pencere donmasın diye arka planda çalışır.
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    string uerr;
                    try { uerr = SensorSetup.Uninstall(removeDriver); } catch (Exception ex) { uerr = ex.Message; }
                    Ui(() =>
                    {
                        sensorBusy = false;
                        bSensor.Enabled = true;
                        UpdateSensorText();
                        MessageBox.Show(uerr == null ? "Sensör desteği kaldırıldı. Kütüphane dosyaları CoreTune bir sonraki açılışında silinecek." : "Kaldırılamadı: " + uerr, "CoreTune");
                    });
                });
                return;
            }
            if (MessageBox.Show("Gerçek CPU sıcaklığı için şunlar yapılacak:\n\n" + SensorSetup.Describe() +
                "PawnIO, işlemcinin sıcaklık yazmaçlarını okumaya izin veren küçük bir Windows sürücüsüdür (Microsoft imzalı, açık kaynak). " +
                "FanControl ve LibreHardwareMonitor da aynı sürücüyü kullanır.\n\n" +
                "Kaldırmak için bu sayfadaki ‘Sensör Desteğini Kaldır’ düğmesini veya Ayarlar → Uygulamalar → PawnIO'yu kullanabilirsiniz.\n\nDevam edilsin mi?",
                "Gerçek Sensör Desteğini Kur", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            sensorBusy = true;
            bSensor.Enabled = false;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string err = SensorSetup.Install(m => Ui(() => { bSensor.Text = m; bSensor.AutoWidth(); bSensor.Invalidate(); Status(m); }));
                System.Threading.Thread.Sleep(2500); // izleyicinin ilk okumayı yapması için
                Ui(() =>
                {
                    sensorBusy = false;
                    bSensor.Enabled = true;
                    UpdateSensorText();
                    var s = HwMonitor.Latest;
                    if (err != null) MessageBox.Show("Kurulum tamamlanamadı:\n" + err, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else MessageBox.Show("Sensör desteği kuruldu.\n\n" + (HwMonitor.CpuTempReal && s != null ? "Gerçek CPU sıcaklığı: " + (int)s.CpuTemp + " °C" : "Sensörler başlatılıyor; birkaç saniye içinde gerçek değerler görünecek."),
                        "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        public OsdPage()
        {
            // ---------- Kısayol ----------
            mainCard = new Card { Title = "Kısayol Tuşu", Subtitle = "her yerden, oyunun içinden bile çalışır" };
            hk = new HotkeyBox { BackColor = Theme.Card };
            hk.SetValue(OsdConfig.HotKey, OsdConfig.HotMods);
            hk.CaptureStarted += () => MainForm.SuspendHotkey();
            hk.CaptureEnded += changed =>
            {
                if (changed) { OsdConfig.HotKey = hk.Key; OsdConfig.HotMods = hk.Mods; }
                UpdateHotkeyInfo(MainForm.ApplyHotkey());
            };
            bToggle = new FlatButton("Göstergeyi Aç", true, "") { Width = Theme.S(190) };
            bToggle.Click += (s, e) => { Overlay.Toggle(); UpdateToggle(); };
            hkInfo = new TextBlock("") { Font = Theme.Small, Wrap = true };
            mainCard.Controls.AddRange(new Control[] { hk, bToggle, hkInfo });
            mainCard.Arrange = () =>
            {
                int p = mainCard.Pad, y = mainCard.HeaderHeight - Theme.S(4), w = mainCard.Width - p * 2;
                hk.SetBounds(p, y, Theme.S(260), Theme.S(40));
                bToggle.Location = new Point(hk.Right + Theme.S(12), y + Theme.S(2));
                hkInfo.SetBounds(bToggle.Right + Theme.S(16), y, Math.Max(Theme.S(100), w - (bToggle.Right + Theme.S(16) - p)), Theme.S(42));
            };
            Controls.Add(mainCard);

            // ---------- Önizleme ----------
            previewCard = new Card { Title = "Önizleme", Subtitle = "ekranın seçilen köşesinde böyle görünür" };
            preview = new OsdPreview();
            previewCard.Controls.Add(preview);
            previewCard.Arrange = () => preview.SetBounds(previewCard.Pad, previewCard.HeaderHeight - Theme.S(4), previewCard.Width - previewCard.Pad * 2, previewCard.Height - previewCard.HeaderHeight - Theme.S(12));
            Controls.Add(previewCard);

            // ---------- Görünüm ----------
            lookCard = new Card { Title = "Görünüm" };
            cbCorner = Combo(new[] { "Sol üst köşe", "Sağ üst köşe", "Sol alt köşe", "Sağ alt köşe" }, OsdConfig.Corner, i => OsdConfig.Corner = i);
            cbSize = Combo(new[] { "Küçük", "Orta", "Büyük", "Çok büyük" }, OsdConfig.SizeIdx, i => OsdConfig.SizeIdx = i);
            cbStyle = Combo(new[] { "Saydam (kenarlıklı yazı)", "Yarı saydam panel" }, OsdConfig.Style, i => OsdConfig.Style = i);
            cbColor = Combo(new[] { "Turuncu (Afterburner)", "Camgöbeği", "Beyaz", "Yeşil" }, OsdConfig.LabelColor, i => OsdConfig.LabelColor = i);
            cColorize = new CheckRow("Değerleri renklendir", "Sıcaklık, FPS ve yük değerleri eşiklere göre yeşil / sarı / kırmızı olur", OsdConfig.Colorize) { First = true, BackColor = Theme.Card };
            cColorize.CheckedChanged += (s, e) => { OsdConfig.Colorize = cColorize.Checked; Changed(); };
            var labels = new[] { "Konum", "Boyut", "Stil", "Etiket rengi" };
            var combos = new[] { cbCorner, cbSize, cbStyle, cbColor };
            var lbls = labels.Select(t => new TextBlock(t) { Font = Theme.Small, Wrap = false }).ToArray();
            lookCard.Controls.AddRange(lbls);
            lookCard.Controls.AddRange(combos);
            lookCard.Controls.Add(cColorize);
            lookCard.Arrange = () =>
            {
                int p = lookCard.Pad, y = lookCard.HeaderHeight - Theme.S(6), w = lookCard.Width - p * 2;
                int cw = (w - Theme.S(12)) / 2;
                for (int i = 0; i < 4; i++)
                {
                    int x = p + (i % 2) * (cw + Theme.S(12)), yy = y + (i / 2) * Theme.S(58);
                    lbls[i].SetBounds(x, yy, cw, Theme.S(20));
                    combos[i].SetBounds(x, yy + Theme.S(22), cw, combos[i].Height);
                }
                cColorize.SetBounds(1, y + Theme.S(122), lookCard.Width - 2, cColorize.Height);
            };
            Controls.Add(lookCard);

            // ---------- Değerler ----------
            itemsCard = new Card { Title = "Gösterilecek Değerler" };
            var sel = OsdConfig.Items;
            foreach (var grp in OsdConfig.AllItems.Select(a => a[1]).Distinct())
            {
                var gl = new TextBlock(grp) { Font = Theme.BodyBold, Color = OsdConfig.LabelRgb, Wrap = false, Tag = grp };
                groupLabels.Add(gl);
                itemsCard.Controls.Add(gl);
                foreach (var a in OsdConfig.AllItems.Where(x => x[1] == grp))
                {
                    var key = a[0];
                    var c = new CheckRow(a[2], "", sel.Contains(key)) { First = true, Tag = key, BackColor = Theme.Card, Height = Theme.S(40) };
                    c.CheckedChanged += (s, e) => SaveItems();
                    items.Add(c);
                    itemsCard.Controls.Add(c);
                }
            }
            tempInfo = new TextBlock("") { Font = Theme.Small };
            itemsCard.Controls.Add(tempInfo);
            itemsCard.Arrange = ArrangeItems;
            Controls.Add(itemsCard);

            // ---------- Sensör desteği ----------
            sensorCard = new Card { Title = "Gerçek Sıcaklık Sensörleri", Subtitle = "CPU çekirdek sıcaklığı ve güç tüketimi için" };
            sensorText = new TextBlock("") { Font = Theme.Body };
            bSensor = new FlatButton("Gerçek Sensör Desteğini Kur", true, "");
            bSensor.Click += (s, e) => SensorAction();
            cbSensor = DarkInput.Combo(false);
            cbSensor.Items.AddRange(new object[] { "CPU sıcaklığı: Tctl/Tdie (AMD resmî, önerilen)", "CPU sıcaklığı: CCD / çekirdek (anlık)", "CPU sıcaklığı: en yüksek sensör" });
            cbSensor.SelectedIndex = Math.Max(0, Math.Min(2, Settings.Int("cpuTempSensor", 0)));
            cbSensor.SelectedIndexChanged += (s, e) => { Settings.Set("cpuTempSensor", cbSensor.SelectedIndex); Status("CPU sıcaklığı sensörü değiştirildi."); };
            sensorCard.Controls.Add(sensorText);
            sensorCard.Controls.Add(bSensor);
            sensorCard.Controls.Add(cbSensor);
            sensorCard.Arrange = () =>
            {
                int p = sensorCard.Pad, y = sensorCard.HeaderHeight - Theme.S(4), w = sensorCard.Width - p * 2;
                int th = sensorText.MeasureHeight(w);
                sensorText.SetBounds(p, y, w, th);
                bSensor.Location = new Point(p, y + th + Theme.S(8));
                cbSensor.SetBounds(bSensor.Right + Theme.S(12), bSensor.Top + (bSensor.Height - cbSensor.Height) / 2, Math.Min(Theme.S(380), w - bSensor.Width - Theme.S(12)), cbSensor.Height);
                cbSensor.Visible = Lhm.LibAvailable && Lhm.PawnIOInstalled;
            };
            Controls.Add(sensorCard);

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (s, e) => { preview.Invalidate(); UpdateToggle(); if (++sensorTick % 3 == 0) UpdateSensorText(); };
            Overlay.VisibilityChanged += () => Ui(UpdateToggle);
        }

        ComboBox Combo(string[] opts, int sel, Action<int> set)
        {
            var cb = DarkInput.Combo(false);
            cb.Items.AddRange(opts);
            cb.SelectedIndex = Math.Max(0, Math.Min(opts.Length - 1, sel));
            cb.SelectedIndexChanged += (s, e) => { set(cb.SelectedIndex); Changed(); };
            return cb;
        }

        void Changed()
        {
            foreach (var g in groupLabels) { g.Color = OsdConfig.LabelRgb; g.Invalidate(); }
            preview.Invalidate();
            Overlay.RefreshNow();
        }

        void SaveItems()
        {
            OsdConfig.Items = new HashSet<string>(items.Where(c => c.Checked).Select(c => (string)c.Tag));
            Changed();
        }

        void UpdateHotkeyInfo(bool ok)
        {
            string t = OsdConfig.HotkeyText(OsdConfig.HotKey, OsdConfig.HotMods);
            hkInfo.Text = ok
                ? "Kutuya tıklayıp yeni bir tuş veya kombinasyon (ör. F10, Ctrl + Shift + O, Alt + Z) basarak değiştirin. " + t + " ile göstergeyi aç / kapat."
                : "⚠ " + t + " başka bir uygulama tarafından kullanılıyor. Kutuya tıklayıp farklı bir kısayol seçin.";
            hkInfo.Color = ok ? Theme.TextDim : Theme.Warn;
        }

        void UpdateToggle()
        {
            bool on = Overlay.IsShown;
            string want = on ? "Göstergeyi Kapat" : "Göstergeyi Aç";
            if (bToggle.Text != want) { bToggle.Text = want; bToggle.Primary = !on; bToggle.Invalidate(); }
        }

        public override void Activated()
        {
            HwMonitor.Start();
            UpdateHotkeyInfo(MainForm.ApplyHotkey());
            tempInfo.Text = "Ortalama ve Min FPS, gösterge her açıldığında sıfırdan başlar (Min = en düşük 1 saniyelik FPS, ilk 3 sn yükleme hariç). " +
                "GPU sıcaklığı, frekansı ve gücü NVIDIA kartlarda sürücüden okunur; CPU sıcaklığı ve gücü için aşağıdaki sensör desteğine bakın.";
            UpdateSensorText();
            timer.Start();
            UpdateToggle();
            PerformLayout();
        }

        public override void Deactivated() { timer.Stop(); }

        void ArrangeItems()
        {
            int p = itemsCard.Pad, y0 = itemsCard.HeaderHeight - Theme.S(6), w = itemsCard.Width - p * 2;
            var groups = groupLabels.Select(g => (string)g.Tag).ToList();
            int cols = 3, cw = (w - Theme.S(16) * (cols - 1)) / cols;
            var colY = new int[cols];
            for (int i = 0; i < cols; i++) colY[i] = y0;
            foreach (var g in groupLabels)
            {
                int ci = 0;
                for (int i = 1; i < cols; i++) if (colY[i] < colY[ci]) ci = i;
                int x = p + ci * (cw + Theme.S(16));
                g.SetBounds(x, colY[ci], cw, Theme.S(24));
                colY[ci] += Theme.S(26);
                foreach (var c in items.Where(c => OsdConfig.AllItems.First(a => a[0] == (string)c.Tag)[1] == (string)g.Tag))
                {
                    c.SetBounds(x - Theme.S(18), colY[ci], cw + Theme.S(18), c.Height);
                    colY[ci] += c.Height;
                }
                colY[ci] += Theme.S(10);
            }
            int y = colY.Max();
            tempInfo.SetBounds(p, y, w, tempInfo.MeasureHeight(w));
        }

        int ItemsHeight(int width)
        {
            int w = width - Theme.S(36);
            int cols = 3;
            var colY = new int[cols];
            foreach (var g in groupLabels)
            {
                int ci = 0;
                for (int i = 1; i < cols; i++) if (colY[i] < colY[ci]) ci = i;
                colY[ci] += Theme.S(26) + items.Count(c => OsdConfig.AllItems.First(a => a[0] == (string)c.Tag)[1] == (string)g.Tag) * Theme.S(40) + Theme.S(10);
            }
            return Theme.S(44) + colY.Max() + tempInfo.MeasureHeight(w) + Theme.S(14);
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int mh = mainCard.HeaderHeight + Theme.S(50);
            Place(mainCard, x, y, W, mh);
            y += mh + Gap;
            int lw = Math.Max(Theme.S(380), (W - Gap) * 42 / 100), pw = W - Gap - lw;
            int h = Theme.S(250);
            Place(previewCard, x, y, pw, h);
            Place(lookCard, x + pw + Gap, y, lw, h);
            y += h + Gap;
            int ih = ItemsHeight(W);
            Place(itemsCard, x, y, W, ih);
            y += ih + Gap;
            int sh = sensorCard.HeaderHeight + sensorText.MeasureHeight(W - Theme.S(36)) + Theme.S(8) + bSensor.Height + Theme.S(16);
            Place(sensorCard, x, y, W, sh);
            return y + sh;
        }
    }

    /// <summary>Kısayol tuşu yakalama kutusu.</summary>
    public class HotkeyBox : Control
    {
        public Keys Key { get; private set; }
        public int Mods { get; private set; }
        bool capturing, hover;
        Keys oldKey; int oldMods;
        public event Action CaptureStarted;
        public event Action<bool> CaptureEnded;

        public HotkeyBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public void SetValue(Keys k, int mods) { Key = k; Mods = mods; Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            if (capturing) return;
            capturing = true; oldKey = Key; oldMods = Mods;
            if (CaptureStarted != null) CaptureStarted();
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (capturing) End(false);
        }

        protected override bool IsInputKey(Keys keyData) { return true; }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing && (msg.Msg == 0x104 || msg.Msg == 0x100)) { HandleKey(keyData); return true; } // Alt kombinasyonları için
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (capturing) { HandleKey(e.KeyData); e.Handled = true; e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        void HandleKey(Keys data)
        {
            Keys k = data & Keys.KeyCode;
            if (k == Keys.Escape) { Key = oldKey; Mods = oldMods; End(false); return; }
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return;
            int m = 0;
            if ((data & Keys.Control) != 0) m |= 2;
            if ((data & Keys.Shift) != 0) m |= 4;
            if ((data & Keys.Alt) != 0) m |= 1;
            Key = k; Mods = m;
            End(true);
        }

        void End(bool changed)
        {
            capturing = false;
            Invalidate();
            if (CaptureEnded != null) CaptureEnded(changed);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, Theme.Sf(8), capturing ? Color.FromArgb(0, 50, 70) : hover ? Theme.Hover : Theme.Elevated);
            using (var path = Gfx.Round(r, Theme.Sf(8)))
            using (var pen = new Pen(capturing ? Theme.Accent : Theme.Border, capturing ? Theme.Sf(1.5f) : 1f))
                g.DrawPath(pen, path);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, "", Theme.IconSmall, new Rectangle(Theme.S(10), 0, Theme.S(24), Height), Theme.TextDim, Gfx.C);
            string t = capturing ? "Tuşlara basın…  (Esc: iptal)" : OsdConfig.HotkeyText(Key, Mods);
            TextRenderer.DrawText(g, t, capturing ? Theme.Body : Theme.H2, new Rectangle(Theme.S(40), 0, Width - Theme.S(48), Height), capturing ? Theme.Accent : Theme.Text, Gfx.L);
        }
    }

    /// <summary>Örnek oyun sahnesi üzerinde gösterge önizlemesi.</summary>
    public class OsdPreview : Control
    {
        public OsdPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var clip = Gfx.Round(r, Theme.Sf(10)))
            {
                g.SetClip(clip);
                // Basit "oyun sahnesi": gökyüzü, dağlar, zemin
                using (var sky = new LinearGradientBrush(r, Color.FromArgb(70, 120, 180), Color.FromArgb(230, 170, 120), 90f)) g.FillRectangle(sky, r);
                var m1 = new[] { new PointF(0, Height * 0.62f), new PointF(Width * 0.22f, Height * 0.34f), new PointF(Width * 0.45f, Height * 0.6f), new PointF(Width * 0.7f, Height * 0.3f), new PointF(Width, Height * 0.55f), new PointF(Width, Height), new PointF(0, Height) };
                using (var b = new SolidBrush(Color.FromArgb(60, 70, 95))) g.FillPolygon(b, m1);
                using (var b = new LinearGradientBrush(new Rectangle(0, (int)(Height * 0.7f), Width, (int)(Height * 0.3f) + 1), Color.FromArgb(50, 90, 50), Color.FromArgb(25, 45, 25), 90f))
                    g.FillRectangle(b, 0, Height * 0.7f, Width, Height * 0.3f + 1);
                var hw = HwMonitor.Latest;
                var data = OsdData.SampleData();
                if (hw != null) { data.Hw = hw; }
                using (var bmp = OsdRenderer.Render(data))
                {
                    int m = Theme.S(8), c = OsdConfig.Corner;
                    int x = (c == 1 || c == 3) ? Width - bmp.Width - m : m;
                    int y = c >= 2 ? Height - bmp.Height - m : m;
                    g.DrawImageUnscaled(bmp, x, y);
                }
                g.ResetClip();
            }
            using (var path = Gfx.Round(r, Theme.Sf(10))) using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, path);
        }
    }
}
