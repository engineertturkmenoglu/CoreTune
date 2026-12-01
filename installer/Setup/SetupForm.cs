using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CoreTune.Setup
{
    static class SetupProgram
    {
        public const string AppName = "CoreTune";
        public const string Version = AppInfo.Version;
        public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\CoreTune";

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.Init();
            bool uninstall = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) ||
                             Path.GetFileName(Application.ExecutablePath).ToLowerInvariant().Contains("uninstall");
            if (uninstall) Uninstaller.Run();
            else if (args.Any(a => a.Equals("/update", StringComparison.OrdinalIgnoreCase))) SilentUpdate();
            else Application.Run(new SetupForm());
        }

        /// <summary>
        /// CoreTune'un kendi güncelleyicisi tarafından çağrılır: sihirbaz göstermeden mevcut kurulumun üzerine yazar,
        /// masaüstü kısayolu tercihini korur ve CoreTune'u yeniden başlatır.
        /// </summary>
        static void SilentUpdate()
        {
            string dest = ExistingLocation();
            if (string.IsNullOrEmpty(dest)) dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
            bool desktop = File.Exists(DesktopLnk);

            // Güncelleyen CoreTune kendini kapatıyor; kapanmasını kısa süre bekle, sonra zorla kapat.
            var sw = Stopwatch.StartNew();
            while (Process.GetProcessesByName(AppName).Length > 0 && sw.ElapsedMilliseconds < 10000) Thread.Sleep(250);

            try
            {
                InstallFiles(dest, desktop, (pct, msg) => { });
            }
            catch (Exception ex)
            {
                MessageBox.Show("CoreTune güncellemesi tamamlanamadı:\n\n" + ex.Message + "\n\nKurulum dosyasını elle çalıştırarak tekrar deneyebilirsiniz.",
                    "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            try { Process.Start(new ProcessStartInfo(Path.Combine(dest, "CoreTune.exe")) { WorkingDirectory = dest }); } catch { }
        }

        /// <summary>Dosyaları kopyalar, kısayolları ve kaldırma kaydını oluşturur (sihirbaz ve sessiz güncelleme ortak).</summary>
        public static void InstallFiles(string dest, bool desktop, Action<int, string> Report)
        {
            Report(5, "Çalışan CoreTune kapatılıyor…");
            KillApp();
            Thread.Sleep(300);

            Report(15, "Klasör oluşturuluyor…");
            Directory.CreateDirectory(dest);

            var asm = Assembly.GetExecutingAssembly();
            string[] files = { "CoreTune.exe", "BENIOKU.md" };
            int i = 0;
            foreach (var f in files)
            {
                Report(25 + i * 20, "Kopyalanıyor: " + f);
                using (var s = asm.GetManifestResourceStream(f))
                {
                    if (s == null) throw new Exception("Kurulum paketi bozuk: " + f + " bulunamadı.");
                    using (var o = File.Create(Path.Combine(dest, f))) s.CopyTo(o);
                }
                i++;
                Thread.Sleep(150);
            }

            Report(70, "Kaldırıcı hazırlanıyor…");
            string un = Path.Combine(dest, "uninstall.exe");
            if (!string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(un), StringComparison.OrdinalIgnoreCase))
                File.Copy(Application.ExecutablePath, un, true);

            Report(80, "Kısayollar oluşturuluyor…");
            string exe = Path.Combine(dest, "CoreTune.exe");
            Shortcut(StartMenuLnk, exe, dest, "Sistem ve oyun performans aracı");
            if (desktop) Shortcut(DesktopLnk, exe, dest, "Sistem ve oyun performans aracı");
            else try { File.Delete(DesktopLnk); } catch { }

            Report(90, "Windows'a kaydediliyor…");
            long size = new DirectoryInfo(dest).GetFiles().Sum(x => x.Length) / 1024;
            using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = b.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppName);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "CoreTune");
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dest);
                k.SetValue("UninstallString", "\"" + un + "\" /uninstall");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)size, RegistryValueKind.DWord);
            }
            Report(100, "Tamamlandı.");
        }

        public static string ExistingLocation()
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k = b.OpenSubKey(UninstallKey))
                    return k == null ? null : k.GetValue("InstallLocation") as string;
            }
            catch { return null; }
        }

        public static void KillApp()
        {
            foreach (var p in Process.GetProcessesByName(AppName))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
        }

        public static void Shortcut(string lnk, string target, string workDir, string desc)
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            object sh = Activator.CreateInstance(t);
            object l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
            var lt = l.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, l, new object[] { target });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, l, new object[] { workDir });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, l, new object[] { target + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, l, new object[] { desc });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
        }

        public static string StartMenuLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName + ".lnk"); } }
        public static string DesktopLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), AppName + ".lnk"); } }
    }

    public class SetupForm : Form
    {
        enum Step { Options, Installing, Done, Failed }
        Step step = Step.Options;
        TextBox tbPath;
        FlatButton bBrowse, bInstall, bCancel, bFinish;
        CheckRow cDesktop, cLaunch;
        int progress;
        string status = "", error = "";
        readonly bool update;

        public SetupForm()
        {
            Text = SetupProgram.AppName + " Kurulumu";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(640), Theme.S(430));
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            string existing = SetupProgram.ExistingLocation();
            update = !string.IsNullOrEmpty(existing);
            tbPath = new TextBox
            {
                Text = update ? existing : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SetupProgram.AppName),
                BackColor = Theme.Elevated,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
            };
            bBrowse = new FlatButton("Gözat…", false, "");
            bBrowse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog { Description = "Kurulum klasörünü seçin" })
                    if (d.ShowDialog(this) == DialogResult.OK) tbPath.Text = Path.Combine(d.SelectedPath, SetupProgram.AppName);
            };
            cDesktop = new CheckRow("Masaüstü kısayolu oluştur", "Tüm kullanıcıların masaüstüne CoreTune simgesi eklenir", true) { First = true, BackColor = Theme.Card };
            cLaunch = new CheckRow("Kurulumdan sonra CoreTune'u başlat", "Kurulum bitince uygulama otomatik açılır", true) { BackColor = Theme.Card };
            bInstall = new FlatButton(update ? "Güncelle" : "Kur", true, "") { Width = Theme.S(140) };
            bCancel = new FlatButton("İptal", false, null) { Width = Theme.S(110) };
            bFinish = new FlatButton("Bitir", true, "") { Width = Theme.S(140), Visible = false };
            bInstall.Click += (s, e) => StartInstall();
            bCancel.Click += (s, e) => Close();
            bFinish.Click += (s, e) => Close();
            Controls.AddRange(new Control[] { tbPath, bBrowse, cDesktop, cLaunch, bInstall, bCancel, bFinish });
            DoLayoutControls();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle, Theme.Sidebar);
        }

        void DoLayoutControls()
        {
            int p = Theme.S(28), w = ClientSize.Width - p * 2;
            int y = Theme.S(150);
            bBrowse.Location = new Point(p + w - bBrowse.Width, y);
            tbPath.SetBounds(p, y + (bBrowse.Height - tbPath.Height) / 2, w - bBrowse.Width - Theme.S(10), tbPath.Height);
            y += bBrowse.Height + Theme.S(18);
            cDesktop.SetBounds(p - Theme.S(18), y, w + Theme.S(36), cDesktop.Height);
            y += cDesktop.Height;
            cLaunch.SetBounds(p - Theme.S(18), y, w + Theme.S(36), cLaunch.Height);
            int by = ClientSize.Height - Theme.S(24) - bInstall.Height;
            bInstall.Location = new Point(ClientSize.Width - p - bInstall.Width, by);
            bCancel.Location = new Point(bInstall.Left - Theme.S(10) - bCancel.Width, by);
            bFinish.Location = bInstall.Location;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int p = Theme.S(28);
            // Üst bant
            var head = new Rectangle(0, 0, ClientSize.Width, Theme.S(108));
            using (var b = new SolidBrush(Theme.Sidebar)) g.FillRectangle(b, head);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var logo = new Rectangle(p, Theme.S(28), Theme.S(52), Theme.S(52));
            using (var br = new LinearGradientBrush(logo, Theme.Accent, Theme.Accent2, 45f))
            using (var path = Gfx.Round(logo, Theme.Sf(13)))
                g.FillPath(br, path);
            g.SmoothingMode = SmoothingMode.None;
            TextRenderer.DrawText(g, "", new Font(Theme.IconFont.FontFamily, 18f), logo, Color.White, Gfx.C);
            TextRenderer.DrawText(g, SetupProgram.AppName + " " + SetupProgram.Version, Theme.Title, new Point(logo.Right + Theme.S(14), Theme.S(28)), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "Sistem bilgisi • Oyun optimizasyonu • Ağ & ping araçları", Theme.Body, new Point(logo.Right + Theme.S(16), Theme.S(62)), Theme.TextDim, TextFormatFlags.NoPrefix);

            int w = ClientSize.Width - p * 2;
            if (step == Step.Options)
            {
                TextRenderer.DrawText(g, update ? "Mevcut kurulum güncellenecek. Kurulum klasörü:" : "Kurulum klasörü:", Theme.BodyBold, new Point(p, Theme.S(124)), Theme.Text, TextFormatFlags.NoPrefix);
            }
            else
            {
                string title = step == Step.Installing ? "Kuruluyor…" : step == Step.Done ? "Kurulum tamamlandı!" : "Kurulum başarısız";
                Color tc = step == Step.Failed ? Theme.Bad : step == Step.Done ? Theme.Good : Theme.Text;
                TextRenderer.DrawText(g, title, Theme.H2, new Point(p, Theme.S(140)), tc, TextFormatFlags.NoPrefix);
                var bar = new RectangleF(p, Theme.S(184), w, Theme.S(10));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Gfx.FillRound(g, bar, bar.Height / 2, Theme.Track);
                if (progress > 0)
                    using (var br = new LinearGradientBrush(new RectangleF(bar.X, bar.Y, bar.Width + 1, bar.Height), Theme.Accent, Theme.Accent2, 0f))
                    using (var path = Gfx.Round(new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * progress / 100f), bar.Height), bar.Height / 2))
                        g.FillPath(br, path);
                g.SmoothingMode = SmoothingMode.None;
                string msg = step == Step.Failed ? error : step == Step.Done
                    ? "CoreTune şu klasöre kuruldu:\n" + tbPath.Text + "\n\nBaşlat menüsünden" + (cDesktop.Checked ? " veya masaüstündeki kısayoldan" : "") + " açabilirsiniz.\nKaldırmak için: Ayarlar → Uygulamalar → CoreTune → Kaldır."
                    : status;
                TextRenderer.DrawText(g, msg, Theme.Body, new Rectangle(p, Theme.S(210), w, Theme.S(140)), Theme.TextDim, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak);
            }
        }

        void Report(int pct, string s)
        {
            BeginInvoke((Action)(() => { progress = pct; status = s; Invalidate(); }));
        }

        void StartInstall()
        {
            string dest = tbPath.Text.Trim();
            if (dest == "") return;
            step = Step.Installing;
            foreach (Control c in new Control[] { tbPath, bBrowse, cDesktop, cLaunch, bInstall, bCancel }) c.Visible = false;
            Invalidate();
            bool desktop = cDesktop.Checked;
            var th = new Thread(() =>
            {
                try
                {
                    Install(dest, desktop);
                    BeginInvoke((Action)(() =>
                    {
                        step = Step.Done; progress = 100; bFinish.Visible = true; Invalidate();
                        if (cLaunch.Checked) { try { Process.Start(Path.Combine(dest, "CoreTune.exe")); } catch { } }
                    }));
                }
                catch (Exception ex)
                {
                    BeginInvoke((Action)(() =>
                    {
                        step = Step.Failed; error = ex.Message; bFinish.Text = "Kapat"; bFinish.Visible = true; Invalidate();
                    }));
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Install(string dest, bool desktop)
        {
            SetupProgram.InstallFiles(dest, desktop, Report);
        }
    }

    static class Uninstaller
    {
        public static void Run()
        {
            const string T = "CoreTune Kaldırma";
            string dir = SetupProgram.ExistingLocation();
            if (string.IsNullOrEmpty(dir)) dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (MessageBox.Show("CoreTune bilgisayarınızdan kaldırılsın mı?", T, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            SetupProgram.KillApp();
            string exe = Path.Combine(dir, "CoreTune.exe");
            // Ayarlar başarıyla geri alınmadıysa orijinal değerlerin yedeği (backup.txt) silinmez.
            bool reverted = false;
            if (File.Exists(exe) &&
                MessageBox.Show("CoreTune ile yaptığınız sistem ayarları (oyun, ağ, sistem optimizasyonları) orijinal değerlerine geri alınsın mı?\n\n(Önerilir: Evet)",
                    T, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                try
                {
                    using (var p = Process.Start(exe, "--revert-all"))
                    {
                        if (p.WaitForExit(120000)) reverted = p.ExitCode == 0;
                        else { try { p.Kill(); } catch { } }
                    }
                }
                catch { }
            }

            try
            {
                var st = new ProcessStartInfo("schtasks.exe", "/delete /tn CoreTune /f") { CreateNoWindow = true, UseShellExecute = false };
                using (var sp = Process.Start(st)) sp.WaitForExit(10000);
            }
            catch { }
            try { File.Delete(SetupProgram.StartMenuLnk); } catch { }
            try { File.Delete(SetupProgram.DesktopLnk); } catch { }
            try
            {
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    b.DeleteSubKeyTree(SetupProgram.UninstallKey, false);
            }
            catch { }
            // CoreTune'un kurduğu PawnIO sürücüsü (gerçek CPU sıcaklığı için) — başka programlar da kullanıyor olabileceği için sorulur
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CoreTune");
            try
            {
                string sf = Path.Combine(data, "settings.txt");
                bool byUs = File.Exists(sf) && File.ReadAllLines(sf).Any(l => l.Trim() == "pawnioByCoreTune=1");
                if (byUs && MessageBox.Show("CoreTune, gerçek CPU sıcaklığı için PawnIO sürücüsünü kurmuştu.\n\nPawnIO sürücüsü de kaldırılsın mı?\n(FanControl, LibreHardwareMonitor gibi başka programlar kullanıyorsa ‘Hayır’ deyin.)",
                        T, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    {
                        string q = k == null ? null : k.GetValue("QuietUninstallString") as string;
                        if (!string.IsNullOrEmpty(q) && q.StartsWith("\""))
                        {
                            int i = q.IndexOf('"', 1);
                            var psi = new ProcessStartInfo(q.Substring(1, i - 1), q.Substring(i + 1).Trim()) { UseShellExecute = false, CreateNoWindow = true };
                            using (var up = Process.Start(psi)) up.WaitForExit(60000);
                        }
                    }
                }
            }
            catch { }
            string backup = Path.Combine(data, "backup.txt");
            bool keepBackup = !reverted && File.Exists(backup) && new FileInfo(backup).Length > 0;
            if (keepBackup)
            {
                // Yalnızca yedek kalır; CoreTune yeniden kurulursa "Tümünü Geri Al" ile orijinal değerler yine geri yüklenebilir.
                try
                {
                    foreach (var d in Directory.GetDirectories(data)) { try { Directory.Delete(d, true); } catch { } }
                    foreach (var f in Directory.GetFiles(data))
                        if (!string.Equals(Path.GetFileName(f), "backup.txt", StringComparison.OrdinalIgnoreCase)) { try { File.Delete(f); } catch { } }
                }
                catch { }
            }
            else { try { Directory.Delete(data, true); } catch { } }
            foreach (var f in new[] { "CoreTune.exe", "BENIOKU.md" }) { try { File.Delete(Path.Combine(dir, f)); } catch { } }

            MessageBox.Show(keepBackup
                    ? "CoreTune kaldırıldı.\n\nSistem ayarları geri alınmadığı için orijinal değerlerin yedeği silinmedi:\n" + backup +
                      "\n\nCoreTune'u yeniden kurup Performans → Tümünü Geri Al ile bu değerleri geri yükleyebilirsiniz."
                    : "CoreTune kaldırıldı.",
                T, MessageBoxButtons.OK, MessageBoxIcon.Information);

            // Kaldırıcı kapandıktan sonra kendini siler; klasör yalnızca boşsa kaldırılır (kullanıcı dosyalarına dokunulmaz).
            try
            {
                string un = Path.Combine(dir, "uninstall.exe");
                var psi = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + un + "\" & rmdir \"" + dir + "\"");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetTempPath();
                Process.Start(psi);
            }
            catch { }
        }
    }
}
