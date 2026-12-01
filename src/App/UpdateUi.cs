using System;
using System.Threading;
using System.Windows.Forms;

namespace CoreTune
{
    /// <summary>
    /// Güncelleme denetiminin kullanıcı tarafı: açılıştan 15 sn sonra ve 12 saatte bir sessizce denetler.
    /// Yeni sürüm varsa pencere açıksa sorar; CoreTune tepsideyse (ör. oyun oynanırken) araya girmez,
    /// yalnızca bildirim balonu gösterir — balona tıklanınca sorulur.
    /// </summary>
    public static class UpdateUi
    {
        static System.Windows.Forms.Timer timer;
        static MainForm form;
        static Updater.Release pending;
        static bool busy, offering, balloonHooked;

        public static event Action StatusChanged;

        public static string Status
        {
            get
            {
                string last = Updater.LastCheckText;
                return "Kurulu sürüm: " + AppInfo.Version + (last == "" ? "" : "   •   Son denetim: " + last);
            }
        }

        public static void Start(MainForm f)
        {
            form = f;
            Updater.CleanupOldDownloads();
            timer = new System.Windows.Forms.Timer { Interval = 15000 };
            timer.Tick += (s, e) =>
            {
                timer.Interval = 12 * 60 * 60 * 1000;
                if (Updater.AutoCheck) Check(false);
            };
            timer.Start();
        }

        /// <summary>Denetler. <paramref name="manual"/> true ise sonuç her durumda kullanıcıya söylenir.</summary>
        public static void Check(bool manual)
        {
            if (busy || form == null) return;
            busy = true;
            var th = new Thread(() =>
            {
                Updater.Release r = null;
                string err = null;
                try { r = Updater.FetchLatest(); }
                catch (Exception ex) { err = ex.Message; }
                busy = false;

                string stamp = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
                if (err != null) Updater.LastCheckText = stamp + " (bağlanılamadı)";
                else if (Updater.IsNewer(r)) Updater.LastCheckText = stamp + " — " + r.Version + " yayında";
                else Updater.LastCheckText = stamp + " — güncel";

                Ui(() =>
                {
                    if (StatusChanged != null) StatusChanged();
                    if (err != null)
                    {
                        if (manual) MessageBox.Show(form, "Güncelleme denetlenemedi:\n\n" + err, "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (!Updater.IsNewer(r))
                    {
                        if (manual) MessageBox.Show(form, "En güncel sürümü kullanıyorsunuz (" + AppInfo.Version + ").", "CoreTune", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    pending = r;
                    if (manual || (form.Visible && form.WindowState != FormWindowState.Minimized)) Offer();
                    else NotifyInTray();
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        static void NotifyInTray()
        {
            if (!balloonHooked && form.TrayIcon != null)
            {
                balloonHooked = true;
                form.TrayIcon.BalloonTipClicked += (s, e) =>
                {
                    if (pending == null) return;
                    form.RestoreWindow();
                    Offer();
                };
            }
            form.Balloon("CoreTune " + pending.Version + " yayında", "Güncellemek için bu bildirime tıklayın.");
        }

        static void Offer()
        {
            var r = pending;
            if (r == null || offering) return;
            offering = true;
            try
            {
                string notes = Updater.ShortNotes(r, 700);
                string head = "CoreTune " + r.Version + " yayında (sizdeki sürüm " + AppInfo.Version + ").";
                if (!Updater.IsInstalledCopy)
                {
                    var res = MessageBox.Show(form,
                        head + (notes == "" ? "" : "\n\nYenilikler:\n" + notes) +
                        "\n\nBu kopya kurulum dosyasıyla kurulmadığı için kendini güncelleyemiyor. İndirme sayfası açılsın mı?",
                        "CoreTune güncellemesi", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (res == DialogResult.Yes) Shell.Open(r.PageUrl);
                    pending = null;
                    return;
                }

                var ans = MessageBox.Show(form,
                    head + (notes == "" ? "" : "\n\nYenilikler:\n" + notes) +
                    "\n\nŞimdi güncellensin mi? CoreTune kapanıp birkaç saniye içinde yeni sürümle yeniden açılır. Ayarlarınız korunur.",
                    "CoreTune güncellemesi", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (ans != DialogResult.Yes) return;   // "Sonra": bir sonraki denetimde yeniden sorulur
                Install(r);
            }
            finally { offering = false; }
        }

        static void Install(Updater.Release r)
        {
            form.Balloon("CoreTune güncelleniyor", "Yeni sürüm indiriliyor ve doğrulanıyor…");
            form.UseWaitCursor = true;
            var th = new Thread(() =>
            {
                string err;
                string path = Updater.Download(r, msg => { }, out err);
                Ui(() =>
                {
                    form.UseWaitCursor = false;
                    if (path == null)
                    {
                        MessageBox.Show(form, err + "\n\nDilerseniz yeni sürümü elle indirebilirsiniz:\n" + r.PageUrl, "CoreTune güncellemesi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    try
                    {
                        Updater.LaunchInstaller(path);
                        pending = null;
                        form.ExitApp();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(form, "Kurulum başlatılamadı: " + ex.Message, "CoreTune güncellemesi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
            });
            th.IsBackground = true;
            th.Start();
        }

        static void Ui(Action a)
        {
            try
            {
                if (form != null && form.IsHandleCreated && !form.IsDisposed) form.BeginInvoke(a);
            }
            catch { }
        }
    }
}
