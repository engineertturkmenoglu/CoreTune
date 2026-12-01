using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoreTune
{
    /// <summary>Biçimli, salt okunur metin alanı (açıklama pencereleri için).</summary>
    public class RichDoc : RichTextBox
    {
        public RichDoc()
        {
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            ScrollBars = RichTextBoxScrollBars.Vertical;
            DetectUrls = false;
            TabStop = false;
            HandleCreated += (s, e) => Native.DarkScroll(this);
        }

        public RichDoc Add(string text, Font f, Color c, int indent)
        {
            ReadOnly = false;
            SelectionStart = TextLength;
            SelectionLength = 0;
            SelectionFont = f;
            SelectionColor = c;
            SelectionIndent = indent;
            SelectionHangingIndent = 0;
            SelectedText = text;
            ReadOnly = true;
            return this;
        }

        public RichDoc H(string t) { return Add(t + "\n", Theme.H2, Theme.Text, 0); }
        public RichDoc Sub(string t, Color c) { return Add(t + "\n", Theme.BodyBold, c, 0); }
        public RichDoc P(string t) { return Add(t + "\n", Theme.Body, Theme.TextDim, 0); }
        public RichDoc P(string t, Color c) { return Add(t + "\n", Theme.Body, c, 0); }
        public RichDoc Gap() { return Add("\n", Theme.Small, Theme.TextDim, 0); }
        public RichDoc Bullet(string bold, string rest, Color bc)
        {
            Add("•  " + bold, Theme.BodyBold, bc, Theme.S(6));
            return Add((string.IsNullOrEmpty(rest) ? "" : "  " + rest) + "\n", Theme.Body, Theme.TextDim, Theme.S(6));
        }
        public RichDoc Line(string label, string text, Color lc, int indent)
        {
            Add(label + " ", Theme.BodyBold, lc, indent);
            return Add(text + "\n", Theme.Body, Theme.TextDim, indent);
        }
        public RichDoc Mono(string t) { return Add(t + "\n", Theme.Mono, Theme.TextDim, Theme.S(6)); }
    }

    public static class TweakText
    {
        static string Hive(RegVal v) { return v.Hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM"; }

        static string Fmt(object o, RegistryValueKind k)
        {
            if (o == null) return "(yok)";
            if (k == RegistryValueKind.DWord && o is int) { int i = (int)o; return i == -1 ? "0xFFFFFFFF" : i.ToString(); }
            return "\"" + o + "\"";
        }

        /// <summary>Bir ayarın tüm açıklamasını belgeye yazar.</summary>
        public static void Write(RichDoc d, Tweak t, bool technical)
        {
            d.Sub("Neden?", Theme.Accent).P(t.Why).Gap();
            d.Sub("Ne kazandırır?", Theme.Good).P(t.Gain).Gap();
            d.Sub("Olası yan etki", Theme.Warn).P(t.Risk).Gap();
            d.Sub("Görüntü kalitesine etkisi", t.AffectsWindowsLook ? Theme.Warn : Theme.Good).P(t.Quality).Gap();
            if (t.Restart) d.P("⟳ Bu ayarın tam etkili olması için bilgisayarı yeniden başlatmanız gerekir.", Theme.Warn).Gap();
            if (technical && t.Values.Count > 0)
            {
                d.Sub("Teknik ayrıntı — değiştirilecek kayıt defteri değerleri", Theme.TextDim);
                foreach (var v in t.Values.Take(12))
                {
                    object cur = TweakEngine.Read(v.Hive, v.Path, v.Name);
                    d.Mono(Hive(v) + "\\" + v.Path + "\\" + v.Name);
                    d.Mono("    şu an: " + Fmt(cur, v.Kind) + "   →   uygulanınca: " + Fmt(v.Value, v.Kind));
                }
                if (t.Values.Count > 12) d.Mono("    … ve " + (t.Values.Count - 12) + " değer daha");
                d.Gap();
                d.P("Geri alma: anahtarı kapattığınızda veya ‘Tümünü Geri Al’ dediğinizde orijinal değerler yedekten geri yüklenir.", Theme.TextFaint);
            }
        }
    }

    /// <summary>Tek bir ayarın ayrıntıları (isteğe bağlı olarak uygulama onayı).</summary>
    public class TweakInfoDialog : DarkDialog
    {
        public bool DontAskAgain;

        public TweakInfoDialog(Tweak t, bool confirm) : base(confirm ? "Bu ayar uygulanacak" : "Ayar ayrıntıları", 640, 580)
        {
            int p = Theme.S(22), w = ClientSize.Width - p * 2;
            var doc = new RichDoc();
            doc.H(t.Title);
            doc.P(t.Desc).Gap();
            TweakText.Write(doc, t, true);
            doc.SelectionStart = 0;
            var bOk = new FlatButton(confirm ? "Uygula" : "Kapat", true, confirm ? "" : null) { Width = Theme.S(130) };
            int by = ClientSize.Height - Theme.S(18) - bOk.Height;
            doc.SetBounds(p, Theme.S(18), w, by - Theme.S(30));
            Controls.Add(doc);
            bOk.Location = new Point(ClientSize.Width - p - bOk.Width, by);
            bOk.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(bOk);
            if (confirm)
            {
                var bCancel = new FlatButton("Vazgeç", false, null) { Width = Theme.S(100) };
                bCancel.Location = new Point(bOk.Left - Theme.S(10) - bCancel.Width, by);
                bCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
                Controls.Add(bCancel);
                var chk = new CheckRow("Bir daha sorma", "", false) { First = true, BackColor = Theme.Card, Height = Theme.S(40) };
                chk.SetBounds(p - Theme.S(18), by - Theme.S(2), Theme.S(320), chk.Height);
                chk.CheckedChanged += (s, e) => DontAskAgain = chk.Checked;
                Controls.Add(chk);
                CancelButton = null;
            }
        }
    }

    /// <summary>Hazır profil önizlemesi: tam olarak neyin neden değişeceğini gösterir.</summary>
    public class PresetDialog : DarkDialog
    {
        public bool CreateRestorePoint = true;

        public PresetDialog(Catalog.Preset pr) : base(pr.Title, 700, 640)
        {
            int p = Theme.S(22), w = ClientSize.Width - p * 2;
            var doc = new RichDoc();
            var tweaks = pr.Ids.Select(id => TweakEngine.All.FirstOrDefault(t => t.Id == id)).Where(t => t != null && t.Available).ToList();
            int todo = tweaks.Count(t => !t.IsApplied());
            doc.H(pr.Title + " — " + pr.Subtitle);
            doc.P(pr.Summary).Gap();

            doc.Sub("Görüntü kalitesi", Theme.Good);
            doc.P(pr.Id == "max"
                ? "Oyunlarınızın grafik ayarlarına (çözünürlük, doku, gölge, kenar yumuşatma…) DOKUNULMAZ. Yalnızca Windows arayüzünün animasyonları ve saydamlığı kapatılır."
                : "Oyunlarınızın grafik ayarlarına, çözünürlüğe ve Windows'un görünümüne DOKUNULMAZ. Görüntü kalitesi aynı kalır.", Theme.Text).Gap();

            doc.Sub("Yapılacak değişiklikler (" + todo + " yeni, " + (tweaks.Count - todo) + " zaten uygulanmış)", Theme.Accent);
            foreach (var t in tweaks)
            {
                bool done = t.IsApplied();
                doc.Bullet(t.Title + (done ? "  ✓ zaten uygulanmış" : "") + (t.Restart ? "  ⟳" : ""), "", done ? Theme.TextFaint : Theme.Text);
                if (!done)
                {
                    doc.Line("Neden:", t.Why, Theme.Accent, Theme.S(22));
                    doc.Line("Kazanç:", t.Gain, Theme.Good, Theme.S(22));
                    doc.Line("Yan etki:", t.Risk, Theme.Warn, Theme.S(22));
                }
            }
            doc.Gap();
            doc.Sub("Güç planı", Theme.Accent);
            if (pr.Power == 2) doc.P("Nihai Performans planı etkinleştirilir: işlemci boşta bile yüksek frekansta hazır bekler, çekirdekler uykuya alınmaz, disk ve PCIe güç tasarrufu kapanır. Daha istikrarlı kare süresi; karşılığında boşta daha fazla elektrik ve ısı. Ayrıntı için Performans sekmesindeki ‘Güç planları ne değiştirir?’ düğmesine bakın.");
            else if (pr.Power == 1) doc.P("Yüksek Performans planı etkinleştirilir: işlemci daha hızlı tepki verir, güç tasarrufu azalır.");
            else doc.P("Güç planı değiştirilmez (pil ömrü ve ısı korunur).");
            doc.Gap();
            doc.Sub("Değiştirilmeyenler", Theme.Good);
            doc.P("Oyun içi grafik ayarları • ekran kartı sürücü ayarları (NVIDIA/AMD panel) • çözünürlük ve yenileme hızı • dosyalarınız • yüklü programlar.").Gap();
            doc.Sub("Geri alma", Theme.TextDim);
            doc.P("Her değişiklikten önce orijinal değer yedeklenir. ‘Tümünü Geri Al’ ile hepsi ilk haline döner. ⟳ işaretli ayarlar yeniden başlatma sonrası tam etkili olur.");
            doc.SelectionStart = 0;

            var bOk = new FlatButton(todo > 0 || pr.Power > 0 ? "Uygula" : "Kapat", true, "") { Width = Theme.S(140) };
            var bCancel = new FlatButton("Vazgeç", false, null) { Width = Theme.S(100) };
            int by = ClientSize.Height - Theme.S(18) - bOk.Height;
            var chk = new CheckRow("Önce geri yükleme noktası oluştur", "Önerilir — Windows bir güvenlik noktası oluşturur (≈30 sn)", true) { First = true, BackColor = Theme.Card };
            chk.CheckedChanged += (s, e) => CreateRestorePoint = chk.Checked;
            doc.SetBounds(p, Theme.S(18), w, by - chk.Height - Theme.S(34));
            chk.SetBounds(p - Theme.S(18), doc.Bottom + Theme.S(6), w + Theme.S(36), chk.Height);
            bOk.Location = new Point(ClientSize.Width - p - bOk.Width, by);
            bCancel.Location = new Point(bOk.Left - Theme.S(10) - bCancel.Width, by);
            bOk.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            bCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { doc, chk, bOk, bCancel });
        }
    }

    /// <summary>Güç planlarını bu bilgisayardaki GERÇEK değerleriyle karşılaştırır.</summary>
    public class PowerInfoDialog : DarkDialog
    {
        static readonly string[][] Keys = {
            // başlık, alt grup, ayar, tür
            new[] { "Minimum işlemci durumu", "SUB_PROCESSOR", "PROCTHROTTLEMIN", "pct" },
            new[] { "Açık kalan çekirdek (park etme)", "SUB_PROCESSOR", "CPMINCORES", "pct" },
            new[] { "Turbo (boost) modu", "SUB_PROCESSOR", "PERFBOOSTMODE", "boost" },
            new[] { "Enerji/performans tercihi (0 = en hızlı)", "SUB_PROCESSOR", "PERFEPP", "pct" },
            new[] { "PCIe bağlantı güç yönetimi", "SUB_PCIEXPRESS", "ASPM", "aspm" },
            new[] { "USB seçici askıya alma", "2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", "onoff" },
            new[] { "Diski kapat", "SUB_DISK", "DISKIDLE", "sec" },
            new[] { "Uyku moduna geç", "SUB_SLEEP", "STANDBYIDLE", "sec" },
        };

        public PowerInfoDialog(bool offerUltimate) : base("Güç planları ne değiştirir?", 760, 660)
        {
            int p = Theme.S(22), w = ClientSize.Width - p * 2;
            var doc = new RichDoc();
            doc.H("Güç planları ne değiştirir?");
            doc.P("Güç planları yalnızca Windows'un enerji yönetimini değiştirir. Oyunlarınızın grafik kalitesine, çözünürlüğe veya ekran kartı ayarlarına DOKUNMAZ — kalite düşürülmez.", Theme.Text).Gap();
            doc.Bullet("Dengeli:", "İşlemci boştayken frekansını düşürür ve çekirdekleri uyutur; yük gelince hızlanır. Sessiz ve verimli, ama hızlanma birkaç ms sürebilir.", Theme.Text);
            doc.Bullet("Yüksek Performans:", "İşlemci daha yüksek frekansta hazır bekler, güç tasarrufu azalır.", Theme.Text);
            doc.Bullet("Nihai Performans:", "Yüksek Performans'ın da ötesi: mikro gecikmeye yol açan tüm güç tasarrufu (çekirdek uyutma, disk/PCIe/USB uykusu) kapatılır. Windows'ta gizlidir, CoreTune etkinleştirir.", Theme.Accent2);
            doc.Gap();
            doc.Sub("Ne kazanırsınız?", Theme.Good).P("Daha istikrarlı kare süresi ve daha az ani takılma (özellikle CPU'nun belirleyici olduğu rekabetçi oyunlarda). Ortalama FPS artışı genelde küçüktür; GPU'nun sınırda olduğu oyunlarda fark az olur.").Gap();
            doc.Sub("Bedeli nedir?", Theme.Warn).P("Boşta daha fazla elektrik tüketimi (masaüstünde genelde birkaç–20 W), biraz daha fazla ısı ve fan sesi. Dizüstünde pil ömrü belirgin kısalır — dizüstünde Dengeli önerilir.").Gap();
            doc.Sub("Sizin bilgisayarınızdaki gerçek değerler (fişe takılıyken)", Theme.Accent);
            doc.P("Okunuyor…", Theme.TextFaint);
            doc.SelectionStart = 0;

            var bClose = new FlatButton("Kapat", !offerUltimate, null) { Width = Theme.S(110) };
            int by = ClientSize.Height - Theme.S(18) - bClose.Height;
            doc.SetBounds(p, Theme.S(18), w, by - Theme.S(30));
            Controls.Add(doc);
            bClose.Location = new Point(ClientSize.Width - p - bClose.Width, by);
            bClose.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(bClose);
            if (offerUltimate)
            {
                var bUlt = new FlatButton("Nihai Performansı Etkinleştir", true, "") { Tint = Theme.Accent2 };
                bUlt.Location = new Point(bClose.Left - Theme.S(10) - bUlt.Width, by);
                bUlt.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
                Controls.Add(bUlt);
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                var plans = PowerPlans.List();
                var cols = new List<PowerPlan>();
                foreach (var g in new[] { PowerPlans.Balanced, PowerPlans.High })
                {
                    var pl = plans.FirstOrDefault(x => x.Guid == g);
                    if (pl != null) cols.Add(pl);
                }
                var ult = plans.FirstOrDefault(x => x.Guid == PowerPlans.Ultimate || PowerPlans.IsUltimateName(x.Name));
                if (ult != null) cols.Add(ult);
                var table = new List<string[]>();
                foreach (var k in Keys)
                {
                    var row = new List<string> { k[0] };
                    foreach (var c in cols) row.Add(Read(c.Guid, k[1], k[2], k[3]));
                    table.Add(row.ToArray());
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        // "Okunuyor…" satırını kaldır ve tabloyu yaz
                        int idx = doc.Text.LastIndexOf("Okunuyor…");
                        if (idx >= 0) { doc.ReadOnly = false; doc.Select(idx, "Okunuyor…".Length + 1); doc.SelectedText = ""; doc.ReadOnly = true; }
                        int c1 = Theme.S(280), cw = Theme.S(150);
                        doc.SelectionStart = doc.TextLength;
                        doc.SelectionTabs = Enumerable.Range(0, cols.Count).Select(i => c1 + i * cw).ToArray();
                        doc.Add("Ayar\t" + string.Join("\t", cols.Select(c => Short(c.Name)).ToArray()) + (ult == null ? "\tNihai (henüz yok)" : "") + "\n", Theme.BodyBold, Theme.Text, 0);
                        foreach (var r in table)
                            doc.Add(r[0] + "\t" + string.Join("\t", r.Skip(1).ToArray()) + "\n", Theme.Body, Theme.TextDim, 0);
                        doc.Gap();
                        doc.P("Değerler ‘powercfg’ ile doğrudan bu bilgisayardan okundu. Etkin plan: " + (plans.FirstOrDefault(x => x.Active) ?? new PowerPlan { Name = "?" }).Name + ".", Theme.TextFaint);
                        doc.SelectionStart = 0;
                        doc.ScrollToCaret();
                    }));
                }
                catch { }
            });
        }

        static string Short(string n) { return n.Length > 20 ? n.Substring(0, 20) : n; }

        static string Read(string plan, string sub, string setting, string kind)
        {
            string o = Shell.Run("powercfg", "/qh " + plan + " " + sub + " " + setting, 8000);
            var m = Regex.Matches(o, @"0x([0-9a-fA-F]{8})");
            if (m.Count < 2) return "—";
            int ac = Convert.ToInt32(m[m.Count - 2].Groups[1].Value, 16);
            switch (kind)
            {
                case "pct": return ac + "%";
                case "sec": return ac == 0 ? "Asla" : ac >= 3600 ? (ac / 3600) + " sa" : ac >= 60 ? (ac / 60) + " dk" : ac + " sn";
                case "onoff": return ac == 0 ? "Kapalı" : "Açık";
                case "aspm": return ac == 0 ? "Kapalı" : ac == 1 ? "Orta tasarruf" : "Maks. tasarruf";
                case "boost":
                    string[] b = { "Kapalı", "Açık", "Agresif", "Verimli açık", "Verimli agresif", "Agresif (garantili)", "Verimli agresif (g.)" };
                    return ac >= 0 && ac < b.Length ? b[ac] : ac.ToString();
            }
            return ac.ToString();
        }
    }
}
