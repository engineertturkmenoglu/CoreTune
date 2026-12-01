using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>Tek bir ayar satırı: başlık, açıklama, rozetler ve aç/kapa anahtarı.</summary>
    public class TweakRow : Control
    {
        public readonly Tweak Tweak;
        public readonly ToggleSwitch Toggle;
        public bool First;

        public TweakRow(Tweak t)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Tweak = t;
            Height = Theme.S(68);
            Toggle = new ToggleSwitch();
            Controls.Add(Toggle);
            Toggle.CheckedChanged += (s, e) => OnToggled();
            if (!t.Available) Toggle.Enabled = false;
            InfoBtn = new FlatButton("", false, "") { Width = Theme.S(36), Height = Theme.S(32) };
            InfoBtn.Click += (s, e) => { using (var d = new TweakInfoDialog(Tweak, false)) d.ShowDialog(FindForm()); };
            Controls.Add(InfoBtn);
        }

        public readonly FlatButton InfoBtn;

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Toggle == null || InfoBtn == null) return;
            Toggle.Location = new Point(Width - Toggle.Width - Theme.S(18), (Height - Toggle.Height) / 2);
            InfoBtn.Location = new Point(Toggle.Left - Theme.S(12) - InfoBtn.Width, (Height - InfoBtn.Height) / 2);
        }

        public void RefreshState()
        {
            Toggle.Checked = Tweak.IsApplied();
            Invalidate();
        }

        void OnToggled()
        {
            bool on = Toggle.Checked;
            if (!Native.IsAdmin() && Tweak.Values.Any(v => v.Hive == Microsoft.Win32.RegistryHive.LocalMachine))
            {
                MessageBox.Show("Bu ayar yönetici izni gerektirir. CoreTune'u 'Yönetici olarak çalıştır' ile açın.", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RefreshState();
                return;
            }
            // Açmadan önce kullanıcıya ne yapılacağını ve nedenini göster
            if (on && Settings.Bool("confirmTweaks", true))
            {
                using (var d = new TweakInfoDialog(Tweak, true))
                {
                    var r = d.ShowDialog(FindForm());
                    if (d.DontAskAgain) Settings.Set("confirmTweaks", false);
                    if (r != DialogResult.OK) { RefreshState(); return; }
                }
            }
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                if (on) TweakEngine.Apply(Tweak); else TweakEngine.Revert(Tweak);
                MainForm.Status((on ? "Uygulandı: " : "Geri alındı: ") + Tweak.Title + (Tweak.Restart ? "  (etkili olması için yeniden başlatın)" : ""));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ayar uygulanamadı:\n" + ex.Message, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor.Current = Cursors.Default; }
            RefreshState();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            int pad = Theme.S(18);
            if (!First) using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, pad, 0, Width - pad, 0);
            int textW = Width - pad * 2 - Toggle.Width - Theme.S(70);
            var tsz = TextRenderer.MeasureText(Tweak.Title, Theme.BodyBold);
            TextRenderer.DrawText(g, Tweak.Title, Theme.BodyBold, new Rectangle(pad, Theme.S(11), textW, Theme.S(22)), Theme.Text, Gfx.L);
            int px = pad + Math.Min(tsz.Width, textW) + Theme.S(6);
            int py = Theme.S(13);
            if (Tweak.Recommended) { Gfx.Pill(g, "ÖNERİLEN", Theme.Accent, px, py); px += Gfx.PillWidth("ÖNERİLEN") + Theme.S(6); }
            if (Tweak.Restart) { Gfx.Pill(g, "YENİDEN BAŞLATMA", Theme.Warn, px, py); px += Gfx.PillWidth("YENİDEN BAŞLATMA") + Theme.S(6); }
            if (Tweak.Caution) { Gfx.Pill(g, "DURUMA GÖRE", Theme.Accent2, px, py); px += Gfx.PillWidth("DURUMA GÖRE") + Theme.S(6); }
            if (Tweak.AffectsWindowsLook) Gfx.Pill(g, "WINDOWS GÖRÜNÜMÜ", Theme.TextDim, px, py);
            string desc = Tweak.Available ? Tweak.Desc : "Bu sistemde uygulanabilir değil.";
            TextRenderer.DrawText(g, desc, Theme.Small, new Rectangle(pad, Theme.S(34), textW, Theme.S(32)), Theme.TextDim,
                TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Bir grup ayar satırını içeren kart.</summary>
    public class TweakListCard : Card
    {
        public readonly List<TweakRow> Rows = new List<TweakRow>();

        public TweakListCard(string title, string subtitle, IEnumerable<Tweak> tweaks)
        {
            Title = title;
            Subtitle = subtitle;
            foreach (var t in tweaks)
            {
                var r = new TweakRow(t) { First = Rows.Count == 0 };
                Rows.Add(r);
                Controls.Add(r);
            }
            Arrange = () =>
            {
                int y = HeaderHeight - Theme.S(6);
                foreach (var r in Rows) { r.SetBounds(1, y, Width - 2, r.Height); y += r.Height; }
            };
        }

        public int PreferredHeight { get { return HeaderHeight - Theme.S(6) + Rows.Sum(r => r.Height) + Theme.S(8); } }

        public void RefreshStates() { foreach (var r in Rows) r.RefreshState(); }
    }

    /// <summary>Güç planı kutucuğu.</summary>
    public class PlanButton : Control
    {
        public PowerPlan Plan;
        bool hover;

        public PlanButton(PowerPlan p)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Plan = p;
            Cursor = Cursors.Hand;
            Size = new Size(Theme.S(230), Theme.S(62));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, Theme.Sf(10), Plan.Active ? Color.FromArgb(0, 60, 80) : (hover ? Theme.Hover : Theme.Elevated));
            if (Plan.Active)
            {
                using (var p = Gfx.Round(r, Theme.Sf(10))) using (var pen = new Pen(Theme.Accent, Theme.Sf(1.5f))) g.DrawPath(pen, p);
            }
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, PowerPlans.Glyph(Plan), Theme.IconFont, new Rectangle(Theme.S(12), 0, Theme.S(30), Height), Plan.Active ? Theme.Accent : Theme.TextDim, Gfx.C);
            int tx = Theme.S(50);
            TextRenderer.DrawText(g, Plan.Name, Theme.BodyBold, new Rectangle(tx, Theme.S(11), Width - tx - Theme.S(10), Theme.S(20)), Theme.Text, Gfx.L);
            TextRenderer.DrawText(g, Plan.Active ? "● Etkin" : "Etkinleştirmek için tıklayın", Theme.Small,
                new Rectangle(tx, Theme.S(32), Width - tx - Theme.S(10), Theme.S(18)), Plan.Active ? Theme.Accent : Theme.TextFaint, Gfx.L);
        }
    }
}
