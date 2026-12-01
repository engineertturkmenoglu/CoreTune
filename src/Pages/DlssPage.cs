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
    /// DLSS sekmesi: ekran kartının hangi DLSS özelliklerini desteklediği, DLSS için gereken Windows ayarları
    /// ve yüklü oyunlardaki DLSS / FSR / XeSS kütüphanelerinin sürümleri. Yalnızca okur; oyun dosyalarını değiştirmez.
    /// </summary>
    public class DlssPage : PageBase
    {
        public override string PageTitle { get { return "DLSS & Upscaler"; } }
        public override string PageSubtitle { get { return "Ekran kartınızın DLSS desteği ve oyunlarınızdaki DLSS / FSR / XeSS sürümleri"; } }

        Card gpuCard, gamesCard;
        StatStrip strip;
        TextBlock gpuNote, gamesHint;
        FlatButton bApp, bDriver, bScan, bFolder, bFilter;
        TweakListCard tweakCard;
        ListView lv;
        bool loadStarted, scanStarted, scanning, onlyDlss = true;
        List<Dlss.GameResult> results = new List<Dlss.GameResult>();
        DriverCheck.Info driver;

        public DlssPage()
        {
            // ---- 1) Ekran kartı desteği ----
            gpuCard = new Card { Title = "Ekran Kartınız ve DLSS", Subtitle = "okunuyor…" };
            strip = new StatStrip { BackColor = Theme.Card };
            strip.Labels = new[] { "Süper Çözünürlük", "Ray Reconstruction", "Frame Generation", "Çoklu Kare Üretimi", "DLSS 5" };
            strip.Values = new[] { "…", "…", "…", "…", "…" };
            gpuNote = new TextBlock("") { Font = Theme.Small };
            bApp = new FlatButton("NVIDIA App'i Aç", true, "");
            bApp.Click += (s, e) => OpenNvidiaApp();
            bDriver = new FlatButton("Sürücü Sayfası", false, "");
            bDriver.Click += (s, e) => { var i = driver ?? DriverCheck.Get(); Shell.Open(i.Url != "" ? i.Url : "https://www.nvidia.com/tr-tr/drivers/"); };
            gpuCard.Controls.AddRange(new Control[] { strip, gpuNote, bApp, bDriver });
            gpuCard.Arrange = () =>
            {
                int p = gpuCard.Pad, w = gpuCard.Width - p * 2, y = gpuCard.HeaderHeight - Theme.S(4);
                strip.SetBounds(p, y, w, Theme.S(64));
                y += Theme.S(76);
                int nh = gpuNote.MeasureHeight(w);
                gpuNote.SetBounds(p, y, w, nh);
                y += nh + Theme.S(10);
                bApp.Location = new Point(p, y);
                bDriver.Location = new Point(bApp.Right + Theme.S(10), y);
            };
            Controls.Add(gpuCard);

            // ---- 2) Windows ayarları (mevcut ayar motoru: yedekler, geri alınabilir) ----
            var ids = new[] { "hags", "game_mode" };
            tweakCard = new TweakListCard("DLSS İçin Windows Ayarları", "Frame Generation için HAGS açık olmalı",
                ids.Select(id => TweakEngine.All.FirstOrDefault(t => t.Id == id)).Where(t => t != null));
            Controls.Add(tweakCard);

            // ---- 3) Oyunlardaki kütüphaneler ----
            gamesCard = new Card { Title = "Oyunlarınızdaki DLSS Sürümleri", Subtitle = "Steam, Epic ve oyun profilleriniz" };
            lv = new DarkListView
            {
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.Body,
                OwnerDraw = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
            };
            lv.Columns.Add("Oyun", 240);
            lv.Columns.Add("Kaynak", 80);
            lv.Columns.Add("Süper Çözünürlük", 170);
            lv.Columns.Add("Frame Gen", 160);
            lv.Columns.Add("Ray Recon.", 150);
            lv.Columns.Add("Diğer", 200);
            lv.DrawColumnHeader += (s, e) =>
            {
                using (var b = new SolidBrush(Theme.Elevated)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.BodyBold, new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), Theme.TextDim, Gfx.L);
            };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += (s, e) =>
            {
                bool sel = e.Item.Selected;
                using (var b = new SolidBrush(sel ? Color.FromArgb(0, 70, 95) : (e.ItemIndex % 2 == 0 ? Theme.Card : Color.FromArgb(26, 30, 41))))
                    e.Graphics.FillRectangle(b, e.Bounds);
                var r = e.Item.Tag as Dlss.GameResult;
                Color c = Theme.Text;
                string t = e.SubItem.Text;
                if (e.ColumnIndex == 1 || e.ColumnIndex == 5) c = Theme.TextDim;
                else if (e.ColumnIndex >= 2) c = t == "—" ? Theme.TextFaint : (e.ColumnIndex == 3 ? Theme.Accent2 : Theme.Good);
                else if (r != null && !r.HasDlss) c = Theme.TextDim;
                TextRenderer.DrawText(e.Graphics, t, e.ColumnIndex == 0 ? Theme.BodyBold : Theme.Body,
                    new Rectangle(e.Bounds.X + Theme.S(6), e.Bounds.Y, e.Bounds.Width - Theme.S(8), e.Bounds.Height), c, Gfx.L);
            };
            lv.SelectedIndexChanged += (s, e) => UpdateButtons();
            lv.DoubleClick += (s, e) => OpenFolder();
            lv.HandleCreated += (s, e) => Native.DarkScroll(lv);
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, Theme.S(30)) };

            bScan = new FlatButton("Oyunları Tara", true, "");
            bScan.Width = Theme.S(170);
            bScan.Click += (s, e) => StartScan();
            bFolder = new FlatButton("DLSS Dosyasının Konumu", false, "");
            bFolder.Click += (s, e) => OpenFolder();
            bFilter = new FlatButton("Tüm Oyunları Göster", false, "");
            bFilter.Width = Theme.S(210);
            bFilter.Click += (s, e) => { onlyDlss = !onlyDlss; Fill(); };
            gamesHint = new TextBlock(
                "Sürümler oyun klasöründeki DLSS dosyalarından okunur (nvngx_dlss / dlssg / dlssd). CoreTune bu dosyaları değiştirmez ve oyuna enjekte etmez; " +
                "böylece Vanguard / EasyAntiCheat / BattlEye gibi hile korumalarıyla sorun çıkmaz. " +
                "Bir oyunda daha yeni DLSS modelini kullanmak için NVIDIA App → Grafik → oyun → DLSS Override'ı kullanın. " +
                "DLSS 5 yalnızca oyun geliştiricisi desteği ekledikten sonra (oyun güncellemesiyle) çalışır.") { Font = Theme.Small };

            gamesCard.Controls.AddRange(new Control[] { bScan, bFolder, bFilter, lv, gamesHint });
            gamesCard.Arrange = () =>
            {
                int p = gamesCard.Pad, y = gamesCard.HeaderHeight - Theme.S(4), w = gamesCard.Width - p * 2;
                int x = p;
                foreach (var b in new[] { bScan, bFolder, bFilter }) { b.Location = new Point(x, y); x += b.Width + Theme.S(10); }
                y += bScan.Height + Theme.S(12);
                int hh = gamesHint.MeasureHeight(w);
                lv.SetBounds(p, y, w, gamesCard.Height - y - hh - Theme.S(26));
                gamesHint.SetBounds(p, lv.Bottom + Theme.S(10), w, hh);
                if (lv.Columns.Count == 6)
                {
                    int[] fixedW = { 0, Theme.S(80), Theme.S(170), Theme.S(150), Theme.S(140), Theme.S(150) };
                    for (int i = 1; i < 6; i++) lv.Columns[i].Width = fixedW[i];
                    lv.Columns[0].Width = Math.Max(Theme.S(180), lv.ClientSize.Width - fixedW.Sum());
                }
            };
            Controls.Add(gamesCard);
            UpdateButtons();
        }

        public override void Activated()
        {
            tweakCard.RefreshStates();
            if (!loadStarted)
            {
                loadStarted = true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (!SysInfo.Loaded) SysInfo.Load();
                    var sup = Dlss.Support();
                    var drv = DriverCheck.Get();
                    Ui(() => FillSupport(sup, drv));
                });
            }
            if (!scanStarted) StartScan();
        }

        protected override int Arrange(int width)
        {
            int W = width - M * 2, y = Theme.S(2);
            int w = W - gpuCard.Pad * 2;
            int gh = gpuCard.HeaderHeight - Theme.S(4) + Theme.S(76) + gpuNote.MeasureHeight(Math.Max(100, w)) + Theme.S(10) + bApp.Height + Theme.S(18);
            Place(gpuCard, M, y, W, gh);
            y += gh + Gap;
            Place(tweakCard, M, y, W, tweakCard.PreferredHeight);
            y += tweakCard.PreferredHeight + Gap;
            int lh = Math.Max(Theme.S(460), ClientSize.Height - Theme.S(40));
            Place(gamesCard, M, y, W, lh);
            y += lh;
            return y;
        }

        // ---------- ekran kartı ----------
        void FillSupport(Dlss.GpuSupport s, DriverCheck.Info d)
        {
            driver = d;
            Func<bool, string> yn = b => b ? "Destekli" : "Yok";
            strip.Values = new[] { yn(s.SuperRes), yn(s.RayRecon), yn(s.FrameGen), yn(s.MultiFrameGen), yn(s.Dlss5) };
            strip.Colors = new[] { s.SuperRes, s.RayRecon, s.FrameGen, s.MultiFrameGen, s.Dlss5 }.Select(b => b ? Theme.Good : Theme.TextFaint).ToArray();
            string gpu = string.IsNullOrEmpty(s.Gpu) ? "Bilinmiyor" : s.Gpu.Replace("NVIDIA ", "");
            string drvText = "";
            if (d != null && d.Vendor == "NVIDIA" && d.Friendly != "")
                drvText = "  •  sürücü " + d.Friendly + (d.AgeDays >= 0 ? " (" + d.AgeDays + " gün önce)" : "");
            gpuCard.Subtitle = gpu + drvText;
            string note = s.Note;
            if (d != null && d.Vendor == "NVIDIA" && d.AgeDays > 90)
                note += "  Sürücünüz " + d.AgeDays + " günlük: yeni DLSS modelleri ve DLSS Override yeni sürücülerle gelir, güncellemeniz önerilir.";
            gpuNote.Text = note;
            gpuNote.Color = s.RtxGen == 0 ? Theme.Warn : Theme.TextDim;
            bool nv = s.Vendor == "NVIDIA";
            bApp.Visible = nv; bDriver.Visible = nv;
            bApp.Text = d != null && d.AppPath != "" ? "NVIDIA App'i Aç" : "NVIDIA App'i İndir";
            bApp.AutoWidth();
            strip.Invalidate(); gpuCard.Invalidate();
            PerformLayout();
        }

        void OpenNvidiaApp()
        {
            var d = driver ?? DriverCheck.Get();
            if (d.AppPath != "") Shell.Open(d.AppPath);
            else Shell.Open("https://www.nvidia.com/tr-tr/software/nvidia-app/");
        }

        // ---------- oyun taraması ----------
        void StartScan()
        {
            if (scanning) return;
            scanning = scanStarted = true;
            bScan.Enabled = false;
            bScan.Text = "Taranıyor…";
            gamesCard.Subtitle = "oyun klasörleri taranıyor…";
            gamesCard.Invalidate();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<Dlss.GameResult> list = null;
                try { list = Dlss.ScanGames(m => Status(m)); } catch (Exception ex) { Status("DLSS taraması başarısız: " + ex.Message); }
                Ui(() =>
                {
                    scanning = false;
                    bScan.Enabled = true;
                    bScan.Text = "Yeniden Tara";
                    if (list != null) results = list;
                    Fill();
                    int n = results.Count(r => r.HasDlss);
                    Status("DLSS taraması bitti: " + results.Count + " oyun, " + n + " tanesinde DLSS var.");
                });
            });
        }

        static string Cell(Dlss.Lib l)
        {
            if (l == null) return "—";
            string gen = Dlss.Generation(l);
            return l.Version != "" ? gen + "  (" + l.Version + ")" : gen;
        }

        void Fill()
        {
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (var r in results.Where(x => !onlyDlss || x.HasDlss))
            {
                var other = new List<string>();
                if (r.Libs.ContainsKey(Dlss.Kind.Fsr)) other.Add("FSR");
                if (r.Libs.ContainsKey(Dlss.Kind.Xess)) other.Add(Dlss.Generation(r.Get(Dlss.Kind.Xess)));
                if (r.Libs.ContainsKey(Dlss.Kind.Streamline)) other.Add("Streamline");
                var it = new ListViewItem(new[] {
                    r.Name, r.Source,
                    Cell(r.Get(Dlss.Kind.SuperRes)), Cell(r.Get(Dlss.Kind.FrameGen)), Cell(r.Get(Dlss.Kind.RayRecon)),
                    other.Count == 0 ? "—" : string.Join(", ", other.ToArray()) });
                it.Tag = r;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
            int dl = results.Count(r => r.HasDlss), fg = results.Count(r => r.Libs.ContainsKey(Dlss.Kind.FrameGen));
            gamesCard.Subtitle = results.Count + " oyun tarandı  •  " + dl + " DLSS  •  " + fg + " Frame Generation";
            bFilter.Text = onlyDlss ? "Tüm Oyunları Göster" : "Yalnızca DLSS'li Oyunlar";
            if (lv.Items.Count == 0 && results.Count > 0 && onlyDlss)
                gamesCard.Subtitle += "  •  DLSS'li oyun bulunamadı";
            gamesCard.Invalidate(); bFilter.Invalidate();
            UpdateButtons();
        }

        Dlss.GameResult Selected { get { return lv.SelectedItems.Count > 0 ? lv.SelectedItems[0].Tag as Dlss.GameResult : null; } }

        void UpdateButtons()
        {
            var r = Selected;
            bFolder.Enabled = r != null;
            bFolder.Text = r != null && r.HasDlss ? "DLSS Dosyasının Konumu" : "Oyun Klasörünü Aç";
            bFolder.AutoWidth();
            if (gamesCard != null) gamesCard.PerformLayout();
        }

        void OpenFolder()
        {
            var r = Selected;
            if (r == null) return;
            var l = r.Get(Dlss.Kind.SuperRes) ?? r.Get(Dlss.Kind.FrameGen) ?? r.Get(Dlss.Kind.RayRecon) ?? r.Libs.Values.FirstOrDefault();
            if (l != null && File.Exists(l.Path)) Shell.Open("explorer.exe", "/select,\"" + l.Path + "\"");
            else if (Directory.Exists(r.Dir)) Shell.Open("explorer.exe", "\"" + r.Dir + "\"");
        }
    }
}
