using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    public class SystemPage : PageBase
    {
        public override string PageTitle { get { return "Sistem Bilgisi"; } }
        public override string PageSubtitle { get { return "İşlemci, bellek, ekran kartı ve depolama için canlı izleme ve donanım ayrıntıları"; } }

        GaugeCard gCpu, gRam, gGpu, gDisk;
        Card histCard;
        LineGraph graph;
        LineGraph.Series sCpu, sGpu, sRam;
        InfoCard live, cpuCard, gpuCard, ramCard, boardCard, osCard, diskCard, netCard;
        Card drivesCard, driverCard;
        TextBlock driverText;
        FlatButton bDriver;
        BarList drives;
        TextBlock section;
        FlatButton btnCopy, btnSave, btnTaskMgr;
        List<Card> infoCards = new List<Card>();
        System.Windows.Forms.Timer timer;
        bool loadStarted;

        public SystemPage()
        {
            gCpu = Gauge("İşlemci");
            gRam = Gauge("Bellek (RAM)");
            gGpu = Gauge("Ekran Kartı");
            gDisk = Gauge("Disk Etkinliği");

            histCard = new Card { Title = "Canlı Kullanım", Subtitle = "son 60 saniye" };
            graph = new LineGraph { BackColor = Theme.Card };
            sCpu = graph.Add("CPU", Theme.Accent);
            sGpu = graph.Add("GPU", Theme.Accent2);
            sRam = graph.Add("RAM", Theme.Good);
            histCard.Controls.Add(graph);
            histCard.Arrange = () => graph.SetBounds(Theme.S(8), histCard.HeaderHeight - Theme.S(6), histCard.Width - Theme.S(24), histCard.Height - histCard.HeaderHeight - Theme.S(8));
            Controls.Add(histCard);

            live = new InfoCard { Title = "Anlık Değerler", KeyRatio = 0.48f };
            Controls.Add(live);

            section = new TextBlock("Donanım Ayrıntıları") { Font = Theme.H2, Color = Theme.Text, Wrap = false };
            Controls.Add(section);
            btnCopy = new FlatButton("Raporu Kopyala", false, "");
            btnCopy.Click += (s, e) => { try { Clipboard.SetText(BuildReport()); Status("Sistem raporu panoya kopyalandı."); } catch { } };
            btnSave = new FlatButton("Rapor Kaydet", false, "");
            btnSave.Click += (s, e) => SaveReport();
            btnTaskMgr = new FlatButton("Görev Yöneticisi", false, "");
            btnTaskMgr.Click += (s, e) => Shell.Open("taskmgr.exe");
            Controls.Add(btnCopy); Controls.Add(btnSave); Controls.Add(btnTaskMgr);

            cpuCard = Info("İşlemci");
            gpuCard = Info("Ekran Kartı");
            driverCard = new Card { Title = "Ekran Kartı Sürücüsü", Subtitle = "güncel mi?" };
            driverText = new TextBlock("Okunuyor…") { Font = Theme.Body };
            bDriver = new FlatButton("Sürücü Sayfasını Aç", false, "");
            bDriver.Click += (s, e) =>
            {
                var i = DriverCheck.Get();
                if (i.AppPath != "") Shell.Open(i.AppPath);
                else if (i.Url != "") Shell.Open(i.Url);
            };
            driverCard.Controls.Add(driverText);
            driverCard.Controls.Add(bDriver);
            driverCard.Arrange = () =>
            {
                int p = driverCard.Pad, w = driverCard.Width - p * 2, y = driverCard.HeaderHeight - Theme.S(4);
                int th = driverText.MeasureHeight(w);
                driverText.SetBounds(p, y, w, th);
                bDriver.Location = new System.Drawing.Point(p, y + th + Theme.S(6));
            };
            Controls.Add(driverCard);
            infoCards.Add(driverCard);
            ramCard = Info("Bellek");
            drivesCard = new Card { Title = "Sürücüler", Subtitle = "doluluk" };
            drives = new BarList { BackColor = Theme.Card };
            drivesCard.Controls.Add(drives);
            drivesCard.Arrange = () => drives.SetBounds(drivesCard.Pad, drivesCard.HeaderHeight - Theme.S(2), drivesCard.Width - drivesCard.Pad * 2, drives.PreferredHeight);
            Controls.Add(drivesCard);
            infoCards.Add(drivesCard);
            diskCard = Info("Fiziksel Diskler");
            boardCard = Info("Anakart & BIOS");
            osCard = Info("İşletim Sistemi");
            netCard = Info("Ağ Bağdaştırıcıları");

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        GaugeCard Gauge(string title)
        {
            var g = new GaugeCard { Title = title };
            Controls.Add(g);
            return g;
        }

        InfoCard Info(string title)
        {
            var c = new InfoCard { Title = title };
            Controls.Add(c);
            infoCards.Add(c);
            return c;
        }

        public override void Activated()
        {
            if (loadStarted) { RefreshDrives(); return; }
            loadStarted = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!SysInfo.Loaded) SysInfo.Load();
                Ui(FillInfo);
            });
        }

        int CardHeight(Card c)
        {
            var ic = c as InfoCard;
            if (ic != null) return ic.PreferredHeight;
            if (c == drivesCard) return drivesCard.HeaderHeight + drives.PreferredHeight + Theme.S(8);
            if (c == driverCard && driverCard.Width > 50) return driverCard.HeaderHeight + driverText.MeasureHeight(driverCard.Width - Theme.S(36)) + Theme.S(6) + bDriver.Height + Theme.S(16);
            return Theme.S(200);
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int gh = Theme.S(150);
            int gw = (W - 3 * Gap) / 4;
            var gs = new[] { gCpu, gRam, gGpu, gDisk };
            for (int i = 0; i < 4; i++) Place(gs[i], x + i * (gw + Gap), y, gw, gh);
            y += gh + Gap;

            int hw = (W - Gap) * 64 / 100, lw = W - Gap - hw;
            int hh = Math.Max(Theme.S(310), live.PreferredHeight);
            Place(histCard, x, y, hw, hh);
            Place(live, x + hw + Gap, y, lw, hh);
            y += hh + Gap + Theme.S(6);

            int bh = btnCopy.Height;
            Place(section, x, y, Theme.S(260), bh);
            int bx = x + W;
            foreach (var b in new[] { btnSave, btnCopy, btnTaskMgr })
            {
                bx -= b.Width;
                Place(b, bx, y, b.Width, bh);
                bx -= Theme.S(10);
            }
            y += bh + Gap;

            int cols = W > Theme.S(1250) ? 3 : 2;
            int cw = (W - Gap * (cols - 1)) / cols;
            var colY = new int[cols];
            for (int i = 0; i < cols; i++) colY[i] = y;
            foreach (var c in infoCards)
            {
                int ci = 0;
                for (int i = 1; i < cols; i++) if (colY[i] < colY[ci]) ci = i;
                int h = CardHeight(c);
                Place(c, x + ci * (cw + Gap), colY[ci], cw, h);
                colY[ci] += h + Gap;
            }
            return colY.Max();
        }

        static string Short(string gpu)
        {
            return gpu.Replace("NVIDIA ", "").Replace("GeForce ", "").Replace("AMD ", "").Replace("(R)", "").Replace("(TM)", "").Trim();
        }

        void Tick()
        {
            var s = HwMonitor.Latest;
            if (s == null) return;
            var gpu = SysInfo.Gpus.Count > 0 ? SysInfo.Gpus[0] : null;

            string cpuL1 = s.CpuMhz > 0 ? (s.CpuMhz / 1000f).ToString("0.00") + " GHz" : (SysInfo.MaxMhz > 0 ? (SysInfo.MaxMhz / 1000f).ToString("0.00") + " GHz" : "");
            gCpu.Set(s.CpuPct, cpuL1, SysInfo.Cores > 0 ? SysInfo.Cores + " çekirdek • " + SysInfo.Threads + " iş parçacığı" : "");
            gRam.Set(s.RamPct, Gfx.SizePair(s.RamUsed, s.RamTotal), "Boş: " + Gfx.Size(s.RamTotal - s.RamUsed));
            string vram = s.VramUsed >= 0 && gpu != null && gpu.Vram > 0 ? "VRAM " + Gfx.SizePair(s.VramUsed, gpu.Vram) : (gpu != null ? Gfx.Size(gpu.Vram) + " VRAM" : "");
            gGpu.Set(s.GpuPct, gpu != null ? Short(gpu.Name) : "", vram);
            gDisk.Set(s.DiskPct, "Okuma " + Gfx.Speed(s.DiskRead), "Yazma " + Gfx.Speed(s.DiskWrite));

            // Kartların sağ üstünde sıcaklık. CPU: Ryzen/Intel 90-95 °C'ye kadar tasarım gereği çalışır;
            // GPU 83+ °C'de saat düşürmeye başlar; DDR5 modülleri 85 °C civarında yavaşlar.
            bool cpuReal = HwMonitor.CpuTempReal;
            if (s.CpuTemp > 0)
                gCpu.SetTemp((cpuReal ? "" : "~") + (int)Math.Round(s.CpuTemp) + " °C", TempColor(s.CpuTemp, 80, 90), cpuReal ? "" : "yaklaşık");
            else gCpu.SetTemp("", Theme.Text, "");
            if (s.RamTemp > 0) gRam.SetTemp((int)Math.Round(s.RamTemp) + " °C", TempColor(s.RamTemp, 60, 75), Lhm.RamTempCount > 1 ? "en sıcak modül" : "");
            else gRam.SetTemp("", Theme.Text, "");
            if (s.GpuTemp > 0) gGpu.SetTemp((int)Math.Round(s.GpuTemp) + " °C", TempColor(s.GpuTemp, 75, 85), "");
            else gGpu.SetTemp("", Theme.Text, "");

            graph.Push(sCpu, Math.Max(0, s.CpuPct));
            graph.Push(sGpu, Math.Max(0, s.GpuPct));
            graph.Push(sRam, s.RamPct);
            graph.Invalidate();

            live.Rows.Clear();
            live.Add("CPU frekansı", s.CpuMhz > 0 ? ((int)s.CpuMhz) + " MHz" : "—");
            live.Rows.Add(new[] { cpuReal ? "CPU sıcaklığı" : "CPU sıcaklığı (ACPI, yaklaşık)", s.CpuTemp > 0 ? ((int)s.CpuTemp) + " °C" : "Desteklenmiyor", TempLevel(s.CpuTemp, 80, 90) });
            live.Rows.Add(new[] { "RAM sıcaklığı", s.RamTemp > 0 ? ((int)s.RamTemp) + " °C" : (Lhm.Running ? "Modül sensörü yok" : "Sensör desteği kurulu değil"), TempLevel(s.RamTemp, 60, 75) });
            live.Rows.Add(new[] { "GPU sıcaklığı", s.GpuTemp > 0 ? ((int)s.GpuTemp) + " °C" : "Yalnızca NVIDIA", TempLevel(s.GpuTemp, 75, 85) });
            live.Add("GPU frekansı", s.GpuMhz > 0 ? ((int)s.GpuMhz) + " MHz" : "—");
            live.Add("GPU güç tüketimi", s.GpuPower > 0 ? s.GpuPower.ToString("0") + " W" : "—");
            live.Add("VRAM kullanımı", s.VramUsed >= 0 ? Gfx.Size(s.VramUsed) : "—");
            live.Add("İndirme", Gfx.Speed(s.NetDown));
            live.Add("Yükleme", Gfx.Speed(s.NetUp));
            live.Add("İşlemler / iş parçacıkları", s.Procs + " / " + s.Threads);
            live.Add("Çalışma süresi", (int)s.Uptime.TotalDays + "g " + s.Uptime.Hours + "s " + s.Uptime.Minutes + "dk");
            live.Invalidate();
        }

        static string TempLevel(float t, float warn, float bad)
        {
            if (t <= 0) return "";
            if (t < warn) return "good";
            if (t < bad) return "warn";
            return "bad";
        }

        static System.Drawing.Color TempColor(float t, float warn, float bad)
        {
            return t >= bad ? Theme.Bad : t >= warn ? Theme.Warn : Theme.Good;
        }

        void FillInfo()
        {
            cpuCard.Rows.Clear();
            cpuCard.Add("Model", SysInfo.CpuName);
            cpuCard.Add("Üretici", SysInfo.CpuVendor);
            cpuCard.Add("Çekirdek / İş parçacığı", SysInfo.Cores + " / " + SysInfo.Threads);
            cpuCard.Add("Temel frekans", SysInfo.MaxMhz > 0 ? SysInfo.MaxMhz + " MHz" : "");
            cpuCard.Add("L2 / L3 önbellek", (SysInfo.L2KB > 0 ? Gfx.Size(SysInfo.L2KB * 1024.0) : "—") + " / " + (SysInfo.L3KB > 0 ? Gfx.Size(SysInfo.L3KB * 1024.0) : "—"));
            cpuCard.Add("Soket", SysInfo.Socket);

            gpuCard.Rows.Clear();
            int gi = 0;
            foreach (var g in SysInfo.Gpus)
            {
                string pre = SysInfo.Gpus.Count > 1 ? "GPU " + (++gi) + " • " : "";
                gpuCard.Add(pre + "Model", g.Name);
                gpuCard.Add(pre + "Video belleği", g.Vram > 0 ? Gfx.Size(g.Vram) : "");
                gpuCard.Add(pre + "Sürücü", g.Driver + (g.DriverDate != "" ? "  (" + g.DriverDate + ")" : ""));
                if (g.Mode != "") gpuCard.Add(pre + "Ekran modu", g.Mode);
            }
            if (gpuCard.Rows.Count == 0) gpuCard.Add("Model", "Bulunamadı");

            ramCard.Rows.Clear();
            ramCard.Add("Toplam", Gfx.Size(SysInfo.RamTotal));
            ramCard.Add("Tür / Hız", (SysInfo.RamType != "" ? SysInfo.RamType + " • " : "") + (SysInfo.RamSpeed > 0 ? SysInfo.RamSpeed + " MT/s" : ""));
            ramCard.Add("Kullanılan yuva", SysInfo.RamSlotsUsed + (SysInfo.RamSlotsTotal > 0 ? " / " + SysInfo.RamSlotsTotal : ""));
            ramCard.Add("Üretici", SysInfo.RamMaker);
            foreach (var m in SysInfo.RamModules) { int i = m.IndexOf(':'); if (i > 0) ramCard.Add(m.Substring(0, i), m.Substring(i + 1).Trim()); }

            boardCard.Rows.Clear();
            boardCard.Add("Sistem", (SysInfo.PcMaker + " " + SysInfo.PcModel).Trim());
            boardCard.Add("Anakart", (SysInfo.BoardMaker + " " + SysInfo.Board).Trim());
            boardCard.Add("BIOS", SysInfo.Bios);
            boardCard.Add("BIOS tarihi", SysInfo.BiosDate);

            osCard.Rows.Clear();
            osCard.Add("Sistem", SysInfo.OsName);
            osCard.Add("Sürüm / Derleme", SysInfo.OsVersion + " • " + SysInfo.OsBuild);
            osCard.Add("Mimari", SysInfo.OsArch);
            osCard.Add("Kurulum tarihi", SysInfo.OsInstall);
            osCard.Add("Bilgisayar adı", SysInfo.ComputerName);
            osCard.Add("Kullanıcı", SysInfo.UserName);
            osCard.Rows.Add(new[] { "Yetki", Native.IsAdmin() ? "Yönetici" : "Standart (bazı ayarlar kapalı)", Native.IsAdmin() ? "good" : "warn" });

            diskCard.Rows.Clear();
            foreach (var d in SysInfo.Disks)
                diskCard.Add(Gfx.Size(d.Size) + " " + (d.Type + " " + d.Bus).Trim(), d.Model);
            if (diskCard.Rows.Count == 0) diskCard.Add("Disk", "Bulunamadı");

            netCard.Rows.Clear();
            foreach (var n in SysInfo.Nets)
            {
                netCard.Add(n.Kind + " • " + n.Name, n.Desc);
                netCard.Add("   IPv4 / Hız", (n.Ip != "" ? n.Ip : "—") + (n.Speed != "" ? "  •  " + n.Speed : ""));
            }
            if (netCard.Rows.Count == 0) netCard.Add("Bağlantı", "Etkin bağdaştırıcı yok");

            var di = DriverCheck.Get();
            if (di.Gpu == "") driverText.Text = "Ekran kartı bulunamadı.";
            else
            {
                string age = di.AgeDays < 0 ? "bilinmiyor" : di.AgeDays < 31 ? di.AgeDays + " gün önce" : (di.AgeDays / 30) + " ay önce";
                string verdict = di.AgeDays < 0 ? "" : di.AgeDays <= 120 ? "✓ Sürücünüz güncel görünüyor." :
                                 di.AgeDays <= 240 ? "Sürücünüz birkaç aylık. Yeni oyunlarda performans ve hata düzeltmeleri için güncellemeniz önerilir." :
                                 "⚠ Sürücünüz eski. Yeni oyunlarda düşük performans ve çökmelere yol açabilir — güncelleyin.";
                driverText.Text = di.Gpu + "\nSürüm: " + (di.Friendly != "" ? di.Friendly + "  (" + di.Version + ")" : di.Version) +
                                  "\nYayın tarihi: " + (di.DateText == "" ? "—" : di.DateText) + "  (" + age + ")\n" + verdict;
                driverText.Color = di.AgeDays > 240 ? Theme.Warn : Theme.Text;
                bDriver.Text = di.AppPath != "" ? (di.Vendor == "NVIDIA" ? "NVIDIA App'i Aç" : "AMD Adrenalin'i Aç") : "Sürücü Sayfasını Aç";
                bDriver.AutoWidth();
                bDriver.Visible = di.Url != "" || di.AppPath != "";
            }
            RefreshDrives();
            foreach (var c in infoCards) c.Invalidate();
            PerformLayout();
        }

        void RefreshDrives()
        {
            drives.Items.Clear();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable)) continue;
                    double used = d.TotalSize - d.TotalFreeSpace;
                    float frac = (float)(used / Math.Max(1, d.TotalSize));
                    var it = new BarList.Item();
                    it.Label = d.Name.TrimEnd('\\') + "  " + (string.IsNullOrEmpty(d.VolumeLabel) ? "Yerel Disk" : d.VolumeLabel);
                    it.Sub = d.DriveFormat;
                    it.Value = Gfx.Size(d.TotalFreeSpace) + " boş / " + Gfx.Size(d.TotalSize);
                    it.Fraction = frac;
                    it.Color = frac > 0.9f ? Theme.Bad : frac > 0.75f ? Theme.Warn : Theme.Accent;
                    drives.Items.Add(it);
                }
                catch { }
            }
            drives.Invalidate();
            PerformLayout();
        }

        string BuildReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("CoreTune Sistem Raporu — " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            sb.AppendLine(new string('=', 60));
            foreach (var c in infoCards)
            {
                var ic = c as InfoCard;
                sb.AppendLine();
                sb.AppendLine("[" + c.Title + "]");
                if (ic != null) foreach (var r in ic.Rows) sb.AppendLine("  " + r[0].Trim() + ": " + r[1]);
                else if (c == drivesCard) foreach (var it in drives.Items) sb.AppendLine("  " + it.Label + " (" + it.Sub + "): " + it.Value);
                else if (c == driverCard) foreach (var l in driverText.Text.Split('\n')) sb.AppendLine("  " + l);
            }
            return sb.ToString();
        }

        void SaveReport()
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "Metin dosyası (*.txt)|*.txt";
                dlg.FileName = "CoreTune-Rapor-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt";
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllText(dlg.FileName, BuildReport(), Encoding.UTF8);
                    Status("Rapor kaydedildi: " + dlg.FileName);
                }
            }
        }
    }
}
