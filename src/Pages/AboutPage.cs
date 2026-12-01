using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CoreTune
{
    public class AboutPage : PageBase
    {
        public override string PageTitle { get { return "Hakkında"; } }
        public override string PageSubtitle { get { return "CoreTune " + Program.Version + " — Windows 10 / 11 için sistem ve oyun performans aracı"; } }

        Card about, safety;
        TextBlock aboutText, safetyText;
        FlatButton bBackup, bReadme;

        public AboutPage()
        {
            about = new Card { Title = "CoreTune nedir?" };
            aboutText = new TextBlock(
                "CoreTune; donanımınızı canlı izleyen, oyunlar için Windows'u optimize eden ve ağ gecikmesini ölçen hafif bir araçtır. " +
                "Ek bir çalışma zamanı gerektirmez, arka planda hizmet kurmaz ve internete veri göndermez.\r\n\r\n" +
                "•  Sistem Bilgisi — CPU, GPU, RAM, disk ve ağ için canlı grafikler ve ayrıntılı donanım raporu\r\n" +
                "•  Oyunlar & FPS — canlı FPS / %1 low, oyun üstü gösterge (Ctrl+Shift+F), otomatik oyun profilleri, oturum geçmişi\r\n" +
                "•  Performans — Nihai Performans güç planı, Oyun Modu, HAGS, MMCSS önceliği, fare ivmesi ve daha fazlası\r\n" +
                "•  Ağ & Ping — canlı ping/jitter/paket kaybı, sunucu bölgesi testi, DNS hız testi ve değiştirici\r\n" +
                "•  Temizlik — geçici dosyalar, önbellekler, hata raporları, Geri Dönüşüm Kutusu\r\n" +
                "•  Başlangıç — Windows ile açılan programları aç/kapa");
            aboutText.Color = Theme.Text;
            about.Controls.Add(aboutText);
            about.Arrange = () => aboutText.SetBounds(about.Pad, about.HeaderHeight - Theme.S(4), about.Width - about.Pad * 2, aboutText.MeasureHeight(about.Width - about.Pad * 2));
            Controls.Add(about);

            safety = new Card { Title = "Güvenlik ve Geri Alma" };
            safetyText = new TextBlock(
                "•  Her ayar uygulanmadan önce orijinal kayıt defteri değeri yedeklenir (" + Path.Combine(TweakEngine.DataDir, "backup.txt") + ").\r\n" +
                "•  Oyun & Performans sekmesindeki ‘Tümünü Geri Al’ düğmesi tüm değişiklikleri ilk haline döndürür.\r\n" +
                "•  Kaldırma sırasında ayarları geri alma seçeneği sunulur.\r\n" +
                "•  Büyük değişikliklerden önce ‘Geri Yükleme Noktası Oluştur’ düğmesini kullanmanız önerilir.\r\n" +
                "•  Kayıt defteri ayarları kullanıcı hesabınıza ve donanımınıza göre farklı sonuç verebilir; performans kazancı garanti edilmez.");
            safety.Controls.Add(safetyText);
            bBackup = new FlatButton("Yedek Klasörünü Aç", false, "");
            bBackup.Click += (s, e) => { Directory.CreateDirectory(TweakEngine.DataDir); Shell.Open(TweakEngine.DataDir); };
            bReadme = new FlatButton("Beni Oku", false, "");
            bReadme.Click += (s, e) =>
            {
                string p = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "BENIOKU.md");
                if (File.Exists(p)) Shell.Open("notepad.exe", "\"" + p + "\"");
                else MessageBox.Show("BENIOKU.md bulunamadı.", "CoreTune");
            };
            safety.Controls.Add(bBackup);
            safety.Controls.Add(bReadme);
            safety.Arrange = () =>
            {
                int p = safety.Pad, w = safety.Width - p * 2;
                int h = safetyText.MeasureHeight(w);
                safetyText.SetBounds(p, safety.HeaderHeight - Theme.S(4), w, h);
                int y = safety.HeaderHeight + h + Theme.S(6);
                bBackup.Location = new Point(p, y);
                bReadme.Location = new Point(p + bBackup.Width + Theme.S(10), y);
            };
            Controls.Add(safety);
        }

        protected override int Arrange(int width)
        {
            int x = M, W = width - M * 2, y = Theme.S(2);
            if (W < 200) return 0;
            int ah = about.HeaderHeight + aboutText.MeasureHeight(W - Theme.S(36)) + Theme.S(14);
            Place(about, x, y, W, ah);
            y += ah + Gap;
            int sh = safety.HeaderHeight + safetyText.MeasureHeight(W - Theme.S(36)) + Theme.S(6) + bBackup.Height + Theme.S(18);
            Place(safety, x, y, W, sh);
            return y + sh;
        }
    }
}
