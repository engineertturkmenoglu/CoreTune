using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace CoreTune
{
    public class WidgetPage : PageBase
    {
        public override string PageTitle { get { return "Widget & Uyarılar"; } }
        public override string PageSubtitle { get { return "Görev çubuğunda saatin yanında CPU / GPU / RAM kullanımı ve aşırı ısınma uyarıları"; } }

        Card wCard, aCard;
        OptionRow oEnabled, oHideFs, oAlerts;
        ComboBox cbMode, cbSize, cbCpu, cbGpu;
        readonly List<CheckRow> items = new List<CheckRow>();
        WidgetPreview preview;
        TextBlock wInfo, aInfo;
        FlatButton bTest;
        System.Windows.Forms.Timer timer;

        public WidgetPage()
        {
            wCard = new Card { Title = "Görev Çubuğu Widget'ı", Subtitle = "her zaman üstte, tıklamaları engellemez" };
            oEnabled = new OptionRow("Widget'ı göster", "Görev çubuğunda, saatin solunda canlı değerler görünür. CoreTune tepsideyken de çalışır.",
                () => WidgetConfig.Enabled, v => { WidgetConfig.Enabled = v; TaskbarWidget.Apply(); }) { First = true, BackColor = Theme.Card };
            oHideFs = new OptionRow("Tam ekran oyun / videoda gizle", "Bir uygulama tam ekrandayken widget otomatik gizlenir.",
                () => WidgetConfig.HideInFullscreen, v => WidgetConfig.HideInFullscreen = v) { BackColor = Theme.Card };
            cbMode = Combo(new[] { "Görev çubuğunda (saatin solunda)", "Sağ alt köşede (görev çubuğunun üstünde)" }, WidgetConfig.Mode, i => WidgetConfig.Mode = i);
            cbSize = Combo(new[] { "Küçük", "Orta", "Büyük" }, WidgetConfig.SizeIdx, i => WidgetConfig.SizeIdx = i);
            var sel = WidgetConfig.Items;
            foreach (var a in WidgetConfig.AllItems)
            {
                var c = new CheckRow(a[1], "", sel.Contains(a[0])) { First = true, Tag = a[0], BackColor = Theme.Card, Height = Theme.S(38) };
                c.CheckedChanged += (s, e) => { WidgetConfig.Items = items.Where(x => x.Checked).Select(x => (string)x.Tag).ToList(); Changed(); };
                items.Add(c);
            }
            preview = new WidgetPreview();
            wInfo = new TextBlock("Widget ayrı, çok küçük bir penceredir: görev çubuğunun üzerine çizilir, tıklamaları alttaki simgelere geçirir ve " +
                "CPU kullanımı neredeyse sıfırdır. Görev çubuğu açık temadaysa yazılar otomatik koyu renge döner. Windows ile başlatma için ‘Oyunlar & FPS → Arka Planda Çalışma’.") { Font = Theme.Small };
            var l1 = new TextBlock("Konum") { Font = Theme.Small, Wrap = false };
            var l2 = new TextBlock("Boyut") { Font = Theme.Small, Wrap = false };
            var l3 = new TextBlock("Gösterilecek değerler (2 satır halinde dizilir)") { Font = Theme.Small, Wrap = false };
            wCard.Controls.AddRange(new Control[] { oEnabled, oHideFs, cbMode, cbSize, preview, wInfo, l1, l2, l3 });
            wCard.Controls.AddRange(items.ToArray());
            wCard.Arrange = () =>
            {
                int p = wCard.Pad, y = wCard.HeaderHeight - Theme.S(6), w = wCard.Width - p * 2;
                oEnabled.SetBounds(1, y, wCard.Width - 2, oEnabled.Height); y += oEnabled.Height;
                oHideFs.SetBounds(1, y, wCard.Width - 2, oHideFs.Height); y += oHideFs.Height + Theme.S(8);
                int cw = (w - Theme.S(12)) * 2 / 3, sw2 = w - Theme.S(12) - cw;
                l1.SetBounds(p, y, cw, Theme.S(20)); l2.SetBounds(p + cw + Theme.S(12), y, sw2, Theme.S(20)); y += Theme.S(22);
                cbMode.SetBounds(p, y, cw, cbMode.Height); cbSize.SetBounds(p + cw + Theme.S(12), y, sw2, cbSize.Height); y += cbMode.Height + Theme.S(14);
                preview.SetBounds(p, y, w, Theme.S(64)); y += Theme.S(76);
                l3.SetBounds(p, y, w, Theme.S(20)); y += Theme.S(22);
                int ic = 3, iw = w / ic;
                for (int i = 0; i < items.Count; i++) items[i].SetBounds(p - Theme.S(18) + (i % ic) * iw, y + (i / ic) * items[i].Height, iw + Theme.S(18), items[i].Height);
                y += ((items.Count + ic - 1) / ic) * Theme.S(38) + Theme.S(8);
                wInfo.SetBounds(p, y, w, wInfo.MeasureHeight(w));
            };
            Controls.Add(wCard);

            aCard = new Card { Title = "Sıcaklık Uyarıları", Subtitle = "aşırı ısınmayı oyun sırasında bile fark edin" };
            oAlerts = new OptionRow("Uyarıları aç", "Sıcaklık eşiği 10 saniye boyunca aşılırsa Windows bildirimi gösterilir (en fazla 5 dakikada bir).",
                () => Alerts.Enabled, v => Alerts.Enabled = v) { First = true, BackColor = Theme.Card };
            var cpuOpts = Enumerable.Range(0, 6).Select(i => 75 + i * 5).ToArray();
            var gpuOpts = Enumerable.Range(0, 6).Select(i => 70 + i * 5).ToArray();
            cbCpu = Combo(cpuOpts.Select(x => x + " °C").ToArray(), Array.IndexOf(cpuOpts, Alerts.CpuLimit) < 0 ? 3 : Array.IndexOf(cpuOpts, Alerts.CpuLimit), i => Alerts.CpuLimit = cpuOpts[i]);
            var gpuIdx = Array.IndexOf(gpuOpts, Alerts.GpuLimit);
            cbGpu = Combo(gpuOpts.Select(x => x + " °C").ToArray(), gpuIdx < 0 ? 3 : gpuIdx, i => Alerts.GpuLimit = gpuOpts[i]);
            var lc = new TextBlock("CPU eşiği") { Font = Theme.Small, Wrap = false };
            var lg = new TextBlock("GPU eşiği") { Font = Theme.Small, Wrap = false };
            bTest = new FlatButton("Deneme bildirimi göster", false, "");
            bTest.Click += (s, e) =>
            {
                var mf = FindForm() as MainForm;
                if (mf != null) mf.Balloon("CoreTune uyarı testi", "Uyarılar böyle görünecek. CPU eşiği " + Alerts.CpuLimit + " °C, GPU eşiği " + Alerts.GpuLimit + " °C.");
            };
            aInfo = new TextBlock("Önerilen eşikler: AMD Ryzen 7000 için 90 °C (95 °C'de hızını düşürür), Intel için 90-95 °C, ekran kartları için 83-85 °C. " +
                "CPU uyarısı için gerçek sensör desteği önerilir (Ekran Göstergesi sekmesi).") { Font = Theme.Small };
            aCard.Controls.AddRange(new Control[] { oAlerts, cbCpu, cbGpu, lc, lg, bTest, aInfo });
            aCard.Arrange = () =>
            {
                int p = aCard.Pad, y = aCard.HeaderHeight - Theme.S(6), w = aCard.Width - p * 2;
                oAlerts.SetBounds(1, y, aCard.Width - 2, oAlerts.Height); y += oAlerts.Height + Theme.S(8);
                int hw = (w - Theme.S(12)) / 2;
                lc.SetBounds(p, y, hw, Theme.S(20)); lg.SetBounds(p + hw + Theme.S(12), y, hw, Theme.S(20)); y += Theme.S(22);
                cbCpu.SetBounds(p, y, hw, cbCpu.Height); cbGpu.SetBounds(p + hw + Theme.S(12), y, hw, cbGpu.Height); y += cbCpu.Height + Theme.S(14);
                bTest.Location = new Point(p, y); y += bTest.Height + Theme.S(10);
                aInfo.SetBounds(p, y, w, aInfo.MeasureHeight(w));
            };
            Controls.Add(aCard);

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (s, e) => preview.Invalidate();
        }

        ComboBox Combo(string[] opts, int sel, Action<int> set)
        {
            var cb = DarkInput.Combo(false);
            cb.Items.AddRange(opts);
            cb.SelectedIndex = Math.Max(0, Math.Min(opts.Length - 1, sel));
            cb.SelectedIndexChanged += (s, e) => { set(cb.SelectedIndex); Changed(); };
            return cb;
        }

        void Changed() { preview.Invalidate(); TaskbarWidget.Apply(); }

        public override void Activated()
        {
            oEnabled.RefreshState(); oHideFs.RefreshState(); oAlerts.RefreshState();
            timer.Start();
        }

        public override void Deactivated() { timer.Stop(); }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int lw = (W - Gap) * 58 / 100, rw = W - Gap - lw;
            int wh = wCard.HeaderHeight + Theme.S(124) + Theme.S(8) + Theme.S(22) + Theme.S(46) + Theme.S(76) + Theme.S(22) + ((items.Count + 2) / 3) * Theme.S(38) + Theme.S(8) + wInfo.MeasureHeight(lw - Theme.S(36)) + Theme.S(12);
            int ah = aCard.HeaderHeight + Theme.S(62) + Theme.S(8) + Theme.S(22) + Theme.S(40) + Theme.S(46) + aInfo.MeasureHeight(rw - Theme.S(36)) + Theme.S(14);
            Place(wCard, x, y, lw, wh);
            Place(aCard, x + lw + Gap, y, rw, ah);
            return y + Math.Max(wh, ah);
        }
    }

    /// <summary>Örnek görev çubuğu üzerinde widget önizlemesi.</summary>
    public class WidgetPreview : Control
    {
        public WidgetPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            bool light = WidgetRenderer.LightTaskbar();
            int h = Theme.S(48), top = (Height - h) / 2;
            var bar = new Rectangle(0, top, Width, h);
            using (var b = new SolidBrush(light ? Color.FromArgb(238, 240, 244) : Color.FromArgb(28, 30, 36))) g.FillRectangle(b, bar);
            Color fg = light ? Color.FromArgb(30, 30, 30) : Color.White;
            // saat
            string t1 = DateTime.Now.ToString("HH:mm"), t2 = DateTime.Now.ToString("dd.MM.yyyy");
            int cw = Theme.S(80), cx = Width - cw - Theme.S(8);
            TextRenderer.DrawText(g, t1, Theme.Small, new Rectangle(cx, top + Theme.S(6), cw, Theme.S(18)), fg, Gfx.C);
            TextRenderer.DrawText(g, t2, Theme.Small, new Rectangle(cx, top + Theme.S(24), cw, Theme.S(18)), fg, Gfx.C);
            // tepsi simgeleri
            int ix = cx - Theme.S(8);
            foreach (var gl in new[] { "", "", "" })
            {
                ix -= Theme.S(26);
                TextRenderer.DrawText(g, gl, Theme.IconSmall, new Rectangle(ix, top, Theme.S(26), h), fg, Gfx.C);
            }
            // ortadaki uygulama simgeleri
            for (int i = 0; i < 5; i++)
            {
                var r = new Rectangle(Width / 2 - Theme.S(110) + i * Theme.S(44), top + Theme.S(8), Theme.S(32), Theme.S(32));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.FillRound(g, r, Theme.Sf(6), light ? Color.FromArgb(205, 210, 220) : Color.FromArgb(55, 60, 72));
                g.SmoothingMode = SmoothingMode.None;
            }
            using (var bmp = WidgetRenderer.Render(HwMonitor.Latest, h, light))
                g.DrawImageUnscaled(bmp, ix - bmp.Width - Theme.S(6), top);
        }
    }
}
