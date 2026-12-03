<div align="center">

<img src="docs/screenshots/logo.png" width="72" alt="CoreTune simgesi">

# CoreTune

**Windows 10 / 11 için sistem ve oyun performans aracı**

Donanımınızı canlı izleyin, oyunlarda FPS ölçün, Windows'u tek tıkla oyuna hazırlayın —
her değişiklik açıklanır ve tek tıkla geri alınır.

[![Son sürüm](https://img.shields.io/github/v/release/engineertturkmenoglu/CoreTune?label=s%C3%BCr%C3%BCm&color=00b4d8)](https://github.com/engineertturkmenoglu/CoreTune/releases/latest)
![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.8-512bd4)
[![Derleme](https://img.shields.io/github/actions/workflow/status/engineertturkmenoglu/CoreTune/release.yml?label=yay%C4%B1n)](https://github.com/engineertturkmenoglu/CoreTune/actions/workflows/release.yml)

**[⬇ CoreTune_Setup.exe indir](https://github.com/engineertturkmenoglu/CoreTune/releases/latest/download/CoreTune_Setup.exe)** · [Sürüm notları](https://github.com/engineertturkmenoglu/CoreTune/releases) · [Kullanım kılavuzu](BENIOKU.md)

<img src="docs/screenshots/sistem-bilgisi.png" alt="CoreTune — Sistem Bilgisi" width="900">

</div>

---

## CoreTune nedir?

CoreTune; MSI Afterburner'ın oyun içi göstergesini, HWiNFO'nun donanım raporunu ve Windows'un dağınık performans
ayarlarını tek, hafif bir uygulamada toplar. Ek bir çalışma zamanı kurmaz (Windows'ta zaten olan .NET Framework 4.8
ile çalışır), arka planda hizmet kurmaz, kullanım verisi göndermez. Kurulum dosyası 1 MB'ın altındadır.

Temel ilkesi **şeffaflık ve geri alınabilirlik**: her ayarın yanında ne yaptığını, kazancını ve yan etkisini anlatan
bir ⓘ düğmesi vardır; uygulanan her kayıt defteri değeri önceden yedeklenir ve tek tıkla eski haline döner.

## Öne çıkanlar

| | |
|---|---|
| 🖥️ **Sistem Bilgisi** | CPU, GPU, RAM, disk ve ağ için canlı göstergeler; ayrıntılı donanım raporu; sürücü yaşı kontrolü |
| 🎮 **Oyunlar & FPS** | DirectX 9–12, **Vulkan ve OpenGL** oyunlarda FPS, kare süresi, %1 low; benchmark (önce / sonra karşılaştırma); oyun açılınca otomatik uygulanan profiller |
| 📊 **Ekran Göstergesi** | Afterburner tarzı oyun üstü gösterge (`Ctrl+Shift+F`); oyuna **enjekte edilmez**, hile korumalarıyla sorun çıkarmaz |
| ⚡ **Performans Modları** | Maksimum / Kaliteli Performans, Boşta Serin, Sessiz — güç planı, işlemci turbo ayarı ve Windows ayarları tek anahtarla |
| 🟢 **DLSS & Upscaler** | Kartınızın desteklediği DLSS özellikleri, oyunlarınızdaki DLSS / FSR / XeSS sürümleri; DLSS 5 neural rendering kurulumu (doğrulanmış resmî betikle) |
| 🌐 **Ağ & Ping** | İnternet hız testi, canlı ping / jitter / paket kaybı, sunucu bölgesi gecikmesi, 7 günlük ping geçmişi, DNS hız testi |
| 🧪 **Testler** | Disk sağlığı (S.M.A.R.T.) ve hız testi, klavye (çift basma, NKRO), ölü piksel, fare yenileme hızı |
| 🧹 **Temizlik & Başlangıç** | Geçici dosyalar ve önbellekler, gereksiz Mağaza uygulamaları, Windows ile açılan programlar |
| 🔔 **Widget & Uyarılar** | Görev çubuğunda saatin yanında CPU / GPU / RAM / sıcaklık; aşırı ısınma bildirimleri |
| 🔄 **Otomatik güncelleme** | Yeni sürümü GitHub'dan bulur, sorar, SHA-256 ile doğrulayıp kendini günceller |

## Ekran görüntüleri

| Ekran Göstergesi | Performans Modları |
|---|---|
| <img src="docs/screenshots/ekran-gostergesi.png" alt="Ekran Göstergesi"> | <img src="docs/screenshots/performans.png" alt="Performans"> |
| **DLSS & Upscaler** | **Widget & Uyarılar** |
| <img src="docs/screenshots/dlss.png" alt="DLSS & Upscaler"> | <img src="docs/screenshots/widget-uyarilar.png" alt="Widget & Uyarılar"> |

---

## İndirme ve kurulum

1. **[CoreTune_Setup.exe](https://github.com/engineertturkmenoglu/CoreTune/releases/latest/download/CoreTune_Setup.exe)** dosyasını indirin
   (her zaman son sürüm; eski sürümler [Releases](https://github.com/engineertturkmenoglu/CoreTune/releases) sayfasında).
2. Dosyayı çalıştırın. Windows **SmartScreen** "Windows bilgisayarınızı korudu" derse **Ek bilgi → Yine de çalıştır**'a basın
   (kurulum dosyası dijital olarak imzalı olmadığı için bu uyarı normaldir).
3. Yönetici izni (UAC) penceresinde **Evet** deyin.
4. Kurulum klasörünü seçin (varsayılan `C:\Program Files\CoreTune`), masaüstü kısayolunu işaretleyip **Kur**'a basın.
5. CoreTune Başlat menüsünden (ve istediyseniz masaüstünden) açılır; **Ayarlar → Uygulamalar** listesinde görünür.

İsterseniz dosyanın bütünlüğünü kontrol edebilirsiniz: her yayında `CoreTune_Setup.exe.sha256` dosyası vardır.

```powershell
(Get-FileHash .\CoreTune_Setup.exe -Algorithm SHA256).Hash
```

### Güncelleme

Kurulu CoreTune açılıştan kısa süre sonra ve 12 saatte bir yeni sürüm olup olmadığına bakar. Yeni sürüm varsa yenilikleri
gösterip **"Şimdi güncellensin mi?"** diye sorar; onaylarsanız kurulum dosyasını indirir, SHA-256 ile doğrular, sessizce kurar
ve yeni sürümle yeniden açılır. Ayarlarınız ve profilleriniz korunur. CoreTune tepsideyken (ör. oyun sırasında) araya girmez,
yalnızca bildirim gösterir. **Hakkında → Güncellemeler** bölümünden elle denetleyebilir veya otomatik denetimi kapatabilirsiniz.

> 1.6.0 ve öncesinde güncelleyici yoktur: o sürümleri kullananların 1.7.0'ı bir kez elle kurması gerekir, sonrası otomatiktir.

### Taşınabilir kullanım

Kurulum yapmadan denemek için `CoreTune.exe`'yi (kaynaktan derleyerek `build\` klasöründe oluşur) istediğiniz yerde çalıştırabilirsiniz.
Taşınabilir kopya kendini güncellemez ve güvenlik nedeniyle "Windows ile başlat" seçeneği yalnızca kurulu sürümde açılır.

### Kaldırma

**Ayarlar → Uygulamalar → CoreTune → Kaldır.** Kaldırıcı, CoreTune'un yaptığı ayarları geri almak isteyip istemediğinizi sorar.

### Sistem gereksinimleri

- Windows 10 (1903 ve sonrası) veya Windows 11
- .NET Framework 4.8 (Windows 10 / 11'de hazır gelir — ayrıca bir şey kurmanız gerekmez)
- Yönetici izni (FPS ölçümü ve sistem ayarları için)
- İsteğe bağlı: gerçek CPU sıcaklığı için uygulama içinden kurulabilen sensör desteği (LibreHardwareMonitor + PawnIO)

---

## Kaynaktan derleme

Ek bir araç gerekmez: Windows'ta hazır gelen .NET Framework C# derleyicisi (`csc.exe`) kullanılır.
Visual Studio, .NET SDK veya NuGet gerekmez.

```bat
git clone https://github.com/engineertturkmenoglu/CoreTune.git
cd CoreTune
build.bat
```

| Çıktı | Açıklama |
|---|---|
| `build\CoreTune.exe` | Uygulamanın kendisi (taşınabilir sürüm olarak doğrudan çalıştırılabilir) |
| `dist\CoreTune_Setup.exe` | Tek dosyalık kurulum sihirbazı — uygulamayı ve kaldırıcıyı içine gömer |

- `build.bat /q` derlemeyi sonunda beklemeden bitirir (otomasyon için).
- Uygulama `app.manifest` gereği **yönetici olarak** açılır; çalıştırınca UAC penceresi çıkar.
- Derleyici C# 5 sürümündedir: yeni kodda `?.`, `$"..."`, `=>` özellik gövdeleri gibi C# 6+ sözdizimi kullanmayın.

### Proje yapısı

```
CoreTune/
├─ README.md                 bu dosya (GitHub tanıtımı)
├─ BENIOKU.md                ayrıntılı kullanım kılavuzu ve sürüm notları
├─ build.bat                 derle + kurulum dosyası üret
├─ app.manifest              yönetici izni, DPI farkındalığı, Windows 10/11 uyumluluğu
├─ assets/CoreTune.ico       uygulama simgesi
├─ src/
│  ├─ App/                   Program.cs (giriş, tanı komutları), MainForm.cs (pencere, tepsi), UpdateUi.cs
│  ├─ Core/                  AppInfo.cs (sürüm), Updater.cs, tema, kontroller, sensörler, FPS, ayar motoru, güvenlik
│  └─ Pages/                 her sekme için bir dosya
├─ installer/
│  ├─ Setup/SetupForm.cs     kurulum sihirbazı, sessiz güncelleme (/update) ve kaldırıcı
│  └─ CoreTune.iss           isteğe bağlı Inno Setup betiği
├─ docs/screenshots/         README görselleri
├─ tools/make-icon.ps1       simgeyi yeniden üretir
└─ .github/workflows/
   └─ release.yml            sürüm artınca Windows'ta derleyip GitHub Release yayınlar
```

## Yeni sürüm yayınlama

Sürüm numarasının tek kaynağı [`src/Core/AppInfo.cs`](src/Core/AppInfo.cs). Yayın tamamen otomatiktir:

1. `AppInfo.Version` değerini artırın (ör. `1.7.0` → `1.7.1`).
2. İsteğe bağlı: [`BENIOKU.md`](BENIOKU.md)'nin başına `> **1.7.1:** …` satırıyla yenilikleri yazın — sürüm notu olarak bu kullanılır.
3. `main` dalına gönderin.

[Release iş akışı](.github/workflows/release.yml) Windows'ta derler, `CoreTune_Setup.exe` ve SHA-256 özetini `v1.7.1` adıyla
yayınlar. Sürüm numarası değişmediyse yeni yayın oluşturmaz, yani her gönderi sürüm çıkarmaz. Kurulu CoreTune'lar yayını
bir sonraki denetimde bulur. İş akışı **Actions → Release → Run workflow** ile elle de çalıştırılabilir.

## Tanı komutları

Sorun ayıklama ve doğrulama için uygulamaya gömülü testler (yönetici olarak, çoğu yalnızca okur):

| Komut | Ne yapar |
|---|---|
| `CoreTune.exe --fps-accuracy rapor.txt` | FPS ölçümünü bilinen kare hızlarına karşı doğrular |
| `CoreTune.exe --fps-selftest rapor.txt` | 10 sn FPS ölçümü yapıp sonucu yazar |
| `CoreTune.exe --sensor-selftest rapor.txt` | Sensör desteğini kurar ve okunan tüm sensörleri listeler |
| `CoreTune.exe --hw-selftest rapor.txt` | 16 sn canlı donanım okuması; ekran kartı sürücüsünün sıfırlanmasını taklit edip ölçümün kendini toparladığını doğrular |
| `CoreTune.exe --disk-selftest rapor.txt` | Her diskin sağlık (S.M.A.R.T.) değerlerini okuyup yazar |
| `CoreTune.exe --dlss-selftest rapor.txt` | GPU'nun DLSS desteğini ve bulunan DLSS / FSR / XeSS dosyalarını yazar |
| `CoreTune.exe --perf-selftest rapor.txt` | Performans modları ve hizmet kataloğunu kontrol eder (değiştirmez) |
| `CoreTune.exe --render-app klasör` | Tüm sekmeleri ekran dışında çizip PNG olarak kaydeder |
| `CoreTune.exe --revert-all` | CoreTune'un yaptığı tüm ayarları geri alır (kaldırıcı kullanır) |

## Güvenlik ve gizlilik

- **Geri alınabilir:** her ayar uygulanmadan önce orijinal değer `C:\ProgramData\CoreTune\backup.txt` dosyasına yedeklenir;
  **Her Şeyi Sıfırla** yalnızca CoreTune'un değiştirdiklerini geri yükler.
- **Yönetici dosyaları korunur:** `C:\ProgramData\CoreTune` yalnızca yöneticilerin yazabileceği şekilde kilitlenir; indirilen her
  dosya (sensör kütüphanesi, güncelleme, DLSS 5 betiği) %TEMP% yerine buraya iner ve **SHA-256** ile doğrulanır.
- **Oyunlara dokunmaz:** gösterge ayrı bir penceredir, oyuna enjekte edilmez. Grafik ayarlarına ve sürücü ayarlarına dokunulmaz.
  (İstisna: DLSS 5 Modu yalnızca siz kurarsanız o oyunun klasörüne dosya ekler; hile korumalı oyunlarda engellenir.)
- **Gizlilik:** kullanım verisi gönderilmez. İnternete çıkan istekler yalnızca sizin başlattığınız işlemler (hız testi, ping,
  sensör / DLSS kurulumu) ve kapatılabilir güncelleme denetimidir (GitHub'a standart bir istek).

## Ayrıntılı kılavuz

Her sekmenin tüm ayarları, ölçüm doğruluğu testleri, uyumluluk tablosu ve sürüm geçmişi için **[BENIOKU.md](BENIOKU.md)**.

## Sorumluluk reddi

CoreTune sistem ayarlarını değiştirir. Tüm değişiklikler geri alınabilir şekilde tasarlanmıştır, ancak kullanım sorumluluğu
kullanıcıya aittir. Büyük değişikliklerden önce uygulamadaki **Geri Yükleme Noktası** düğmesini kullanmanız önerilir.
Performans kazancı donanıma göre değişir.
