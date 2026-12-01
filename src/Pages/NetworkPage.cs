using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    public class NetworkPage : PageBase
    {
        public override string PageTitle { get { return "Ağ & Ping"; } }
        public override string PageSubtitle { get { return "Canlı ping/jitter ölçümü, sunucu bölgesi gecikmesi, DNS hız testi ve ağ optimizasyonları"; } }

        // Canlı ping
        Card pingCard;
        ComboBox cbTarget;
        FlatButton btnPing;
        StatStrip stats;
        LineGraph pingGraph;
        LineGraph.Series pingSeries;
        volatile bool pinging;
        readonly List<long> samples = new List<long>();

        // Bölgeler
        Card regionCard;
        FlatButton btnRegion;
        BarList regionList;
        static readonly string[][] Regions = {
            new[] { "Almanya – Frankfurt", "ec2.eu-central-1.amazonaws.com" },
            new[] { "İtalya – Milano", "ec2.eu-south-1.amazonaws.com" },
            new[] { "İsveç – Stockholm", "ec2.eu-north-1.amazonaws.com" },
            new[] { "Fransa – Paris", "ec2.eu-west-3.amazonaws.com" },
            new[] { "İngiltere – Londra", "ec2.eu-west-2.amazonaws.com" },
            new[] { "İrlanda – Dublin", "ec2.eu-west-1.amazonaws.com" },
            new[] { "İsrail – Tel Aviv", "ec2.il-central-1.amazonaws.com" },
            new[] { "Bahreyn", "ec2.me-south-1.amazonaws.com" },
            new[] { "BAE – Dubai", "ec2.me-central-1.amazonaws.com" },
            new[] { "ABD Doğu – Virginia", "ec2.us-east-1.amazonaws.com" },
        };

        // DNS
        Card dnsCard;
        ComboBox cbAdapter, cbDns;
        FlatButton btnDnsApply, btnDnsTest;
        TextBlock lblDnsCur;
        BarList dnsList;
        static readonly string[][] Providers = {
            new[] { "Cloudflare", "1.1.1.1", "1.0.0.1" },
            new[] { "Google", "8.8.8.8", "8.8.4.4" },
            new[] { "Quad9", "9.9.9.9", "149.112.112.112" },
            new[] { "OpenDNS", "208.67.222.222", "208.67.220.220" },
            new[] { "AdGuard (reklam engelli)", "94.140.14.14", "94.140.15.15" },
        };

        // Ayarlar ve araçlar
        TweakListCard tweakCard;
        Card toolsCard;
        TextBox log;
        List<FlatButton> tools = new List<FlatButton>();

        // Hız testi
        Card speedCard;
        FlatButton bSpeed;
        StatStrip speedStats;
        LineGraph speedGraph;
        LineGraph.Series sDown, sUp;
        TextBlock speedInfo;
        volatile bool speedCancel, speedRunning;

        void BuildSpeedCard()
        {
            speedCard = new Card { Title = "İnternet Hız Testi", Subtitle = "indirme, yükleme, ping ve jitter" };
            bSpeed = new FlatButton("Hız Testini Başlat", true, "") { Width = Theme.S(200) };
            bSpeed.Click += (s, e) => ToggleSpeed();
            speedStats = new StatStrip { BackColor = Theme.Card };
            speedStats.Labels = new[] { "Ping", "Jitter", "İndirme", "Yükleme", "Sunucu" };
            speedStats.Values = new[] { "—", "—", "—", "—", "—" };
            speedGraph = new LineGraph { BackColor = Theme.Card, AutoMax = true, Capacity = 100 };
            sDown = speedGraph.Add("İndirme", Theme.Accent); sDown.Suffix = " Mbps";
            sUp = speedGraph.Add("Yükleme", Theme.Accent2); sUp.Suffix = " Mbps";
            speedInfo = new TextBlock("Cloudflare'in hız testi sunucularını (speed.cloudflare.com) kullanır. En yakın sunucu otomatik seçilir. " +
                "Test yaklaşık 20 sn sürer ve bağlantı hızınıza göre 100 MB – 1 GB veri kullanır. Doğru sonuç için indirme / oyun / yayın açıkken test etmeyin. " +
                "Kısa sürede çok sık test yapılırsa sunucu geçici sınır uygulayabilir; CoreTune bunu algılayıp size bildirir.") { Font = Theme.Small };
            speedCard.Controls.AddRange(new Control[] { bSpeed, speedStats, speedGraph, speedInfo });
            speedCard.Arrange = () =>
            {
                int p = speedCard.Pad, y = speedCard.HeaderHeight - Theme.S(4), w = speedCard.Width - p * 2;
                bSpeed.Location = new Point(p, y);
                int ih = speedInfo.MeasureHeight(w - bSpeed.Width - Theme.S(16));
                speedInfo.SetBounds(p + bSpeed.Width + Theme.S(16), y, w - bSpeed.Width - Theme.S(16), Math.Max(bSpeed.Height, ih));
                y += Math.Max(bSpeed.Height, ih) + Theme.S(12);
                speedStats.SetBounds(p, y, w, Theme.S(62));
                y += Theme.S(70);
                speedGraph.SetBounds(p - Theme.S(8), y, w + Theme.S(8), speedCard.Height - y - Theme.S(12));
            };
            Controls.Add(speedCard);
        }

        void ToggleSpeed()
        {
            if (speedRunning) { speedCancel = true; bSpeed.Enabled = false; return; }
            speedRunning = true; speedCancel = false;
            bSpeed.Text = "Durdur"; bSpeed.Primary = false; bSpeed.Glyph = ""; bSpeed.Invalidate();
            speedGraph.Clear();
            speedStats.Values = new[] { "…", "…", "…", "…", "…" };
            speedStats.Colors = new Color[0];
            speedStats.Invalidate();
            Status("İnternet hız testi başladı…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var r = SpeedTest.Run((phase, val, prog) => Ui(() =>
                {
                    if (phase == "İndirme") { speedGraph.Push(sDown, (float)val); speedGraph.Push(sUp, 0); speedStats.Values[2] = val.ToString("0") + " Mbps"; }
                    else if (phase == "Yükleme") { speedGraph.Push(sDown, 0); speedGraph.Push(sUp, (float)val); speedStats.Values[3] = val.ToString("0") + " Mbps"; }
                    else if (phase == "Ping") speedStats.Values[0] = val.ToString("0") + " ms";
                    speedGraph.Invalidate(); speedStats.Invalidate();
                    Status("Hız testi: " + phase + (val > 0 && phase != "Ping" ? " " + val.ToString("0") + " Mbps" : ""));
                }), () => speedCancel);
                Ui(() =>
                {
                    speedRunning = false;
                    bSpeed.Enabled = true; bSpeed.Text = "Hız Testini Başlat"; bSpeed.Primary = true; bSpeed.Glyph = ""; bSpeed.Invalidate();
                    Func<double, string, string> F = (v, u) => v < 0 ? "—" : v.ToString(v >= 100 ? "0" : "0.0") + " " + u;
                    speedStats.Values = new[] { F(r.PingMs, "ms"), F(r.JitterMs, "ms"), F(r.DownMbps, "Mbps"), F(r.UpMbps, "Mbps"),
                        string.IsNullOrEmpty(r.City) ? (r.Colo == "" ? "—" : r.Colo) : r.City + " (" + r.Colo + ")" };
                    speedStats.Colors = new[] { Gfx.PingColor(r.PingMs), r.JitterMs < 5 ? Theme.Good : r.JitterMs < 15 ? Theme.Warn : Theme.Bad, Theme.Accent, Theme.Accent2, Theme.TextDim };
                    speedStats.Invalidate();
                    if (r.Error != null)
                    {
                        Status(r.Limited ? "Hız testi sunucusu geçici olarak sınırladı — sonuç güvenilir değil." : "Hız testi başarısız: " + r.Error);
                        if (r.Limited) { speedStats.Colors = new[] { Theme.TextDim, Theme.TextDim, Theme.Warn, Theme.Warn, Theme.TextDim }; speedStats.Invalidate(); }
                        MessageBox.Show(r.Error, "Hız Testi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    speedCard.Subtitle = (r.City != "" ? r.City + " bağlantısı • " : "") + (r.Isp != "" ? r.Isp + " • " : "") + "kullanılan veri: " + Gfx.Size(r.BytesUsed);
                    speedCard.Invalidate();
                    Status(speedCancel ? "Hız testi durduruldu." : "Hız testi: ↓ " + F(r.DownMbps, "Mbps") + "  ↑ " + F(r.UpMbps, "Mbps") + "  ping " + F(r.PingMs, "ms"));
                    Settings.Set("lastSpeed", DateTime.Now.ToString("dd.MM HH:mm") + "|" + F(r.DownMbps, "Mbps") + "|" + F(r.UpMbps, "Mbps") + "|" + F(r.PingMs, "ms"));
                });
            });
        }

        // Ping geçmişi
        Card histCard;
        OptionRow oPingLog;
        ComboBox cbLogTarget;
        LineGraph histGraph;
        LineGraph.Series sHistAvg, sHistMax;
        TextBlock histSummary;
        FlatButton bReport, bCsv;
        System.Windows.Forms.Timer histTimer;

        void BuildHistory()
        {
            histCard = new Card { Title = "Ping Geçmişi (24 saat)", Subtitle = "bağlantı sorunlarını internet sağlayıcınıza kanıtlayın" };
            oPingLog = new OptionRow("Arka planda ping kaydı", "Her 10 saniyede bir ping ölçülüp kaydedilir (CoreTune tepsideyken de). Son 7 gün saklanır, ihmal edilebilir veri kullanır.",
                () => PingLog.Enabled, v => { PingLog.Enabled = v; RefreshHistory(); }) { First = true, BackColor = Theme.Card };
            cbLogTarget = DarkInput.Combo(true);
            cbLogTarget.Items.AddRange(new object[] { "1.1.1.1", "8.8.8.8", "9.9.9.9" });
            cbLogTarget.Text = PingLog.Target;
            cbLogTarget.TextChanged += (s, e) => { string t = cbLogTarget.Text.Trim(); if (t.Length > 3) PingLog.Target = t; };
            histGraph = new LineGraph { BackColor = Theme.Card, AutoMax = true, Capacity = 96 };
            sHistAvg = histGraph.Add("Ortalama (15 dk)", Theme.Accent); sHistAvg.Suffix = " ms";
            sHistMax = histGraph.Add("En yüksek", Theme.Warn); sHistMax.Suffix = " ms";
            histSummary = new TextBlock("Henüz kayıt yok.") { Font = Theme.Body, Wrap = true };
            bReport = new FlatButton("Raporu Kopyala", false, "");
            bReport.Click += (s, e) => { try { Clipboard.SetText(PingLog.Report(24)); Status("Saatlik ping raporu panoya kopyalandı."); } catch { } };
            bCsv = new FlatButton("CSV Kaydet", false, "");
            bCsv.Click += (s, e) =>
            {
                using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "CoreTune-ping-" + DateTime.Now.ToString("yyyyMMdd") + ".csv" })
                    if (d.ShowDialog(FindForm()) == DialogResult.OK) { PingLog.ExportCsv(d.FileName); Status("Kaydedildi: " + d.FileName); }
            };
            var lt = new TextBlock("Hedef:") { Font = Theme.Small, Wrap = false };
            histCard.Controls.AddRange(new Control[] { oPingLog, lt, cbLogTarget, histGraph, histSummary, bReport, bCsv });
            histCard.Arrange = () =>
            {
                int p = histCard.Pad, y = histCard.HeaderHeight - Theme.S(6), w = histCard.Width - p * 2;
                oPingLog.SetBounds(1, y, histCard.Width - 2, oPingLog.Height); y += oPingLog.Height + Theme.S(6);
                lt.SetBounds(p, y + Theme.S(4), Theme.S(50), Theme.S(20));
                cbLogTarget.SetBounds(p + Theme.S(52), y, Theme.S(160), cbLogTarget.Height);
                bCsv.Location = new Point(histCard.Width - p - bCsv.Width, y - Theme.S(4));
                bReport.Location = new Point(bCsv.Left - Theme.S(10) - bReport.Width, y - Theme.S(4));
                y += Theme.S(38);
                int sh = histSummary.MeasureHeight(w);
                histSummary.SetBounds(p, y, w, sh); y += sh + Theme.S(6);
                histGraph.SetBounds(p - Theme.S(8), y, w + Theme.S(8), histCard.Height - y - Theme.S(12));
            };
            Controls.Add(histCard);
            histTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            histTimer.Tick += (s, e) => RefreshHistory();
        }

        void RefreshHistory()
        {
            var b = PingLog.Buckets(24, 15);
            histGraph.Clear();
            foreach (var x in b) { histGraph.Push(sHistAvg, (float)Math.Max(0, x.Avg)); histGraph.Push(sHistMax, (float)Math.Max(0, x.Max)); }
            histGraph.Invalidate();
            var withData = b.Where(x => x.Count > 0).ToList();
            if (withData.Count == 0)
            {
                histSummary.Text = PingLog.Enabled ? "Kayıt başladı — ilk sonuçlar birkaç dakika içinde görünecek." : "Kayıt kapalı. Açtığınızda ping her 10 saniyede bir ölçülüp burada saatlik olarak gösterilir.";
                histSummary.Color = Theme.TextDim;
                return;
            }
            int total = withData.Sum(x => x.Count);
            var oks = withData.Where(x => x.Avg >= 0).ToList();
            double avg = oks.Count > 0 ? oks.Sum(x => x.Avg * x.Count) / oks.Sum(x => x.Count) : -1;
            double max = withData.Max(x => x.Max);
            double loss = withData.Sum(x => x.Loss * x.Count / 100.0) * 100.0 / total;
            var worstHour = PingLog.Buckets(24, 60).Where(x => x.Avg >= 0).OrderByDescending(x => x.Avg).FirstOrDefault();
            histSummary.Text = "Son 24 saat (" + total + " ölçüm):  ortalama " + (avg < 0 ? "—" : avg.ToString("0") + " ms") + "  •  en yüksek " + max.ToString("0") + " ms  •  paket kaybı %" + loss.ToString("0.0") +
                               (worstHour != null ? "\nEn kötü saat: " + worstHour.Time.ToString("HH:00") + "–" + worstHour.Time.AddHours(1).ToString("HH:00") + " (ortalama " + worstHour.Avg.ToString("0") + " ms)" : "");
            histSummary.Color = loss > 1 || avg > 60 ? Theme.Warn : Theme.Text;
            histCard.PerformLayout();
        }

        public NetworkPage()
        {
            BuildSpeedCard();
            BuildHistory();
            // ---------- Canlı ping ----------
            pingCard = new Card { Title = "Canlı Ping Ölçer", Subtitle = "oyun sunucusu IP'si veya alan adı girin" };
            cbTarget = DarkInput.Combo(true);
            cbTarget.Items.AddRange(new object[] { "1.1.1.1  (Cloudflare)", "8.8.8.8  (Google)", "9.9.9.9  (Quad9)", "208.67.222.222  (OpenDNS)" });
            cbTarget.SelectedIndex = 0;
            btnPing = new FlatButton("Başlat", true, "");
            btnPing.Width = Theme.S(120);
            btnPing.Click += (s, e) => TogglePing();
            stats = new StatStrip { BackColor = Theme.Card };
            stats.Labels = new[] { "Son", "En düşük", "Ortalama", "En yüksek", "Jitter", "Paket kaybı" };
            stats.Values = new[] { "—", "—", "—", "—", "—", "—" };
            pingGraph = new LineGraph { BackColor = Theme.Card, AutoMax = true, Capacity = 90 };
            pingSeries = pingGraph.Add("Ping", Theme.Accent);
            pingSeries.Suffix = " ms";
            pingCard.Controls.AddRange(new Control[] { cbTarget, btnPing, stats, pingGraph });
            pingCard.Arrange = () =>
            {
                int p = pingCard.Pad, y = pingCard.HeaderHeight - Theme.S(4), w = pingCard.Width - p * 2;
                cbTarget.SetBounds(p, y + Theme.S(4), Theme.S(300), cbTarget.Height);
                btnPing.Location = new Point(p + Theme.S(312), y);
                y += btnPing.Height + Theme.S(12);
                stats.SetBounds(p, y, w, Theme.S(62));
                y += Theme.S(62) + Theme.S(8);
                pingGraph.SetBounds(p - Theme.S(8), y, w + Theme.S(8), pingCard.Height - y - Theme.S(12));
            };
            Controls.Add(pingCard);

            // ---------- Bölge testi ----------
            regionCard = new Card { Title = "Sunucu Bölgesi Gecikmesi", Subtitle = "hangi bölgede oynamalısınız?" };
            btnRegion = new FlatButton("Testi Başlat", true, "");
            btnRegion.Click += (s, e) => RunRegionTest();
            regionList = new BarList { BackColor = Theme.Card };
            foreach (var r in Regions) regionList.Items.Add(new BarList.Item { Label = r[0], Value = "—", Color = Theme.TextFaint });
            regionCard.Controls.AddRange(new Control[] { btnRegion, regionList });
            regionCard.Arrange = () =>
            {
                int p = regionCard.Pad, y = regionCard.HeaderHeight - Theme.S(4);
                btnRegion.Location = new Point(p, y);
                y += btnRegion.Height + Theme.S(14);
                regionList.SetBounds(p, y, regionCard.Width - p * 2, regionList.PreferredHeight);
            };
            Controls.Add(regionCard);

            // ---------- DNS ----------
            dnsCard = new Card { Title = "DNS Sunucusu", Subtitle = "daha hızlı ve güvenilir ad çözümleme" };
            cbAdapter = DarkInput.Combo(false);
            cbAdapter.SelectedIndexChanged += (s, e) => ShowCurrentDns();
            cbDns = DarkInput.Combo(false);
            cbDns.Items.Add("Otomatik (İnternet sağlayıcısı / DHCP)");
            foreach (var p in Providers) cbDns.Items.Add(p[0] + "  —  " + p[1] + ", " + p[2]);
            cbDns.SelectedIndex = 1;
            btnDnsApply = new FlatButton("Uygula", true, "");
            btnDnsApply.Click += (s, e) => ApplyDns();
            btnDnsTest = new FlatButton("DNS Hız Testi", false, "");
            btnDnsTest.Click += (s, e) => RunDnsTest();
            lblDnsCur = new TextBlock("Geçerli DNS: —") { Wrap = false, Font = Theme.Small };
            dnsList = new BarList { BackColor = Theme.Card };
            foreach (var p in Providers) dnsList.Items.Add(new BarList.Item { Label = p[0], Sub = p[1], Value = "—", Color = Theme.TextFaint });
            dnsCard.Controls.AddRange(new Control[] { cbAdapter, cbDns, btnDnsApply, btnDnsTest, lblDnsCur, dnsList });
            dnsCard.Arrange = () =>
            {
                int p = dnsCard.Pad, y = dnsCard.HeaderHeight - Theme.S(4), w = dnsCard.Width - p * 2;
                cbAdapter.SetBounds(p, y, w, cbAdapter.Height);
                y += cbAdapter.Height + Theme.S(8);
                cbDns.SetBounds(p, y, w, cbDns.Height);
                y += cbDns.Height + Theme.S(10);
                btnDnsApply.Location = new Point(p, y);
                btnDnsTest.Location = new Point(p + btnDnsApply.Width + Theme.S(10), y);
                y += btnDnsApply.Height + Theme.S(6);
                lblDnsCur.SetBounds(p, y, w, Theme.S(22));
                y += Theme.S(30);
                dnsList.SetBounds(p, y, w, dnsList.PreferredHeight);
            };
            Controls.Add(dnsCard);

            // ---------- Ağ ayarları ----------
            tweakCard = new TweakListCard("Ağ Optimizasyonları", "düşük gecikme için", TweakEngine.Group("network"));
            Controls.Add(tweakCard);

            // ---------- Araçlar ----------
            toolsCard = new Card { Title = "Ağ Araçları", Subtitle = "bağlantı sorunlarını giderin" };
            AddTool("DNS Önbelleğini Temizle", "", () => RunCmd("ipconfig", "/flushdns"), null);
            AddTool("IP Adresini Yenile", "", () => { RunCmd("ipconfig", "/release"); RunCmd("ipconfig", "/renew"); },
                "İnternet bağlantınız birkaç saniyeliğine kesilecek. Devam edilsin mi?");
            AddTool("Winsock Sıfırla", "", () => RunCmd("netsh", "winsock reset"),
                "Winsock kataloğu sıfırlanacak. Bazı VPN/güvenlik yazılımlarının yeniden kurulması gerekebilir; işlem sonunda bilgisayarı yeniden başlatın. Devam edilsin mi?");
            AddTool("TCP/IP Yığınını Sıfırla", "", () => RunCmd("netsh", "int ip reset"),
                "TCP/IP ayarları varsayılana döndürülecek (statik IP ayarlarınız silinebilir). İşlem sonunda yeniden başlatın. Devam edilsin mi?");
            AddTool("TCP Otomatik Ayarı Normal Yap", "", () => RunCmd("netsh", "int tcp set global autotuninglevel=normal"), null);
            AddTool("Ağ Bağlantıları", "", () => Shell.Open("ncpa.cpl"), null);
            log = DarkInput.Log();
            log.Text = "Komut çıktıları burada görünecek." + Environment.NewLine;
            toolsCard.Controls.Add(log);
            toolsCard.Arrange = () =>
            {
                int p = toolsCard.Pad, y = toolsCard.HeaderHeight - Theme.S(4), w = toolsCard.Width - p * 2;
                int bw = (w - Theme.S(10)) / 2;
                for (int i = 0; i < tools.Count; i++)
                {
                    tools[i].SetBounds(p + (i % 2) * (bw + Theme.S(10)), y + (i / 2) * (Theme.S(36) + Theme.S(10)), bw, Theme.S(36));
                }
                y += ((tools.Count + 1) / 2) * (Theme.S(46)) + Theme.S(4);
                log.SetBounds(p, y, w, Math.Max(Theme.S(60), toolsCard.Height - y - p));
            };
            Controls.Add(toolsCard);
        }

        void AddTool(string text, string glyph, Action a, string confirm)
        {
            var b = new FlatButton(text, false, glyph);
            b.Click += (s, e) =>
            {
                if (confirm != null && MessageBox.Show(confirm, "CoreTune", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                b.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ => { try { a(); } finally { Ui(() => b.Enabled = true); } });
            };
            tools.Add(b);
            toolsCard.Controls.Add(b);
        }

        void RunCmd(string file, string args)
        {
            Ui(() => log.AppendText(Environment.NewLine + "> " + file + " " + args + Environment.NewLine));
            string o = Shell.Run(file, args, 60000);
            Ui(() => { log.AppendText(o.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine); Status("Tamamlandı: " + file + " " + args); });
        }

        public override void Activated()
        {
            tweakCard.RefreshStates();
            LoadAdapters();
            oPingLog.RefreshState();
            RefreshHistory();
            histTimer.Start();
        }

        public override void Deactivated() { histTimer.Stop(); }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            Place(speedCard, x, y, W, Theme.S(340));
            y += Theme.S(340) + Gap;
            Place(pingCard, x, y, W, Theme.S(360));
            y += Theme.S(360) + Gap;

            int cw = (W - Gap) / 2;
            int rh = regionCard.HeaderHeight - Theme.S(4) + btnRegion.Height + Theme.S(14) + regionList.PreferredHeight + Theme.S(6);
            int dh = dnsCard.HeaderHeight - Theme.S(4) + cbAdapter.Height * 2 + Theme.S(18) + btnDnsApply.Height + Theme.S(36) + dnsList.PreferredHeight + Theme.S(6);
            int h1 = Math.Max(rh, dh);
            Place(regionCard, x, y, cw, h1);
            Place(dnsCard, x + cw + Gap, y, cw, h1);
            y += h1 + Gap;

            int h2 = Math.Max(tweakCard.PreferredHeight, Theme.S(330));
            Place(tweakCard, x, y, cw, h2);
            Place(toolsCard, x + cw + Gap, y, cw, h2);
            y += h2 + Gap;
            Place(histCard, x, y, W, Theme.S(400));
            return y + Theme.S(400);
        }

        // ================= CANLI PING =================
        string TargetHost()
        {
            string t = (cbTarget.Text ?? "").Trim();
            int i = t.IndexOf(' ');
            if (i > 0) t = t.Substring(0, i);
            return t;
        }

        void TogglePing()
        {
            if (pinging)
            {
                pinging = false;
                btnPing.Text = "Başlat"; btnPing.Glyph = ""; btnPing.Primary = true; btnPing.Invalidate();
                Status("Ping ölçümü durduruldu.");
                return;
            }
            string host = TargetHost();
            if (host == "") return;
            samples.Clear();
            pingGraph.Clear();
            pinging = true;
            btnPing.Text = "Durdur"; btnPing.Glyph = ""; btnPing.Primary = false; btnPing.Invalidate();
            Status("Ping ölçülüyor: " + host);
            var th = new Thread(() => PingLoop(host)) { IsBackground = true };
            th.Start();
        }

        void PingLoop(string host)
        {
            using (var p = new Ping())
            {
                while (pinging)
                {
                    long ms = -1;
                    try
                    {
                        var r = p.Send(host, 2000);
                        if (r.Status == IPStatus.Success) ms = r.RoundtripTime;
                    }
                    catch { }
                    long val = ms;
                    Ui(() => AddSample(val));
                    for (int i = 0; i < 10 && pinging; i++) Thread.Sleep(100);
                }
            }
        }

        void AddSample(long ms)
        {
            samples.Add(ms);
            if (samples.Count > 300) samples.RemoveAt(0);
            pingGraph.Push(pingSeries, ms < 0 ? 0 : ms);
            pingGraph.Invalidate();

            var ok = samples.Where(v => v >= 0).ToList();
            double loss = samples.Count == 0 ? 0 : (samples.Count - ok.Count) * 100.0 / samples.Count;
            double jitter = 0;
            for (int i = 1; i < ok.Count; i++) jitter += Math.Abs(ok[i] - ok[i - 1]);
            if (ok.Count > 1) jitter /= (ok.Count - 1);
            double avg = ok.Count > 0 ? ok.Average() : -1;

            stats.Values = new[] {
                ms < 0 ? "zaman aşımı" : ms + " ms",
                ok.Count > 0 ? ok.Min() + " ms" : "—",
                avg >= 0 ? avg.ToString("0") + " ms" : "—",
                ok.Count > 0 ? ok.Max() + " ms" : "—",
                ok.Count > 1 ? jitter.ToString("0.0") + " ms" : "—",
                loss.ToString("0.#") + " %"
            };
            stats.Colors = new[] {
                Gfx.PingColor(ms), Color.Empty, avg >= 0 ? Gfx.PingColor(avg) : Color.Empty, Color.Empty,
                jitter < 5 ? Theme.Good : jitter < 15 ? Theme.Warn : Theme.Bad,
                loss == 0 ? Theme.Good : loss < 2 ? Theme.Warn : Theme.Bad
            };
            pingSeries.Color = avg >= 0 ? Gfx.PingColor(avg) : Theme.Accent;
            stats.Invalidate();
        }

        // ================= BÖLGE TESTİ =================
        static double TcpLatency(string host, int port)
        {
            IPAddress ip;
            try { ip = Dns.GetHostAddresses(host).First(a => a.AddressFamily == AddressFamily.InterNetwork); }
            catch { return -1; }
            var results = new List<double>();
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    using (var c = new TcpClient(AddressFamily.InterNetwork))
                    {
                        var sw = Stopwatch.StartNew();
                        var ar = c.BeginConnect(ip, port, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(2500)) continue;
                        c.EndConnect(ar);
                        sw.Stop();
                        results.Add(sw.Elapsed.TotalMilliseconds);
                    }
                }
                catch { }
            }
            if (results.Count == 0) return -1;
            results.Sort();
            return results[results.Count / 2];
        }

        void RunRegionTest()
        {
            btnRegion.Enabled = false;
            btnRegion.Text = "Ölçülüyor…";
            foreach (var it in regionList.Items) { it.Value = "…"; it.Fraction = 0; it.Highlight = false; it.Color = Theme.TextFaint; }
            regionList.Invalidate();
            Status("Sunucu bölgeleri test ediliyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = new double[Regions.Length];
                for (int i = 0; i < Regions.Length; i++)
                {
                    res[i] = TcpLatency(Regions[i][1], 443);
                    int idx = i; double v = res[i];
                    Ui(() =>
                    {
                        var it = regionList.Items[idx];
                        it.Value = v < 0 ? "ulaşılamadı" : v.ToString("0") + " ms";
                        it.Color = Gfx.PingColor(v);
                        it.Fraction = v < 0 ? 0 : (float)Math.Min(1, v / 250.0);
                        regionList.Invalidate();
                    });
                }
                Ui(() =>
                {
                    int best = -1;
                    for (int i = 0; i < res.Length; i++) if (res[i] >= 0 && (best < 0 || res[i] < res[best])) best = i;
                    if (best >= 0) regionList.Items[best].Highlight = true;
                    regionList.Invalidate();
                    btnRegion.Enabled = true;
                    btnRegion.Text = "Testi Başlat";
                    Status(best >= 0 ? "En yakın bölge: " + Regions[best][0] + " (" + res[best].ToString("0") + " ms)" : "Bölge testi tamamlandı.");
                });
            });
        }

        // ================= DNS =================
        List<NetworkInterface> adapters = new List<NetworkInterface>();

        void LoadAdapters()
        {
            string prev = cbAdapter.SelectedItem as string;
            adapters = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                             n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet))
                .ToList();
            cbAdapter.Items.Clear();
            foreach (var a in adapters) cbAdapter.Items.Add(a.Name);
            if (cbAdapter.Items.Count > 0)
            {
                int i = prev != null ? cbAdapter.Items.IndexOf(prev) : -1;
                cbAdapter.SelectedIndex = i >= 0 ? i : 0;
            }
            else lblDnsCur.Text = "Etkin ağ bağdaştırıcısı bulunamadı.";
        }

        void ShowCurrentDns()
        {
            try
            {
                string name = cbAdapter.SelectedItem as string;
                var ni = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Name == name);
                if (ni == null) return;
                var dns = ni.GetIPProperties().DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToArray();
                string label = dns.Length > 0 ? string.Join(", ", dns) : "—";
                foreach (var p in Providers) if (dns.Contains(p[1])) label += "  (" + p[0] + ")";
                lblDnsCur.Text = "Geçerli DNS: " + label;
            }
            catch { }
        }

        void ApplyDns()
        {
            string name = cbAdapter.SelectedItem as string;
            if (name == null) return;
            if (!Native.IsAdmin()) { MessageBox.Show("DNS değiştirmek için yönetici izni gerekir.", "CoreTune"); return; }
            int sel = cbDns.SelectedIndex;
            btnDnsApply.Enabled = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string q = "\"" + name + "\"";
                if (sel <= 0)
                {
                    RunCmd("netsh", "interface ipv4 set dnsservers name=" + q + " source=dhcp");
                }
                else
                {
                    var p = Providers[sel - 1];
                    RunCmd("netsh", "interface ipv4 set dnsservers name=" + q + " static " + p[1] + " primary validate=no");
                    RunCmd("netsh", "interface ipv4 add dnsservers name=" + q + " " + p[2] + " index=2 validate=no");
                }
                Shell.Run("ipconfig", "/flushdns", 15000);
                Ui(() => { btnDnsApply.Enabled = true; ShowCurrentDns(); Status("DNS ayarı uygulandı: " + name); });
            });
        }

        static byte[] DnsQuery(string host, ushort id)
        {
            var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (var part in host.Split('.'))
            {
                b.Add((byte)part.Length);
                b.AddRange(Encoding.ASCII.GetBytes(part));
            }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            return b.ToArray();
        }

        static double DnsLatency(string server)
        {
            string[] hosts = { "google.com", "youtube.com", "cloudflare.com", "steampowered.com", "microsoft.com", "riotgames.com" };
            var times = new List<double>();
            var rnd = new Random();
            foreach (var h in hosts)
            {
                try
                {
                    using (var u = new UdpClient())
                    {
                        u.Client.ReceiveTimeout = 2000;
                        u.Connect(IPAddress.Parse(server), 53);
                        var q = DnsQuery(h, (ushort)rnd.Next(1, 65535));
                        var sw = Stopwatch.StartNew();
                        u.Send(q, q.Length);
                        var ep = new IPEndPoint(IPAddress.Any, 0);
                        u.Receive(ref ep);
                        sw.Stop();
                        times.Add(sw.Elapsed.TotalMilliseconds);
                    }
                }
                catch { }
            }
            if (times.Count == 0) return -1;
            return times.Average();
        }

        void RunDnsTest()
        {
            btnDnsTest.Enabled = false;
            foreach (var it in dnsList.Items) { it.Value = "…"; it.Fraction = 0; it.Highlight = false; it.Color = Theme.TextFaint; }
            dnsList.Invalidate();
            Status("DNS sunucuları test ediliyor…");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var res = new double[Providers.Length];
                for (int i = 0; i < Providers.Length; i++)
                {
                    res[i] = DnsLatency(Providers[i][1]);
                    int idx = i; double v = res[i];
                    Ui(() =>
                    {
                        var it = dnsList.Items[idx];
                        it.Value = v < 0 ? "yanıt yok" : v.ToString("0") + " ms";
                        it.Color = v < 0 ? Theme.Bad : v < 25 ? Theme.Good : v < 60 ? Theme.Warn : Theme.Bad;
                        it.Fraction = v < 0 ? 0 : (float)Math.Min(1, v / 150.0);
                        dnsList.Invalidate();
                    });
                }
                Ui(() =>
                {
                    int best = -1;
                    for (int i = 0; i < res.Length; i++) if (res[i] >= 0 && (best < 0 || res[i] < res[best])) best = i;
                    if (best >= 0) { dnsList.Items[best].Highlight = true; cbDns.SelectedIndex = best + 1; }
                    dnsList.Invalidate();
                    btnDnsTest.Enabled = true;
                    Status(best >= 0 ? "En hızlı DNS: " + Providers[best][0] + " — uygulamak için 'Uygula'ya basın." : "DNS testi tamamlandı.");
                });
            });
        }
    }
}
