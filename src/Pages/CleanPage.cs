using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    public class CleanPage : PageBase
    {
        public override string PageTitle { get { return "Temizlik"; } }
        public override string PageSubtitle { get { return "Geçici dosyaları, önbellekleri ve hata raporlarını temizleyerek disk alanı kazanın"; } }

        class Target
        {
            public string Name, Desc;
            public Func<long> Measure;
            public Func<long> Clean;
            public CheckRow Row;
            public long Size = -1;
        }

        Card listCard, toolsCard;
        TextBlock summary;
        FlatButton btnScan, btnClean;
        List<Target> targets = new List<Target>();
        List<FlatButton> tools = new List<FlatButton>();
        bool scanned, busy;

        static string Env(string v) { return Environment.ExpandEnvironmentVariables(v); }
        static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }

        public CleanPage()
        {
            listCard = new Card { Title = "Temizlenecek Öğeler", Subtitle = "kullanımdaki dosyalar otomatik olarak atlanır" };
            Add("Kullanıcı geçici dosyaları", "%TEMP% klasöründeki uygulama artıkları", true, Path.GetTempPath());
            Add("Windows geçici dosyaları", "C:\\Windows\\Temp", true, Env(@"%WINDIR%\Temp"));
            Add("Hata raporları ve döküm dosyaları", "Windows Hata Bildirimi arşivi, çökme dökümleri", true,
                Env(@"%ProgramData%\Microsoft\Windows\WER\ReportArchive"), Env(@"%ProgramData%\Microsoft\Windows\WER\ReportQueue"),
                Path.Combine(Local, "CrashDumps"), Env(@"%WINDIR%\Minidump"));
            Add("Windows Update önbelleği", "İndirilmiş ve kurulmuş güncelleme dosyaları", false, Env(@"%WINDIR%\SoftwareDistribution\Download"));
            Add("DirectX / GPU gölgelendirici önbelleği", "Oyunlarda bozuk önbellek kaynaklı takılmaları giderir (ilk açılış biraz yavaş olabilir)", false,
                Path.Combine(Local, "D3DSCache"), Path.Combine(Local, @"NVIDIA\DXCache"), Path.Combine(Local, @"NVIDIA\GLCache"),
                Path.Combine(Local, @"AMD\DxCache"), Path.Combine(Local, @"AMD\DxcCache"), Path.Combine(Local, @"AMD\GLCache"));
            AddBrowserCache();
            var thumb = new Target { Name = "Küçük resim önbelleği", Desc = "Gezgin'in resim önizleme önbelleği (gerektiğinde yeniden oluşturulur)" };
            string tdir = Path.Combine(Local, @"Microsoft\Windows\Explorer");
            thumb.Measure = () => DirSize(tdir, "thumbcache_*.db", false);
            thumb.Clean = () => DeleteIn(tdir, "thumbcache_*.db", false);
            AddTarget(thumb, false);
            var rb = new Target { Name = "Geri Dönüşüm Kutusu", Desc = "Tüm sürücülerdeki silinmiş dosyalar — geri alınamaz" };
            rb.Measure = () => Native.RecycleBinSize();
            rb.Clean = () => { long s = Native.RecycleBinSize(); Native.EmptyRecycleBin(); return s; };
            AddTarget(rb, false);

            summary = new TextBlock("Boyutları görmek için ‘Tara’ya basın.") { Wrap = false, Font = Theme.BodyBold, Color = Theme.Text };
            btnScan = new FlatButton("Tara", false, "\uE721");
            btnClean = new FlatButton("Seçilenleri Temizle", true, "\uE74D");
            btnScan.Click += (s, e) => Scan();
            btnClean.Click += (s, e) => Clean();
            listCard.Controls.AddRange(new Control[] { summary, btnScan, btnClean });
            listCard.Arrange = () =>
            {
                int p = listCard.Pad, y = listCard.HeaderHeight - Theme.S(6);
                foreach (var t in targets) { t.Row.SetBounds(1, y, listCard.Width - 2, t.Row.Height); y += t.Row.Height; }
                y += Theme.S(10);
                btnClean.Location = new System.Drawing.Point(listCard.Width - p - btnClean.Width, y);
                btnScan.Location = new System.Drawing.Point(btnClean.Left - Theme.S(10) - btnScan.Width, y);
                summary.SetBounds(p, y, btnScan.Left - p - Theme.S(10), btnScan.Height);
            };
            Controls.Add(listCard);

            toolsCard = new Card { Title = "Windows Araçları", Subtitle = "yerleşik bakım araçları" };
            AddTool("Disk Temizleme", "\uEA99", () => Shell.Open("cleanmgr.exe"));
            AddTool("Depolama Ayarları", "\uEDA2", () => Shell.Open("ms-settings:storagesense"));
            AddTool("Sürücüleri Birleştir / Optimize Et", "\uE9F5", () => Shell.Open("dfrgui.exe"));
            AddTool("Sistem Dosyalarını Onar (SFC)", "\uE90F", () =>
            {
                if (MessageBox.Show("Yönetici komut isteminde 'sfc /scannow' çalıştırılacak. Tarama 10-20 dakika sürebilir. Devam edilsin mi?", "CoreTune", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                    Shell.Open("cmd.exe", "/k sfc /scannow");
            });
            AddTool("Windows İmajını Onar (DISM)", "\uE90F", () =>
            {
                if (MessageBox.Show("'DISM /Online /Cleanup-Image /RestoreHealth' çalıştırılacak (internet gerekir, 15-30 dk). Devam edilsin mi?", "CoreTune", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                    Shell.Open("cmd.exe", "/k DISM /Online /Cleanup-Image /RestoreHealth");
            });
            AddTool("Uygulamalar ve Özellikler", "\uE71D", () => Shell.Open("ms-settings:appsfeatures"));
            toolsCard.Arrange = () =>
            {
                int p = toolsCard.Pad, y = toolsCard.HeaderHeight - Theme.S(4), w = toolsCard.Width - p * 2;
                foreach (var b in tools) { b.SetBounds(p, y, w, Theme.S(38)); y += Theme.S(46); }
            };
            Controls.Add(toolsCard);
            BuildBloat();
        }

        // ---------- Gereksiz uygulamalar ----------
        Card bloatCard;
        FlatButton bBloatScan, bBloatRemove;
        TextBlock bloatInfo;
        readonly List<CheckRow> bloatRows = new List<CheckRow>();
        List<Bloat.App> bloatApps = new List<Bloat.App>();
        bool bloatScanned;

        void BuildBloat()
        {
            bloatCard = new Card { Title = "Gereksiz Uygulamalar", Subtitle = "Windows ile önceden yüklü gelen Mağaza uygulamaları" };
            bBloatScan = new FlatButton("Tara", false, "");
            bBloatRemove = new FlatButton("Seçilenleri Kaldır", true, "") { Enabled = false };
            bBloatScan.Click += (s, e) => ScanBloat();
            bBloatRemove.Click += (s, e) => RemoveBloat();
            bloatInfo = new TextBlock("Yalnızca kaldırılması güvenli uygulamalar listelenir. Xbox uygulamaları, Microsoft Store, Fotoğraflar, Hesap Makinesi, Not Defteri gibi " +
                "önemli uygulamalar listede yer almaz. Kaldırılan her uygulama istenirse Microsoft Store'dan tekrar yüklenebilir. Kullanabileceğiniz uygulamalar varsayılan olarak seçili değildir.") { Font = Theme.Small };
            bloatCard.Controls.AddRange(new Control[] { bBloatScan, bBloatRemove, bloatInfo });
            bloatCard.Arrange = () =>
            {
                int p = bloatCard.Pad, y = bloatCard.HeaderHeight - Theme.S(4), w = bloatCard.Width - p * 2;
                int ih = bloatInfo.MeasureHeight(w);
                bloatInfo.SetBounds(p, y, w, ih); y += ih + Theme.S(8);
                int cols = 2, cw = (bloatCard.Width - 2) / cols;
                for (int i = 0; i < bloatRows.Count; i++) bloatRows[i].SetBounds(1 + (i % cols) * cw, y + (i / cols) * bloatRows[i].Height, cw, bloatRows[i].Height);
                y += ((bloatRows.Count + cols - 1) / cols) * Theme.S(58) + Theme.S(8);
                bBloatScan.Location = new Point(p, y);
                bBloatRemove.Location = new Point(bBloatScan.Right + Theme.S(10), y);
            };
            Controls.Add(bloatCard);
        }

        int BloatHeight(int w)
        {
            return bloatCard.HeaderHeight + bloatInfo.MeasureHeight(w - Theme.S(36)) + Theme.S(8) + ((bloatRows.Count + 1) / 2) * Theme.S(58) + Theme.S(8) + bBloatScan.Height + Theme.S(16);
        }

        void ScanBloat()
        {
            bBloatScan.Enabled = false; bBloatScan.Text = "Taranıyor…"; bBloatScan.AutoWidth();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var apps = Bloat.Installed();
                Ui(() =>
                {
                    foreach (var r in bloatRows) { bloatCard.Controls.Remove(r); r.Dispose(); }
                    bloatRows.Clear();
                    bloatApps = apps;
                    foreach (var a in apps)
                    {
                        var r = new CheckRow(a.Name, a.Desc, a.Default) { First = bloatRows.Count < 2, BackColor = Theme.Card };
                        bloatRows.Add(r);
                        bloatCard.Controls.Add(r);
                    }
                    bloatScanned = true;
                    bBloatScan.Enabled = true; bBloatScan.Text = "Yeniden Tara"; bBloatScan.AutoWidth();
                    bBloatRemove.Enabled = apps.Count > 0;
                    bloatCard.Subtitle = apps.Count == 0 ? "gereksiz uygulama bulunamadı 👍" : apps.Count + " uygulama bulundu";
                    bloatCard.Invalidate();
                    PerformLayout();
                    bloatCard.PerformLayout();
                });
            });
        }

        void RemoveBloat()
        {
            var sel = new List<Bloat.App>();
            for (int i = 0; i < bloatRows.Count; i++) if (bloatRows[i].Checked) sel.Add(bloatApps[i]);
            if (sel.Count == 0) { MessageBox.Show("Kaldırılacak uygulama seçmediniz.", "CoreTune"); return; }
            if (MessageBox.Show("Şu uygulamalar kaldırılacak:\n\n" + string.Join("\n", sel.Select(a => "  • " + a.Name).ToArray()) +
                "\n\nİstediğinizde Microsoft Store'dan tekrar yükleyebilirsiniz. Devam edilsin mi?", "Gereksiz Uygulamalar", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            bBloatRemove.Enabled = false; bBloatScan.Enabled = false;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int ok = 0; var fails = new List<string>();
                foreach (var a in sel)
                {
                    Ui(() => Status("Kaldırılıyor: " + a.Name));
                    string err = Bloat.Remove(a);
                    if (err == null) ok++; else fails.Add(a.Name);
                }
                Ui(() =>
                {
                    Status(ok + " uygulama kaldırıldı.");
                    MessageBox.Show(ok + " uygulama kaldırıldı." + (fails.Count > 0 ? "\n\nKaldırılamayanlar: " + string.Join(", ", fails.ToArray()) : ""), "CoreTune");
                    ScanBloat();
                });
            });
        }

        void Add(string name, string desc, bool chk, params string[] dirs)
        {
            var t = new Target { Name = name, Desc = desc };
            t.Measure = () => dirs.Sum(d => DirSize(d, "*", true));
            t.Clean = () => dirs.Sum(d => DeleteIn(d, "*", true));
            AddTarget(t, chk);
        }

        void AddBrowserCache()
        {
            var roots = new[] {
                Path.Combine(Local, @"Google\Chrome\User Data"),
                Path.Combine(Local, @"Microsoft\Edge\User Data"),
                Path.Combine(Local, @"BraveSoftware\Brave-Browser\User Data"),
                Path.Combine(Local, @"Opera Software\Opera GX Stable"),
            };
            Func<List<string>> dirs = () =>
            {
                var list = new List<string>();
                foreach (var r in roots)
                {
                    if (!Directory.Exists(r)) continue;
                    var profiles = new List<string> { r };
                    try { profiles.AddRange(Directory.GetDirectories(r).Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile "); })); } catch { }
                    foreach (var p in profiles)
                        foreach (var c in new[] { @"Cache\Cache_Data", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" })
                        {
                            string d = Path.Combine(p, c);
                            if (Directory.Exists(d)) list.Add(d);
                        }
                }
                return list;
            };
            var t = new Target { Name = "Tarayıcı önbellekleri", Desc = "Chrome, Edge, Brave, Opera GX (açık tarayıcıların dosyaları atlanır; oturumlar silinmez)" };
            t.Measure = () => dirs().Sum(d => DirSize(d, "*", true));
            t.Clean = () => dirs().Sum(d => DeleteIn(d, "*", true));
            AddTarget(t, false);
        }

        void AddTarget(Target t, bool chk)
        {
            t.Row = new CheckRow(t.Name, t.Desc, chk) { First = targets.Count == 0 };
            t.Row.CheckedChanged += (s, e) => UpdateSummary();
            targets.Add(t);
            listCard.Controls.Add(t.Row);
        }

        void AddTool(string text, string glyph, Action a)
        {
            var b = new FlatButton(text, false, glyph);
            b.Click += (s, e) => a();
            tools.Add(b);
            toolsCard.Controls.Add(b);
        }

        public override void Activated()
        {
            if (!scanned) Scan();
            if (!bloatScanned) ScanBloat();
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int lh = listCard.HeaderHeight - Theme.S(6) + targets.Sum(t => t.Row.Height) + Theme.S(10) + btnScan.Height + Theme.S(18);
            int th = toolsCard.HeaderHeight - Theme.S(4) + tools.Count * Theme.S(46) + Theme.S(10);
            if (W > Theme.S(1000))
            {
                int tw = Theme.S(340);
                Place(listCard, x, y, W - tw - Gap, lh);
                Place(toolsCard, x + W - tw, y, tw, th);
                y += Math.Max(lh, th) + Gap;
            }
            else
            {
                Place(listCard, x, y, W, lh);
                y += lh + Gap;
                Place(toolsCard, x, y, W, th);
                y += th + Gap;
            }
            int bh = BloatHeight(W);
            Place(bloatCard, x, y, W, bh);
            return y + bh;
        }

        // ---------- dosya işlemleri ----------
        static long DirSize(string dir, string pattern, bool recursive)
        {
            long total = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (var f in Directory.GetFiles(dir, pattern))
                    try { total += new FileInfo(f).Length; } catch { }
                if (recursive)
                    foreach (var d in Directory.GetDirectories(dir))
                    {
                        try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                        total += DirSize(d, pattern, true);
                    }
            }
            catch { }
            return total;
        }

        static long DeleteIn(string dir, string pattern, bool recursive)
        {
            long freed = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (var f in Directory.GetFiles(dir, pattern))
                {
                    try
                    {
                        var fi = new FileInfo(f);
                        long len = fi.Length;
                        if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes = FileAttributes.Normal;
                        fi.Delete();
                        freed += len;
                    }
                    catch { }
                }
                if (recursive)
                    foreach (var d in Directory.GetDirectories(dir))
                    {
                        try
                        {
                            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                            freed += DeleteIn(d, "*", true);
                            Directory.Delete(d, false);
                        }
                        catch { }
                    }
            }
            catch { }
            return freed;
        }

        void UpdateSummary()
        {
            if (!scanned) return;
            long sel = targets.Where(t => t.Row.Checked && t.Size > 0).Sum(t => t.Size);
            long all = targets.Where(t => t.Size > 0).Sum(t => t.Size);
            summary.Text = "Seçili: " + Gfx.Size(sel) + "   •   Toplam bulunan: " + Gfx.Size(all);
        }

        void SetBusy(bool b)
        {
            busy = b;
            btnScan.Enabled = !b;
            btnClean.Enabled = !b;
        }

        void Scan()
        {
            if (busy) return;
            SetBusy(true);
            summary.Text = "Taranıyor…";
            foreach (var t in targets) { t.Row.Value = "…"; t.Row.Invalidate(); }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                foreach (var t in targets)
                {
                    long s = 0;
                    try { s = t.Measure(); } catch { }
                    var tt = t; long ss = s;
                    Ui(() => { tt.Size = ss; tt.Row.Value = Gfx.Size(ss); tt.Row.Invalidate(); });
                }
                Ui(() => { scanned = true; SetBusy(false); UpdateSummary(); Status("Tarama tamamlandı."); });
            });
        }

        void Clean()
        {
            if (busy) return;
            var sel = targets.Where(t => t.Row.Checked).ToList();
            if (sel.Count == 0) { MessageBox.Show("Temizlenecek öğe seçmediniz.", "CoreTune"); return; }
            string list = string.Join("\n", sel.Select(t => "  • " + t.Name + (t.Size >= 0 ? "  (" + Gfx.Size(t.Size) + ")" : "")).ToArray());
            if (MessageBox.Show("Şu öğeler kalıcı olarak silinecek:\n\n" + list + "\n\nBu işlem geri alınamaz. Devam edilsin mi?",
                "Temizlik", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            SetBusy(true);
            summary.Text = "Temizleniyor…";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                long freed = 0;
                foreach (var t in sel) { try { freed += t.Clean(); } catch { } }
                long f = freed;
                Ui(() =>
                {
                    SetBusy(false);
                    Status(Gfx.Size(f) + " alan boşaltıldı.");
                    MessageBox.Show(Gfx.Size(f) + " disk alanı boşaltıldı.\n\nKullanımdaki bazı dosyalar silinemediği için atlanmış olabilir.", "Temizlik", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    scanned = false;
                    Scan();
                });
            });
        }
    }
}
