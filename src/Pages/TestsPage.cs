using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    public class TestsPage : PageBase
    {
        public override string PageTitle { get { return "Testler"; } }
        public override string PageSubtitle { get { return "SSD / disk sağlığı (S.M.A.R.T.), disk hız testi, ölü piksel testi ve fare yenileme hızı testi"; } }

        Card healthCard, benchCard, screenCard, mouseCard;
        FlatButton bHealth, bBench, bPixel, bFixer, bKeyboard;
        readonly List<DiskHealthCard> diskCards = new List<DiskHealthCard>();
        TextBlock healthInfo, benchInfo, screenInfo;
        ComboBox cbDrive, cbSize;
        StatStrip benchStats;
        MouseRateArea mouse;
        volatile bool benchCancel, benchRunning;
        bool healthLoaded;

        public TestsPage()
        {
            // ---------- Disk sağlığı ----------
            healthCard = new Card { Title = "Disk Sağlığı", Subtitle = "S.M.A.R.T. / NVMe sağlık kaydı" };
            bHealth = new FlatButton("Yeniden Tara", false, "");
            bHealth.Click += (s, e) => LoadHealth();
            healthInfo = new TextBlock("Diskler okunuyor…") { Font = Theme.Small };
            healthCard.Controls.Add(bHealth);
            healthCard.Controls.Add(healthInfo);
            healthCard.Arrange = ArrangeHealth;
            Controls.Add(healthCard);

            // ---------- Hız testi ----------
            benchCard = new Card { Title = "Disk Hız Testi", Subtitle = "CrystalDiskMark benzeri, önbellek devre dışı" };
            cbDrive = DarkInput.Combo(false);
            cbSize = DarkInput.Combo(false);
            cbSize.Items.AddRange(new object[] { "512 MB", "1 GB", "4 GB" });
            cbSize.SelectedIndex = 1;
            bBench = new FlatButton("Testi Başlat", true, "") { Width = Theme.S(160) };
            bBench.Click += (s, e) => ToggleBench();
            benchStats = new StatStrip { BackColor = Theme.Card };
            benchStats.Labels = new[] { "Sıralı Okuma", "Sıralı Yazma", "4K Rastgele Okuma", "4K Rastgele Yazma" };
            benchStats.Values = new[] { "—", "—", "—", "—" };
            benchInfo = new TextBlock("Sıralı: 8 MB blok, 4 iş parçacığı.  4K: kuyruk derinliği 1 (oyun yükleme ve sistem tepkiselliğini en çok etkileyen değer). Test dosyası işlem bitince silinir.") { Font = Theme.Small };
            benchCard.Controls.AddRange(new Control[] { cbDrive, cbSize, bBench, benchStats, benchInfo });
            benchCard.Arrange = () =>
            {
                int p = benchCard.Pad, y = benchCard.HeaderHeight - Theme.S(4), w = benchCard.Width - p * 2;
                cbDrive.SetBounds(p, y + Theme.S(5), Theme.S(240), cbDrive.Height);
                cbSize.SetBounds(cbDrive.Right + Theme.S(10), y + Theme.S(5), Theme.S(110), cbSize.Height);
                bBench.Location = new Point(cbSize.Right + Theme.S(10), y);
                y += bBench.Height + Theme.S(12);
                benchStats.SetBounds(p, y, w, Theme.S(66));
                y += Theme.S(76);
                benchInfo.SetBounds(p, y, w, benchInfo.MeasureHeight(w));
            };
            Controls.Add(benchCard);

            // ---------- Ekran ----------
            screenCard = new Card { Title = "Ekran ve Klavye Testleri" };
            bKeyboard = new FlatButton("Klavye Testi", true, "");
            bKeyboard.Click += (s, e) => { using (var f = new KeyboardTestForm()) f.ShowDialog(FindForm()); };
            bPixel = new FlatButton("Ölü Piksel Testi", true, "");
            bPixel.Click += (s, e) => { using (var f = new PixelTestForm()) f.ShowDialog(FindForm()); };
            bFixer = new FlatButton("Takılı Piksel Onarıcı", false, "");
            bFixer.Click += (s, e) =>
            {
                if (MessageBox.Show("Takılı piksel onarıcı, küçük bir alanda renkleri çok hızlı değiştirir.\n\n" +
                    "⚠ Işığa duyarlı epilepsi riski olan kişiler bu aracı KULLANMAMALIDIR. Ekrana doğrudan bakmayın.\n\n" +
                    "Pencereyi takılı pikselin üzerine sürükleyin ve 10-20 dakika çalıştırın. Ölü (tamamen siyah) pikseller onarılamaz.\n\nDevam edilsin mi?",
                    "Takılı Piksel Onarıcı", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    new PixelFixerForm().Show();
            };
            screenInfo = new TextBlock("Ölü piksel testi: ekran tam ekran tek renge boyanır. Tıklayarak / ok tuşlarıyla renk değiştirin, Esc ile çıkın. " +
                "Siyah zeminde parlayan nokta = takılı piksel; beyaz / renkli zeminde siyah nokta = ölü piksel. Siyah ekran ayrıca ışık sızmasını (backlight bleed) gösterir.") { Font = Theme.Small };
            screenInfo.Text = "Klavye testi: tüm tuşlara basın, çalışanlar yeşile döner; çift basma (arıza) ve aynı anda kaç tuşun algılandığı ölçülür.\n" + screenInfo.Text;
            screenCard.Controls.AddRange(new Control[] { bKeyboard, bPixel, bFixer, screenInfo });
            screenCard.Arrange = () =>
            {
                int p = screenCard.Pad, y = screenCard.HeaderHeight - Theme.S(4), w = screenCard.Width - p * 2;
                bKeyboard.Location = new Point(p, y);
                bPixel.Location = new Point(bKeyboard.Right + Theme.S(10), y);
                bFixer.Location = new Point(bPixel.Right + Theme.S(10), y);
                if (bFixer.Right > screenCard.Width - p) { bFixer.Location = new Point(p, y + bPixel.Height + Theme.S(8)); y += bPixel.Height + Theme.S(8); }
                y += bPixel.Height + Theme.S(12);
                screenInfo.SetBounds(p, y, w, screenInfo.MeasureHeight(w));
            };
            Controls.Add(screenCard);

            // ---------- Fare ----------
            mouseCard = new Card { Title = "Fare Yenileme Hızı (Polling Rate)", Subtitle = "kutunun içinde fareyi hızlıca gezdirin" };
            mouse = new MouseRateArea();
            mouseCard.Controls.Add(mouse);
            mouseCard.Arrange = () => mouse.SetBounds(mouseCard.Pad, mouseCard.HeaderHeight - Theme.S(4), mouseCard.Width - mouseCard.Pad * 2, mouseCard.Height - mouseCard.HeaderHeight - Theme.S(12));
            Controls.Add(mouseCard);
        }

        public override void Activated()
        {
            string prev = cbDrive.SelectedItem as string;
            cbDrive.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
            {
                try { if (d.IsReady && d.DriveType == DriveType.Fixed) cbDrive.Items.Add(d.Name.TrimEnd('\\') + "  " + (d.VolumeLabel == "" ? "Yerel Disk" : d.VolumeLabel) + "  (" + Gfx.Size(d.AvailableFreeSpace) + " boş)"); } catch { }
            }
            if (cbDrive.Items.Count > 0) cbDrive.SelectedIndex = Math.Max(0, prev != null ? cbDrive.Items.IndexOf(prev) : 0);
            if (!healthLoaded) LoadHealth();
            mouse.Start();
        }

        public override void Deactivated() { mouse.Stop(); }

        // ---------- sağlık ----------
        void LoadHealth()
        {
            healthLoaded = true;
            bHealth.Enabled = false;
            healthInfo.Text = "Diskler okunuyor…";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var list = DiskTools.Health();
                Ui(() =>
                {
                    foreach (var c in diskCards) { healthCard.Controls.Remove(c); c.Dispose(); }
                    diskCards.Clear();
                    foreach (var d in list)
                    {
                        var c = new DiskHealthCard(d);
                        diskCards.Add(c);
                        healthCard.Controls.Add(c);
                    }
                    healthInfo.Text = list.Count == 0 ? "Disk bilgisi okunamadı. CoreTune'u yönetici olarak çalıştırdığınızdan emin olun." :
                        "Kalan ömür, SSD'nin üretici tarafından belirlenen yazma ömrüne göre hesaplanır. Toplam yazılan veri (TBW), garanti sınırıyla karşılaştırılabilir (ör. 1 TB'lık bir NVMe için genellikle 300-600 TBW).";
                    bHealth.Enabled = true;
                    PerformLayout();
                    healthCard.PerformLayout();
                });
            });
        }

        int HealthHeight(int w)
        {
            int h = Theme.S(46) + bHealth.Height + Theme.S(10);
            foreach (var c in diskCards) h += c.PreferredHeight + Theme.S(10);
            return h + healthInfo.MeasureHeight(w - Theme.S(36)) + Theme.S(14);
        }

        void ArrangeHealth()
        {
            int p = healthCard.Pad, y = healthCard.HeaderHeight - Theme.S(4), w = healthCard.Width - p * 2;
            bHealth.Location = new Point(p, y);
            y += bHealth.Height + Theme.S(10);
            foreach (var c in diskCards) { c.SetBounds(p, y, w, c.PreferredHeight); y += c.PreferredHeight + Theme.S(10); }
            healthInfo.SetBounds(p, y, w, healthInfo.MeasureHeight(w));
        }

        // ---------- hız testi ----------
        void ToggleBench()
        {
            if (benchRunning) { benchCancel = true; bBench.Enabled = false; return; }
            string sel = cbDrive.SelectedItem as string;
            if (sel == null) return;
            string root = sel.Substring(0, 2) + "\\";
            long size = new[] { 512L, 1024L, 4096L }[Math.Max(0, cbSize.SelectedIndex)] * 1024 * 1024;
            if (MessageBox.Show(root + " sürücüsünde " + Gfx.Size(size) + " boyutlu geçici bir dosya ile okuma/yazma testi yapılacak (yaklaşık 20-40 sn).\n" +
                "Test sırasında ağır disk işlemi yapmayın. Devam edilsin mi?", "Disk Hız Testi", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            benchRunning = true; benchCancel = false;
            bBench.Text = "Durdur"; bBench.Primary = false; bBench.Glyph = ""; bBench.Invalidate();
            benchStats.Values = new[] { "…", "…", "…", "…" };
            benchStats.Colors = new Color[0];
            benchStats.Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = DiskTools.Bench(root, size, (msg, res) => Ui(() => { Status(msg); ShowBench(res, false); }), () => benchCancel);
                Ui(() =>
                {
                    benchRunning = false;
                    bBench.Enabled = true; bBench.Text = "Testi Başlat"; bBench.Primary = true; bBench.Glyph = ""; bBench.Invalidate();
                    ShowBench(r, true);
                    if (r.Error != null) { Status("Hız testi başarısız: " + r.Error); MessageBox.Show("Test tamamlanamadı:\n" + r.Error, "Disk Hız Testi", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                    else if (benchCancel) Status("Hız testi durduruldu.");
                    else Status("Hız testi tamamlandı: okuma " + r.SeqRead.ToString("0") + " MB/s, yazma " + r.SeqWrite.ToString("0") + " MB/s");
                });
            });
        }

        void ShowBench(DiskTools.BenchResult r, bool final)
        {
            Func<double, string> F = v => v < 0 ? (final ? "—" : "…") : v.ToString(v >= 100 ? "0" : "0.0") + " MB/s";
            benchStats.Values = new[] { F(r.SeqRead), F(r.SeqWrite), F(r.RndRead), F(r.RndWrite) };
            benchStats.Colors = new[] { Theme.Accent, Theme.Accent2, Theme.Good, Theme.Warn };
            benchStats.Invalidate();
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int hh = HealthHeight(W);
            Place(healthCard, x, y, W, hh);
            y += hh + Gap;
            int bh = benchCard.HeaderHeight + Theme.S(36) + Theme.S(12) + Theme.S(76) + benchInfo.MeasureHeight(W - Theme.S(36)) + Theme.S(10);
            Place(benchCard, x, y, W, bh);
            y += bh + Gap;
            int cw = (W - Gap) / 2;
            int sh = screenCard.HeaderHeight + Theme.S(36) * 2 + Theme.S(20) + screenInfo.MeasureHeight(cw - Theme.S(36)) + Theme.S(14);
            int h = Math.Max(sh, Theme.S(260));
            Place(screenCard, x, y, cw, h);
            Place(mouseCard, x + cw + Gap, y, cw, h);
            return y + h;
        }
    }

    /// <summary>Tek bir diskin sağlık özeti.</summary>
    public class DiskHealthCard : Control
    {
        readonly DiskHealthInfo d;
        readonly List<string[]> rows = new List<string[]>();

        public DiskHealthCard(DiskHealthInfo info)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            d = info;
            if (d.TempC > 0) rows.Add(new[] { "Sıcaklık", d.TempC + " °C" });
            if (d.LifePercent >= 0) rows.Add(new[] { "Kalan ömür", "%" + d.LifePercent });
            if (d.WrittenTB >= 0) rows.Add(new[] { "Toplam yazılan", d.WrittenTB.ToString("0.00") + " TB" });
            if (d.ReadTB >= 0) rows.Add(new[] { "Toplam okunan", d.ReadTB.ToString("0.00") + " TB" });
            if (d.PowerOnHours >= 0) rows.Add(new[] { "Çalışma süresi", d.PowerOnHours.ToString("N0") + " saat" });
            if (d.PowerCycles >= 0) rows.Add(new[] { "Açılıp kapanma", d.PowerCycles.ToString("N0") });
            if (d.UnsafeShutdowns >= 0) rows.Add(new[] { "Güvensiz kapanma", d.UnsafeShutdowns.ToString("N0") });
            if (d.AvailSpare >= 0) rows.Add(new[] { "Yedek alan", "%" + d.AvailSpare + "  (eşik %" + d.SpareThreshold + ")" });
            if (d.MediaErrors >= 0) rows.Add(new[] { "Medya hataları", d.MediaErrors.ToString("N0") });
            rows.Add(new[] { "Seri no / Yazılım", (d.Serial == "" ? "—" : d.Serial) + "  /  " + (d.Firmware == "" ? "—" : d.Firmware) });
        }

        public int PreferredHeight
        {
            get { int perCol = (rows.Count + 1) / 2; return Theme.S(64) + perCol * Theme.S(24) + Theme.S(28); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, Theme.Sf(10), Theme.Elevated);
            Color hc = d.Health == 0 ? Theme.Good : d.Health == 1 ? Theme.Warn : d.Health == 2 ? Theme.Bad : Theme.TextDim;

            // Sağlık halkası
            int ring = Theme.S(56), rx = Theme.S(16), ry = Theme.S(14);
            float pw = Theme.Sf(6);
            var rr = new RectangleF(rx + pw / 2, ry + pw / 2, ring - pw, ring - pw);
            using (var pen = new Pen(Theme.Track, pw)) g.DrawEllipse(pen, rr);
            int life = d.LifePercent >= 0 ? d.LifePercent : (d.Health == 0 ? 100 : -1);
            if (life > 0) using (var pen = new Pen(hc, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rr, -90, 360f * life / 100f);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, life >= 0 ? "%" + life : "?", Theme.BodyBold, new Rectangle(rx, ry, ring, ring), Theme.Text, Gfx.C);

            int tx = rx + ring + Theme.S(16);
            string title = d.Model + "   " + Gfx.Size(d.Size) + "  " + (d.Media + " " + d.Bus).Trim();
            TextRenderer.DrawText(g, title, Theme.H2, new Rectangle(tx, Theme.S(14), Width - tx - Theme.S(140), Theme.S(24)), Theme.Text, Gfx.L);
            string pill = "SAĞLIK: " + d.HealthText.ToUpperInvariant();
            Gfx.Pill(g, pill, hc, Width - Theme.S(16) - Gfx.PillWidth(pill), Theme.S(17));
            string note = string.Join("  ", d.Notes.ToArray());
            TextRenderer.DrawText(g, note + "   •   Kaynak: " + d.Source, Theme.Small, new Rectangle(tx, Theme.S(40), Width - tx - Theme.S(16), Theme.S(18)), d.Health >= 1 ? hc : Theme.TextDim, Gfx.L);

            int y0 = Theme.S(80), colW = (Width - Theme.S(32)) / 2, perCol = (rows.Count + 1) / 2;
            using (var pen = new Pen(Theme.Line))
                for (int i = 0; i < rows.Count; i++)
                {
                    int col = i / Math.Max(1, perCol), row = i % Math.Max(1, perCol);
                    int x = Theme.S(16) + col * colW, y = y0 + row * Theme.S(24);
                    TextRenderer.DrawText(g, rows[i][0], Theme.Body, new Rectangle(x, y, colW / 2, Theme.S(24)), Theme.TextDim, Gfx.L);
                    TextRenderer.DrawText(g, rows[i][1], Theme.Body, new Rectangle(x + colW / 2 - Theme.S(20), y, colW / 2, Theme.S(24)), Theme.Text, Gfx.L);
                }
        }
    }

    /// <summary>Raw Input ile fare raporlama hızını (Hz) ölçen alan.</summary>
    public class MouseRateArea : Control
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint count, uint size);

        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch sw = Stopwatch.StartNew();
        readonly Queue<long> events = new Queue<long>();
        double current, max;
        readonly List<double> samples = new List<double>();
        bool registered;
        PointF trail = PointF.Empty;

        public MouseRateArea()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Cross;
            timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (s, e) => Calc();
        }

        public void Start()
        {
            if (!IsHandleCreated) CreateControl();
            if (!registered)
            {
                var dev = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0, Target = Handle } };
                registered = RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
            timer.Start();
        }

        public void Stop()
        {
            timer.Stop();
            if (registered)
            {
                var dev = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 1, Target = IntPtr.Zero } }; // RIDEV_REMOVE
                RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
                registered = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF) // WM_INPUT
            {
                var p = PointToClient(Cursor.Position);
                if (ClientRectangle.Contains(p)) { events.Enqueue(sw.ElapsedTicks); trail = p; }
            }
            base.WndProc(ref m);
        }

        void Calc()
        {
            long now = sw.ElapsedTicks, win = Stopwatch.Frequency / 2;
            while (events.Count > 0 && now - events.Peek() > win) events.Dequeue();
            if (events.Count > 20)
            {
                current = events.Count / 0.5;
                max = Math.Max(max, current);
                samples.Add(current);
                if (samples.Count > 50) samples.RemoveAt(0);
            }
            else current = 0;
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { max = 0; samples.Clear(); base.OnMouseDoubleClick(e); }

        static string Class(double hz)
        {
            if (hz <= 0) return "";
            int[] std = { 125, 250, 500, 1000, 2000, 4000, 8000 };
            int best = std.OrderBy(s => Math.Abs(s - hz)).First();
            return "≈ " + best + " Hz sınıfı fare";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, Theme.Sf(10), Theme.Elevated);
            using (var path = Gfx.Round(r, Theme.Sf(10))) using (var pen = new Pen(Theme.Border) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
            if (current > 0) using (var b = new SolidBrush(Color.FromArgb(120, Theme.Accent))) g.FillEllipse(b, trail.X - 6, trail.Y - 6, 12, 12);
            g.SmoothingMode = SmoothingMode.None;
            using (var big = new Font("Segoe UI Semibold", 26f))
                TextRenderer.DrawText(g, current > 0 ? current.ToString("0") + " Hz" : "— Hz", big, new Rectangle(0, Theme.S(20), Width, Theme.S(56)), current > 0 ? Theme.Accent : Theme.TextFaint, Gfx.C);
            double avg = samples.Count > 0 ? samples.Average() : 0;
            TextRenderer.DrawText(g, "En yüksek: " + (max > 0 ? max.ToString("0") + " Hz" : "—") + "     Ortalama: " + (avg > 0 ? avg.ToString("0") + " Hz" : "—"),
                Theme.Body, new Rectangle(0, Theme.S(82), Width, Theme.S(22)), Theme.Text, Gfx.C);
            TextRenderer.DrawText(g, max > 0 ? Class(max) : "Fareyi bu kutunun içinde hızlı ve sürekli hareket ettirin", Theme.Small,
                new Rectangle(0, Theme.S(106), Width, Theme.S(20)), max > 0 ? Theme.Good : Theme.TextDim, Gfx.C);
            TextRenderer.DrawText(g, "Sıfırlamak için çift tıklayın", Theme.Small, new Rectangle(0, Height - Theme.S(28), Width, Theme.S(20)), Theme.TextFaint, Gfx.C);
        }
    }

    /// <summary>Tam ekran ölü piksel testi.</summary>
    public class PixelTestForm : Form
    {
        static readonly Color[] colors = { Color.Black, Color.White, Color.Red, Color.Lime, Color.Blue, Color.FromArgb(128, 128, 128), Color.Cyan, Color.Magenta, Color.Yellow };
        static readonly string[] names = { "Siyah — parlayan noktalar takılı pikseldir, kenarlarda ışık sızması kontrol edin", "Beyaz — siyah noktalar ölü pikseldir", "Kırmızı", "Yeşil", "Mavi", "Gri — renk tekdüzeliği (lekelenme / bantlanma)", "Camgöbeği", "Macenta", "Sarı" };
        int idx;
        readonly System.Windows.Forms.Timer hintTimer;
        bool showHint = true;

        public PixelTestForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            StartPosition = FormStartPosition.Manual;
            var sc = Screen.FromPoint(Cursor.Position).Bounds;
            Bounds = sc;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Cursor.Hide();
            hintTimer = new System.Windows.Forms.Timer { Interval = 3500 };
            hintTimer.Tick += (s, e) => { showHint = false; hintTimer.Stop(); Invalidate(); };
            hintTimer.Start();
            BackColor = colors[0];
        }

        void Go(int d)
        {
            idx = (idx + d + colors.Length) % colors.Length;
            BackColor = colors[idx];
            showHint = true; hintTimer.Stop(); hintTimer.Start();
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e) { Go(e.Button == MouseButtons.Right ? -1 : 1); base.OnMouseClick(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) Go(-1);
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Go(1);
            base.OnKeyDown(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { Cursor.Show(); base.OnFormClosed(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!showHint) return;
            var g = e.Graphics;
            string t = (idx + 1) + "/" + colors.Length + "  •  " + names[idx] + "\nTıkla / → : sonraki    Sağ tık / ← : önceki    Esc : çıkış";
            var sz = TextRenderer.MeasureText(t, Theme.Body);
            var r = new Rectangle((Width - sz.Width) / 2 - 20, Height - sz.Height - 80, sz.Width + 40, sz.Height + 24);
            using (var b = new SolidBrush(Color.FromArgb(20, 20, 24))) g.FillRectangle(b, r);
            TextRenderer.DrawText(g, t, Theme.Body, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Takılı piksel onarıcı: sürüklenebilir, hızla renk değiştiren küçük pencere.</summary>
    public class PixelFixerForm : Form
    {
        readonly System.Windows.Forms.Timer t;
        readonly Random rnd = new Random();
        static readonly Brush[] Pal = { Brushes.Red, Brushes.Lime, Brushes.Blue, Brushes.White, Brushes.Black };
        Point drag;
        int mode;

        public PixelFixerForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = true;
            Text = "Takılı Piksel Onarıcı";
            Size = new Size(Theme.S(160), Theme.S(160));
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            t = new System.Windows.Forms.Timer { Interval = 16 };
            t.Tick += (s, e) => { mode++; Invalidate(); };
            t.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            drag = e.Location;
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Location = new Point(Location.X + e.X - drag.X, Location.Y + e.Y - drag.Y);
            base.OnMouseMove(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int s = Math.Max(Theme.S(40), Math.Min(Theme.S(600), Width + Math.Sign(e.Delta) * Theme.S(20)));
            Size = new Size(s, s);
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int cell = Math.Max(2, Theme.S(4));
            for (int y = 0; y < Height; y += cell)
                for (int x = 0; x < Width; x += cell)
                    g.FillRectangle(Pal[rnd.Next(Pal.Length)], x, y, cell, cell);
            if (mode % 120 < 60)
                TextRenderer.DrawText(g, "Sürükle • Tekerlek: boyut • Sağ tık: kapat", Theme.Tiny, new Rectangle(0, Height - Theme.S(20), Width, Theme.S(18)), Color.White, Gfx.C);
        }
    }
}
