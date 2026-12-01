using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace CoreTune
{
    /// <summary>
    /// GitHub Releases üzerinden sürüm denetimi ve kendini güncelleme.
    ///
    /// Güvenlik:
    ///   • Yalnızca bu deponun yayınları kabul edilir; indirme adresi https://github.com/{Repo}/releases/download/ ile başlamalıdır.
    ///   • Kurulum dosyası, yayındaki CoreTune_Setup.exe.sha256 ile SHA-256 olarak doğrulanır.
    ///   • Dosya %TEMP% yerine yalnızca yöneticilerin yazabildiği ProgramData\CoreTune\Temp klasörüne indirilir;
    ///     doğrulamadan sonra, yönetici olarak çalıştırılmadan önce başka bir hesap tarafından değiştirilemez.
    ///   • Gönderilen tek bilgi standart HTTP isteğidir (User-Agent: CoreTune/sürüm); kullanım verisi gönderilmez.
    /// </summary>
    public static class Updater
    {
        public const string SetupAsset = "CoreTune_Setup.exe";
        const string ShaAsset = "CoreTune_Setup.exe.sha256";
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\CoreTune";

        public class Release
        {
            public Version Version;
            public string Tag = "", Notes = "", PageUrl = "", SetupUrl = "", ShaUrl = "";
            public long SetupSize;
        }

        static string ApiUrl { get { return "https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest"; } }
        static string AssetPrefix { get { return "https://github.com/" + AppInfo.Repo + "/releases/download/"; } }
        public static string ReleasesPage { get { return "https://github.com/" + AppInfo.Repo + "/releases"; } }

        public static Version Current { get { return Version.Parse(AppInfo.Version); } }

        /// <summary>Açılışta ve 12 saatte bir otomatik denetim (Hakkında sekmesinden kapatılabilir).</summary>
        public static bool AutoCheck
        {
            get { return Settings.Bool("updateAutoCheck", true); }
            set { Settings.Set("updateAutoCheck", value); }
        }

        public static string LastCheckText
        {
            get { return Settings.Get("updateLastCheck", ""); }
            set { Settings.Set("updateLastCheck", value); }
        }

        /// <summary>
        /// Uygulama kurulum dosyasıyla kurulmuş kopya mı? Taşınabilir (build klasöründen / masaüstünden çalışan)
        /// kopyalar kendini güncellemez; kullanıcıya indirme sayfası gösterilir.
        /// </summary>
        public static bool IsInstalledCopy
        {
            get
            {
                try
                {
                    string loc;
                    using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var k = b.OpenSubKey(UninstallKey))
                        loc = k == null ? null : k.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(loc)) return false;
                    string exeDir = Path.GetDirectoryName(Path.GetFullPath(System.Windows.Forms.Application.ExecutablePath));
                    return string.Equals(Path.GetFullPath(loc).TrimEnd('\\'), exeDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            }
        }

        static HttpWebRequest Request(string url, int timeoutMs)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "CoreTune/" + AppInfo.Version;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            return req;
        }

        /// <summary>Son yayını getirir. Yayın yoksa veya ağ hatası olursa istisna fırlatır.</summary>
        public static Release FetchLatest()
        {
            var req = Request(ApiUrl, 15000);
            req.Accept = "application/vnd.github+json";
            string json;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                json = sr.ReadToEnd();

            var ser = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            var root = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new Exception("Yayın bilgisi okunamadı.");
            if (Bool(root, "draft") || Bool(root, "prerelease")) throw new Exception("Kararlı yayın bulunamadı.");

            var r = new Release
            {
                Tag = Str(root, "tag_name"),
                Notes = Str(root, "body"),
                PageUrl = Str(root, "html_url"),
            };
            Version v;
            if (!Version.TryParse(r.Tag.TrimStart('v', 'V'), out v)) throw new Exception("Yayın sürümü okunamadı: " + r.Tag);
            r.Version = v;

            var assets = root.ContainsKey("assets") ? root["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var a in assets.OfType<Dictionary<string, object>>())
                {
                    string name = Str(a, "name"), url = Str(a, "browser_download_url");
                    if (!url.StartsWith(AssetPrefix, StringComparison.Ordinal)) continue;
                    if (name == SetupAsset) { r.SetupUrl = url; r.SetupSize = a.ContainsKey("size") ? Convert.ToInt64(a["size"]) : 0; }
                    else if (name == ShaAsset) r.ShaUrl = url;
                }
            if (!r.PageUrl.StartsWith("https://github.com/" + AppInfo.Repo + "/", StringComparison.Ordinal)) r.PageUrl = ReleasesPage;
            return r;
        }

        public static bool IsNewer(Release r) { return r != null && r.Version > Current; }

        /// <summary>
        /// Kurulum dosyasını indirir ve doğrular; başarılıysa dosya yolunu döner. Hata mesajı <paramref name="error"/>'a yazılır.
        /// </summary>
        public static string Download(Release r, Action<string> progress, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(r.SetupUrl) || string.IsNullOrEmpty(r.ShaUrl))
            {
                error = "Yayında kurulum dosyası veya SHA-256 özeti eksik.";
                return null;
            }
            try
            {
                SecureFs.HardenDataDir(TweakEngine.DataDir);
                string dir = Path.Combine(TweakEngine.DataDir, @"Temp\update_" + r.Version);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);

                progress("Doğrulama özeti alınıyor…");
                string expected;
                using (var resp = (HttpWebResponse)Request(r.ShaUrl, 20000).GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.ASCII))
                    expected = new string(sr.ReadToEnd().Trim().TakeWhile(Uri.IsHexDigit).ToArray());
                if (expected.Length != 64)
                {
                    error = "SHA-256 özeti okunamadı.";
                    return null;
                }

                string path = Path.Combine(dir, SetupAsset);
                using (var resp = (HttpWebResponse)Request(r.SetupUrl, 30000).GetResponse())
                using (var src = resp.GetResponseStream())
                using (var dst = File.Create(path))
                {
                    long total = resp.ContentLength > 0 ? resp.ContentLength : r.SetupSize, done = 0;
                    var buf = new byte[81920];
                    int n, last = -1;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        done += n;
                        if (done > 200L * 1024 * 1024) throw new Exception("Beklenmeyen dosya boyutu.");
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        if (pct / 10 != last / 10) { last = pct; progress("İndiriliyor… %" + pct); }
                    }
                }

                progress("Doğrulanıyor…");
                string actual;
                using (var s = File.OpenRead(path))
                using (var h = SHA256.Create())
                    actual = BitConverter.ToString(h.ComputeHash(s)).Replace("-", "");
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(path); } catch { }
                    error = "İndirilen dosya doğrulanamadı (SHA-256 uyuşmuyor). Güvenlik için güncelleme iptal edildi.";
                    return null;
                }
                if (!SecureFs.IsAdminOnly(path))
                {
                    error = "Güncelleme dosyası güvenli bir klasöre yazılamadı.";
                    return null;
                }
                return path;
            }
            catch (Exception ex)
            {
                error = "İndirme başarısız: " + ex.Message;
                return null;
            }
        }

        /// <summary>Doğrulanmış kurulum dosyasını sessiz güncelleme kipinde başlatır (CoreTune'u kapatıp yeniden açar).</summary>
        public static void LaunchInstaller(string path)
        {
            Process.Start(new ProcessStartInfo(path, "/update") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) });
        }

        /// <summary>Önceki güncellemelerden kalan indirmeleri temizler (açılışta).</summary>
        public static void CleanupOldDownloads()
        {
            try
            {
                string tmp = Path.Combine(TweakEngine.DataDir, "Temp");
                if (!Directory.Exists(tmp)) return;
                foreach (var d in Directory.GetDirectories(tmp, "update_*"))
                    try { Directory.Delete(d, true); } catch { }
            }
            catch { }
        }

        /// <summary>Yayın notunu iletişim kutusunda gösterilecek kısa bir metne çevirir.</summary>
        public static string ShortNotes(Release r, int max)
        {
            string t = (r.Notes ?? "").Replace("\r", "").Replace("**", "").Replace("`", "").Trim();
            if (t.Length > max) t = t.Substring(0, max).TrimEnd() + "…";
            return t;
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
        }

        static bool Bool(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v is bool && (bool)v;
        }
    }
}
