# CoreTune 1.7.0 — Sistem & Oyun Performans Aracı

> **1.7.0:** **Otomatik güncelleme** — CoreTune açılışta ve 12 saatte bir GitHub'daki resmî yayınları denetler; yeni sürüm
> varsa size sorar, onaylarsanız kurulum dosyasını indirip SHA-256 ile doğrular, sessizce kurar ve yeni sürümle yeniden açılır.
> Oyun sırasında (CoreTune tepsideyken) araya girmez, yalnızca bildirim gösterir. Hakkında → Güncellemeler bölümünden elle
> denetlenebilir veya otomatik denetim kapatılabilir. Ayarlarınız korunur.
>
> **1.6.0:** **DLSS & Upscaler** sekmesi — ekran kartınızın hangi DLSS özelliklerini desteklediği
> (Süper Çözünürlük, Ray Reconstruction, Frame Generation, Çoklu Kare Üretimi, DLSS 5), DLSS için gereken Windows ayarları
> ve Steam / Epic / profil oyunlarınızdaki DLSS, FSR ve XeSS sürümleri. Yalnızca okur; oyun dosyalarına dokunmaz.
> **DLSS 5 Modu** sekmesi — DLSS 5'i desteklemeyen oyunlara DLSS5-Feeder'ın resmî kurulum betiğiyle DLSS 5 neural rendering
> kurar (hile korumalı oyunlar engellenir, tek tıkla geri alınır). **Düzeltme:** NVIDIA sürücüsü CoreTune açıkken güncellenince
> GPU sıcaklığı / frekansı okunamaz hâle geliyordu; artık birkaç saniyede kendiliğinden düzelir.
> **Performans:** modlar (Maksimum / Kaliteli / Varsayılan / Boşta Serin / Sessiz) artık açma-kapama anahtarlı tek kartta,
> güç planı modların içinde; yeni **Maksimum Performans** modu; **yapışkan tuşlar uyarısını kapatma**; **gereksiz Windows hizmetlerini**
> geri alınabilir şekilde devre dışı bırakma.
>
> **1.5.0:** **Vulkan ve OpenGL oyunlarda FPS** ölçümü (Windows grafik çekirdeği olaylarıyla; DirectX ölçümü aynı kaldı,
> oyun adının yanında ölçüm kaynağı gösterilir). **Güvenlik:** `ProgramData\CoreTune` klasörü yalnızca yöneticilerin yazabileceği
> şekilde kilitlenir, sensör kütüphanesi yüklenmeden önce doğrulanır, "Windows ile başlat" yalnızca kurulu sürümde açılabilir.
> **Kararlılık:** CoreTune oyun sırasında kapanırsa güç planı / Update hizmetleri / CPU modu sonraki açılışta geri yüklenir;
> "Her Şeyi Sıfırla" yalnızca CoreTune'un değiştirdiği ayarlara dokunur ve pencereyi dondurmaz; kaldırırken ayarlar geri
> alınmazsa yedek silinmez; takılan sistem komutları artık zaman aşımına uğrar.
>
> **1.4.1:** Sistem Bilgisi'ndeki **İşlemci, Bellek ve Ekran Kartı kartlarında sıcaklık** (sağ üstte, renkli);
> **RAM modül sıcaklığı** (DDR4/DDR5 SPD sensörü, sensör desteği kuruluysa). CPU sıcaklığında CCD değerinin Tctl ile
> karışıp yüksek görünmesi (ör. oyunda 75 °C) düzeltildi; artık varsayılan olarak AMD Tctl/Tdie gösterilir.
>
> **1.4.0 yenilikleri:** **Görev çubuğu widget'ı** (saatin yanında CPU / GPU / RAM / sıcaklık), **sıcaklık uyarıları**,
> **klavye testi** (tüm tuşlar, çift basma, NKRO), **benchmark modu** (önce / sonra karşılaştırma, Ctrl+Shift+B),
> **ekran kartı sürücüsü kontrolü**, **gereksiz uygulama kaldırıcı**, **ping geçmişi** (24 saat, sağlayıcıya rapor),
> **Windows Update duraklatma** ve oyun profillerine **kalıcı öncelik** / **oyunda güncellemeyi durdurma**.
>
> **1.3.0 yenilikleri:** **Gerçek CPU sıcaklığı ve gücü** (LibreHardwareMonitor + PawnIO, uygulama içinden tek tıkla kurulum),
> **her ayar için açıklama** (neden / ne kazandırır / yan etki / görüntü kalitesine etkisi / değişecek değerler),
> **hazır profiller** (Kaliteyi Koruyan Performans, Maksimum Performans, Dizüstü Oyun) ve uygulamadan önce önizleme,
> **güç planı karşılaştırması** (bilgisayarınızdaki gerçek değerlerle), **internet hız testi**,
> göstergede **ortalama FPS, min FPS ve CPU gücü**.
>
> **1.2.0 yenilikleri:** MSI Afterburner tarzı **Ekran Göstergesi** (istediğiniz kısayol tuşuyla aç/kapat,
> değer seçimi, boyut/renk/konum), **SSD / disk sağlık testi** (S.M.A.R.T. / NVMe), **disk hız testi**,
> **ölü piksel testi**, **takılı piksel onarıcı** ve **fare yenileme hızı (Hz) testi**.
>
> **1.1.0 yenilikleri:** Oyun profilleri (oyun açılınca otomatik performans modu), canlı FPS ölçümü,
> oyun üstü FPS göstergesi (Ctrl+Shift+F), FPS oturum geçmişi, Steam/Epic oyun tarayıcı,
> sistem tepsisinde çalışma ve Windows ile başlatma.

CoreTune; Windows 10 / 11 bilgisayarlar için donanımı canlı izleyen, Windows'u oyunlar
için optimize eden ve ağ gecikmesini ölçen hafif bir araçtır.

- Ek kurulum gerektirmez (Windows'ta hazır gelen .NET Framework 4.8 ile çalışır)
- Arka planda hizmet kurmaz, internete veri göndermez
- Yaptığı her ayarı yedekler ve tek tıkla geri alır

---

## 📦 Kurulum

### Yol 1 — Kurulum dosyası (önerilen)
1. Son sürümün kurulum dosyasını GitHub'dan indirin:
   [CoreTune_Setup.exe](https://github.com/engineertturkmenoglu/CoreTune/releases/latest/download/CoreTune_Setup.exe)
   (kaynaktan derlediyseniz `dist\CoreTune_Setup.exe`) ve çalıştırın.
2. Yönetici izni (UAC) penceresinde **Evet** deyin.
3. Kurulum klasörünü seçin (varsayılan `C:\Program Files\CoreTune`), masaüstü kısayolu
   isteyip istemediğinizi işaretleyin ve **Kur**'a basın.
4. Kurulum bitince Başlat menüsünde (ve isterseniz masaüstünde) **CoreTune** kısayolu oluşur.

Kurulu CoreTune (1.7.0 ve sonrası) yeni sürümleri kendisi bulur, size sorar ve onaylarsanız kendini günceller
(**Hakkında → Güncellemeler**). Elle güncellemek için yeni kurulum dosyasını çalıştırmanız da yeterli (düğme **Güncelle** olarak görünür).
Program
**Ayarlar → Uygulamalar** listesinde görünür.

### Yol 2 — Taşınabilir kullanım
`build\CoreTune.exe` dosyasını istediğiniz yere kopyalayıp doğrudan çalıştırabilirsiniz.

> Windows SmartScreen "Windows bilgisayarınızı korudu" uyarısı gösterirse
> **Ek bilgi → Yine de çalıştır** deyin. (Uygulama dijital olarak imzalı olmadığı için bu uyarı normaldir.)

---

## 🧭 Sekmeler

### 1. Sistem Bilgisi
| Bölüm | İçerik |
|---|---|
| Sürücü kontrolü | Ekran kartı sürücüsünün sürümü ve yaşı; eskiyse uyarı ve NVIDIA App / AMD Adrenalin / sürücü sayfasına tek tıkla erişim |
| Canlı göstergeler | CPU, RAM, GPU ve Disk kullanımı (halka gösterge + mini grafik) |
| Canlı Kullanım | Son 60 saniyelik CPU / GPU / RAM grafiği |
| Anlık Değerler | CPU frekansı, sıcaklıklar, GPU frekans/güç (NVIDIA), VRAM, indirme/yükleme hızı, çalışma süresi |
| Donanım Ayrıntıları | İşlemci, ekran kartı (gerçek VRAM), bellek modülleri, diskler (SSD/HDD/NVMe), sürücü doluluğu, anakart/BIOS, işletim sistemi, ağ bağdaştırıcıları |
| Rapor | Tüm bilgileri panoya kopyalama veya `.txt` olarak kaydetme |

### 2. Ekran Göstergesi (OSD)
MSI Afterburner / RivaTuner tarzı, oyunun üzerinde duran gösterge:

```
FPS   164 FPS   6,1 ms   121 %1 low
GPU   97 %   64 °C   2715 MHz   7400 MB
CPU   23 %   58 °C   5050 MHz
RAM   47 %   7700 MB
```

- **Kısayol tuşu atama** — kutuya tıklayıp istediğiniz tuşa / kombinasyona basın (ör. `F10`, `Ctrl+Shift+O`, `Alt+Z`).
  Bir kez basınca gösterge açılır, tekrar basınca kapanır. Varsayılan: `Ctrl + Shift + F`.
- **Gösterilecek değerler** — FPS, kare süresi, %1 low, GPU kullanımı / sıcaklığı / frekansı / gücü / VRAM,
  CPU kullanımı / sıcaklığı / frekansı, RAM yüzdesi / kullanılan RAM, saat. İstediğinizi açıp kapatın.
- **Görünüm** — konum (varsayılan **sol üst köşe**), 4 boyut, saydam (kenarlıklı yazı) veya yarı saydam panel,
  etiket rengi (Afterburner turuncusu, camgöbeği, beyaz, yeşil), eşiğe göre renklendirme.
- Canlı önizleme ile ayarlar anında görülür. Gösterge tıklamaları engellemez.
- Oyunda **Kenarlıksız / Pencereli tam ekran** modunu kullanın (özel/exclusive tam ekranda görünmeyebilir).

- **Ortalama FPS ve Min FPS** — gösterge her açıldığında sıfırdan başlar. Ortalama = toplam kare / toplam süre;
  Min = en düşük 1 saniyelik FPS (ilk 3 sn yükleme ve Alt+Tab boşlukları hariç).

**Gerçek sıcaklık sensörleri:** GPU sıcaklığı, frekansı ve gücü NVIDIA kartlarda sürücüden okunur.
İşlemcinin **gerçek** çekirdek sıcaklığı (AMD: Tctl/Tdie, Intel: Package) yalnızca bir çekirdek sürücüsüyle okunabilir —
MSI Afterburner ve HWiNFO da kendi sürücülerini kurar. CoreTune'da **Ekran Göstergesi → Gerçek Sensör Desteğini Kur**
düğmesi şunları yapar:
- Resmî GitHub sürümlerinden **LibreHardwareMonitor 0.9.6** kütüphanesini (6,6 MB, MPL-2.0) ve imzalı, açık kaynak
  **PawnIO 2.2.0** sürücüsünü (3,4 MB) indirir; dosyalar **SHA-256 parmak iziyle doğrulanır**, uyuşmazsa kurulum iptal edilir.
- Kütüphane CoreTune içinde çalışır (ayrı pencere açılmaz); CPU sıcaklığı ve paket gücü göstergede ve Sistem sekmesinde görünür.
- Aynı düğme **Sensör Desteğini Kaldır**'a dönüşür; CoreTune kaldırılırken de PawnIO'nun kaldırılması sorulur.
- Kurulmazsa Windows'un ACPI değeri gösterilir ve göstergede **~** işaretiyle "yaklaşık" olduğu belirtilir
  (test bilgisayarında ACPI 50-57 °C gösterirken gerçek Tctl değeri 60 °C idi).

### Widget & Uyarılar
- **Görev çubuğu widget'ı** — görev çubuğunda saatin hemen solunda (veya sağ alt köşede) CPU / GPU / RAM kullanımı,
  CPU / GPU sıcaklığı, indirme / yükleme hızı. Her zaman üstte durur, tıklamaları alttaki simgelere geçirir,
  tam ekran oyun / videoda otomatik gizlenir, açık / koyu görev çubuğuna göre renk değiştirir, 3 boyut seçeneği.
  CoreTune tepsideyken de çalışır (Windows ile başlat seçeneğiyle birlikte kullanın).
- **Sıcaklık uyarıları** — CPU veya GPU belirlediğiniz eşiği 10 sn boyunca aşarsa Windows bildirimi (en fazla 5 dakikada bir).
  Varsayılan eşikler: CPU 90 °C, GPU 85 °C.

### 3. Oyunlar & FPS
- **Benchmark** — 30 / 60 / 120 sn boyunca oyunun her karesi kaydedilir: ortalama, %1 low, %0,1 low, min / max FPS.
  "Not" alanına *önce* / *sonra* yazıp bir ayarın etkisini ölçün; aynı oyunun önceki sonucuyla yüzde farkı otomatik gösterilir.
  Oyun içinden **Ctrl + Shift + B** ile başlatıp durdurulur; kayıt sırasında göstergede kırmızı **REC** görünür.
- **Profil seçenekleri (yeni):** *Kalıcı işlem önceliği* (Windows'a kaydedilir, CoreTune kapalıyken de geçerli) ve
  *Oyun sırasında Windows Update'i durdur* (indirme / güncelleme hizmetleri oyun boyunca durur, oyun kapanınca yeniden başlar).
- **Canlı FPS** — FPS, kare süresi (ms), %1 low ve 10 sn ortalaması; 2 dakikalık FPS grafiği.
  Ön plandaki oyun otomatik seçilir. DirectX 9 / 10 / 11 / 12, **Vulkan ve OpenGL** oyunlarında çalışır
  (PresentMon ile aynı yöntem: Windows ETW "Present" olayları; Vulkan / OpenGL için Windows grafik çekirdeğinin
  (DxgKrnl) kare olayları). Oyun adının yanında ölçümün kaynağı (DirectX veya Vulkan/OpenGL) gösterilir.
- **FPS göstergesi (overlay)** — oyunun köşesinde FPS, kare süresi, %1 low, CPU/GPU kullanımı ve sıcaklığı, RAM.
  **Ctrl + Shift + F** ile her yerden açılıp kapanır; dört köşeden birine yerleştirilebilir; tıklamaları engellemez.
  Oyunda **Kenarlıksız / Pencereli tam ekran** modunu kullanın (özel/exclusive tam ekranda görünmeyebilir).
- **Oyun profilleri** — profilli bir oyun açıldığında otomatik olarak:
  - güç planını **Nihai** veya **Yüksek Performans**'a alır (oyun kapanınca eski plana döner),
  - oyunun işlem önceliğini **Normalin üstü** veya **Yüksek** yapar,
  - seçtiğiniz uygulamaları (ör. tarayıcı, OneDrive) normal şekilde kapatır,
  - FPS göstergesini açar ve oturumu kaydeder,
  - isteğe bağlı: oyunu **yüksek performanslı GPU**'ya zorlar (dizüstü / çift GPU).
- **Oyun ekleme** — *Oyunları Tara* (Steam ve Epic kütüphaneleri otomatik bulunur), *Çalışan Uygulamadan Ekle* veya *Exe Seç*.
- **Oturum geçmişi** — her oyun oturumu için süre, ortalama FPS, %1 low (son 12 oturum).
- **Arka planda çalışma** — pencereyi kapatınca sistem tepsisinde çalışmaya devam eder; isterseniz Windows açılışında
  UAC sormadan tepside başlar (Görev Zamanlayıcı). Tamamen kapatmak için tepsi simgesine sağ tıklayıp **Çıkış**.

### DLSS & Upscaler
- **Ekran kartı desteği** — kartınıza göre hangi DLSS özelliklerinin çalıştığı: Süper Çözünürlük ve Ray Reconstruction (RTX 20+),
  Frame Generation (RTX 40+), Çoklu Kare Üretimi ve DLSS 5 (RTX 50). Sürücü 90 günden eskiyse uyarı; NVIDIA App'e tek tıkla erişim.
- **Windows ayarları** — HAGS (Frame Generation için gerekli) ve Oyun Modu; Performans sekmesindeki ayarlarla aynıdır, yedeklenir ve geri alınır.
- **Oyunlarınızdaki DLSS sürümleri** — Steam / Epic kütüphaneleri ve oyun profilleri taranır; her oyun için DLSS Süper Çözünürlük,
  Frame Generation, Ray Reconstruction sürümü (ör. *DLSS 3.7 (3.7.20)*) ve FSR / XeSS / Streamline varlığı gösterilir.
  Çift tıklayınca DLSS dosyasının konumu açılır.
- CoreTune DLSS dosyalarını **değiştirmez** ve oyuna **enjekte etmez** (hile korumalarıyla sorun çıkmaz). Bir oyunda daha yeni
  DLSS modelini kullanmak için **NVIDIA App → Grafik → DLSS Override** kullanılır. DLSS 5 yalnızca oyun desteği eklendiğinde çalışır.
- Tanı: `CoreTune.exe --dlss-selftest rapor.txt` GPU desteğini ve bulunan tüm DLSS / FSR / XeSS dosyalarını yazar.

### DLSS 5 Modu
DLSS 5'i resmî olarak desteklemeyen oyunlarda DLSS 5 neural rendering. Kurulumu CoreTune'un kendisi yapmaz:
[DLSS5-Feeder](https://github.com/jlrouzies-fr/DLSS5-Feeder) projesinin (MIT) **resmî kurulum betiğini** (v2.0.0) çalıştırır.
Betik oyunun mimarisini ve grafik API'sini okur; ReShade (reshade.me), DLSS5-Feeder, **OptiScaler DLSS-NR** (Feeder'ın önerdiği,
~130 MB) ve NVIDIA NGX dosyalarını (GitHub) indirip oyun klasörüne kurar, ayarları yazar ve sonunda kurulumu doğrular.
Oyunda **Alt+C** → DLSS 5 Feeder menüsü, **Insert** → OptiScaler menüsü, **Home** → ReShade.

**Neural Rendering Ayarları** (sekmenin altında, kurulu oyun seçiliyken) — OptiScaler'ın oyun içi menüsündeki ayarların aynısı,
`OptiScaler.ini` → `[DlssNr]` bölümüne yazılır (diğer bölümlere dokunulmaz), oyunun bir sonraki açılışında geçerli olur:

| Ayar | Değer |
|---|---|
| Neural Rendering | Açık / kapalı |
| Stil | Standart · **Doğal (Natural)** · Sinematik |
| Yoğunluk | 0 (orijinal görüntü) – 1 (modelin görüntüsü) – 2 |
| Yerel yapı / Yerel ton | 0 – 2 (detay / ışık-kontrast) |
| Cilt yapısı | -1 (modelin varsayılanı) – 2 |
| Otomatik cilt maskesi | Açık / kapalı |
| Model geçişleri | 1 (normal) · 2 · 3 (2× / 3× GPU maliyeti) |

**Varsayılana Dön** tüm değerleri OptiScaler'ın kendi varsayılanına (`auto`) döndürür.

CoreTune'un eklediği güvenlik:
- **Betik doğrulanır** — sabit sürüm, SHA-256 parmak izi uyuşmazsa çalıştırılmaz. İndirme önbelleği yalnızca yöneticilerin
  yazabildiği `C:\ProgramData\CoreTune\Dlss5` klasöründedir.
- **Yalnızca oyun klasörü değişir** — betik `-NoElevate` ile çalışır: sistem geneline Vulkan katmanı veya Defender istisnası
  eklenmez (bu yüzden Vulkan oyunları desteklenmez).
- **Hile korumalı oyunlar engellenir** — EasyAntiCheat, BattlEye, Vanguard, EA AntiCheat, XIGNCODE, GameGuard klasörleri ile
  VAC / çevrimiçi oyunların (CS2, Dota 2, Rust, Apex, PUBG, Valorant, Age of Empires IV…) exe adları tanınır. CoreTune her oyunu
  tanıyamaz: **çevrimiçi / çok oyunculu oyunlarda kullanmayın**, oyuna DLL eklemek ban sebebidir.
- **Tek tıkla geri alma** — kurulumdan önce oyun klasörünün dosya listesi ve değişebilecek dosyaların (DLL, ini, eklenti)
  yedeği alınır. **Kaldır** eklenen her dosyayı siler, değişeni yedekten geri yükler, betiğin devre dışı bıraktığı dosyaları
  geri adlandırır. Geri alınamayan bir şey kalırsa listelenir (Steam / Epic'in "dosya bütünlüğünü doğrula" seçeneği onarır).
- Kurulum ayrı bir PowerShell penceresinde çalışır; betiğin soruları orada yanıtlanır. Tüm çıktı **Kurulum Kaydı**'nda saklanır.
- **DLSS 5 gerçekten çalışıyor mu?** — oyun bir kez açılıp kapatıldıktan sonra listede durum, günlüklerden okunur:
  *"● DLSS 5 çalışıyor (model 5,8 ms/kare)"* (OptiScaler.log'da DLSS-NR GPU süresi var) ya da
  *"⚠ Kurulu ama DLSS 5 devreye girmedi"* (oyun çalıştı ama yalnızca DLSS/DLAA çalıştı, neural model çalışmadı).
- **Yardımcı Modda Yeniden Kur** — devreye girmeyen oyunlarda (çoğunlukla DirectX 11, ör. God of War) kurulumu geri alır ve
  64-bit yardımcı işlem moduyla yeniden kurar: DLSS 5 oyunun içinde değil, `host64\` içindeki ayrı bir DirectX 12 işleminde çalışır
  (32-bit / DirectX 9 oyunlarında zaten bu yol kullanılır).
- Neural model yalnızca **RTX 50** serisinde çalışır; diğer kartlarda kurulum olur ama efekt devreye girmez (sekme bunu söyler).
- Tanı: `CoreTune.exe --dlss5-selftest rapor.txt` — hile koruması algılama, betiğin indirilip doğrulanması ve geçici bir sahte
  oyun klasöründe kur → kaldır döngüsünün klasörü birebir geri getirdiği test edilir (gerçek oyunlara dokunmaz).

### 4. Performans
**Performans Modları** — tek kartta, her biri **açma / kapama anahtarlı** ve tek seçimlik. Bir modu açmak güç planını,
işlemci ayarını ve Windows ayarlarını birlikte yapar; açık modun anahtarını kapatmak her şeyi Windows varsayılanına döndürür.
Açmadan önce neyin neden değişeceği gösterilir. Aynı modlar sistem tepsisinde **Performans Modu** menüsünde de var.

| Mod | İçerik | Güç planı | CPU |
|---|---|---|---|
| **Maksimum Performans** *(yeni)* | Kaliteli Performans'ın hepsi + Windows animasyon / saydamlık kapalı, güç kısıtlama yok, telemetri ve önerilen gereksiz hizmetler kapalı | Nihai Performans | turbo Agresif, EPP 0 |
| **Kaliteli Performans** *(önerilen)* | Oyun önceliği, Oyun Modu, HAGS, fare 1:1, yapışkan tuş uyarısı kapalı, ağ gecikmesi ayarları — Windows görünümü değişmez | Yüksek Performans | turbo Agresif, EPP 0 |
| **Dizüstü Oyun** *(yalnızca pilli cihazlarda)* | Pil ve ısıyı artırmayan oyun ayarları | Değiştirilmez | — |
| **Windows Varsayılanı** | CoreTune'un yaptığı her şey geri alınır | Dengeli | Windows ayarı |
| **Boşta Serin** | Oyun ayarları korunur; masaüstünde daha serin | Dengeli | turbo Verimli Agresif, EPP %50 |
| **Sessiz (Turbo Kapalı)** | Oyun ayarları korunur; çok serin / sessiz, oyunda %10–20+ kayıp | Dengeli | turbo kapalı |

**Güç planı** ayrı bir bölüm değildir: her mod kendi planını seçer, etkin plan kartın içindeki seçiciden de değiştirilebilir.
**"Güç planları ne değiştirir?"** penceresi Dengeli / Yüksek / Nihai planlarını sizin bilgisayarınızdaki **gerçek** değerlerle
(`powercfg`) karşılaştırır. **Nihai Performans kaliteyi düşürmez** — yalnızca güç tasarrufunu kapatır.

> **Hiçbir mod ve ayar oyunlarınızın grafik ayarlarına (çözünürlük, doku, gölge, kenar yumuşatma) veya
> ekran kartı sürücü ayarlarına dokunmaz.**

- **Her ayarın yanında ⓘ** düğmesi: neden, kazanç, yan etki, kalite etkisi ve değiştirilecek kayıt defteri değerleri.
- **Her Şeyi Sıfırla** · **Geri Yükleme Noktası** · **Güncellemeleri 7 Gün Duraklat / Sürdür**

**Oyun optimizasyonları:** Windows Oyun Modu · Game DVR kapatma · Donanım hızlandırmalı GPU
zamanlaması (HAGS) · Oyunlara yüksek CPU/GPU önceliği (MMCSS) · Arka plan CPU rezervini kaldırma ·
Fare ivmesini kapatma · **Yapışkan tuşlar uyarısını kapatma** (Shift'e 5 kez basınca çıkan pencere ve Filtre / İki Durumlu
Tuşlar kısayolları; anında etkili) · Tam ekran optimizasyonlarını kapatma

**Sistem optimizasyonları:** Güç kısıtlamayı kapatma · Animasyonları azaltma · Şeffaflığı kapatma ·
Arka plan uygulamalarını kısıtlama · Başlangıç gecikmesini kaldırma · Telemetriyi azaltma ·
Öneri/reklam bildirimlerini kapatma

**Gereksiz Windows hizmetleri** — her biri ayrı anahtar ve ⓘ açıklamasıyla. Hizmet **silinmez**: başlangıç türü
"Devre dışı" yapılıp durdurulur, orijinal tür yedeklenir; anahtarı kapatınca geri yazılır ve hizmet yeniden başlatılır
(silinen bir hizmet Windows güncellemelerini bozabilir ve geri getirilemez).
- *Önerilen (güvenli):* WAP Push (telemetri), İndirilen Haritalar, Faks, Mağaza Tanıtım Modu, Windows Hata Bildirimi,
  Windows Insider, Media Player Ağ Paylaşımı, Dağıtılmış Bağlantı İzleme — Maksimum Performans bunları kapatır.
- *Duruma göre:* Program Uyumluluk Yardımcısı, SysMain (HDD'de kapatmayın), Windows Arama (dosya araması yavaşlar),
  Konum (Hava Durumu / Haritalar), Yazdırma Biriktiricisi (yazıcı / PDF'e yazdır çalışmaz), Xbox Live (Game Pass çalışmaz).
- Bilgisayarda kurulu olmayan hizmetler listede görünmez.

### 5. Ağ & Ping
- **İnternet hız testi** — ping, jitter, indirme ve yükleme (Mbps), sunucu konumu. Cloudflare'in hız testi altyapısını
  kullanır (en yakın sunucu otomatik; test bilgisayarında İstanbul). İndirme 6, yükleme 4 paralel bağlantıyla ölçülür;
  ping, HTTP ek yükü içermeyen TCP bağlantı süresiyle ölçülür. Test ≈20 sn sürer ve hıza göre 100 MB – 1 GB veri kullanır.
  Kısa sürede çok sık test yapılırsa sunucu geçici sınır uygular; CoreTune bunu algılar ve sonucun güvenilir olmadığını söyler.
- **Ping geçmişi** — arka planda her 10 sn'de bir ping kaydı (7 gün saklanır); son 24 saatin grafiği, ortalama / en yüksek ping,
  paket kaybı ve "en kötü saat". **Raporu Kopyala** ile saatlik tabloyu internet sağlayıcınıza gönderebilir, CSV olarak kaydedebilirsiniz.
- **Canlı Ping Ölçer** — herhangi bir IP/alan adına anlık ping, en düşük/ortalama/en yüksek, **jitter** ve **paket kaybı**
- **Sunucu Bölgesi Gecikmesi** — Frankfurt, Stockholm, Londra, Paris, Milano, Bahreyn, Dubai, Tel Aviv, Virginia… hangisine en yakın olduğunuzu gösterir
- **DNS Hız Testi** — Cloudflare, Google, Quad9, OpenDNS, AdGuard'ı sizin bağlantınızda ölçer, en hızlısını önerir
- **DNS Değiştirici** — tek tıkla DNS değiştirme / otomatiğe döndürme
- **Ağ optimizasyonları** — Nagle algoritması, ağ kısıtlaması, Windows Update P2P paylaşımı
- **Ağ araçları** — DNS önbelleği temizleme, IP yenileme, Winsock / TCP-IP sıfırlama

### 6. Testler
- **Disk sağlığı (S.M.A.R.T.)** — her disk için sağlık durumu (İyi / Dikkat / Kötü), kalan ömür (%), sıcaklık,
  toplam yazılan / okunan veri (TB), çalışma saati, açılıp kapanma sayısı, güvensiz kapanmalar, yedek alan, medya hataları.
  NVMe disklerde doğrudan diskin sağlık kaydı (CrystalDiskInfo ile aynı kaynak), SATA disklerde Windows güvenilirlik sayaçları kullanılır.
- **Disk hız testi** — sıralı okuma/yazma (8 MB blok, 4 iş parçacığı) ve 4K rastgele okuma/yazma (QD1), MB/s.
  Windows önbelleği devre dışı bırakılarak gerçek disk hızı ölçülür; 512 MB / 1 GB / 4 GB test boyutu; geçici dosya otomatik silinir.
- **Klavye testi** — ekranda tam boyutlu Türkçe Q klavye (numpad dahil); basılan tuş yeşile döner. Win, PrtSc, Alt gibi
  tuşlar da yakalanır (test sırasında Başlat menüsü açılmaz). **Çift basma (chattering)** — tek basışın iki kez algılanması,
  mekanik arıza belirtisi — turuncu ile işaretlenir. Aynı anda kaç tuşun algılandığı (NKRO / ghosting) gösterilir.
- **Ölü piksel testi** — tam ekran siyah, beyaz, kırmızı, yeşil, mavi, gri… Tıklama / ok tuşlarıyla geçiş, Esc ile çıkış.
  Siyah ekran ışık sızmasını, gri ekran renk tekdüzeliğini de gösterir.
- **Takılı piksel onarıcı** — takılı pikselin üzerine sürüklenen, hızla renk değiştiren küçük pencere
  (⚠ ışığa duyarlı epilepsi riski olanlar kullanmamalıdır). Ölü (tamamen siyah) pikseller onarılamaz.
- **Fare yenileme hızı testi** — farenizin gerçek raporlama hızını (125 / 500 / 1000 / 4000 / 8000 Hz) ölçer.

### 7. Temizlik
Geçici dosyalar, Windows Temp, hata raporları, Windows Update önbelleği, DirectX/NVIDIA/AMD
gölgelendirici önbelleği, tarayıcı önbellekleri, küçük resim önbelleği ve Geri Dönüşüm Kutusu.
Ayrıca Disk Temizleme, SFC ve DISM onarım araçlarına kısayollar.

**Gereksiz uygulamalar** — Windows ile önceden yüklü gelen Mağaza uygulamalarını (Haberler, Hava Durumu, Solitaire, Clipchamp,
Cortana, Candy Crush…) listeler ve seçilenleri kaldırır. Xbox uygulamaları, Microsoft Store, Fotoğraflar, Hesap Makinesi gibi
önemli uygulamalar listede **yer almaz**; kullanılabilecek uygulamalar (Teams, Telefon Bağlantısı, Spotify…) varsayılan olarak seçili değildir.
Kaldırılan her uygulama Microsoft Store'dan tekrar yüklenebilir.

### 8. Başlangıç
Windows ile açılan programları listeler ve aç/kapa yapar (Görev Yöneticisi ile aynı yöntem, tamamen geri alınabilir).

---

## 🎯 Ölçüm doğruluğu

FPS ölçümü, uygulamaya gömülü bir test ile bilinen kare hızlarına karşı doğrulanmıştır
(`CoreTune.exe --fps-accuracy rapor.txt`, yönetici olarak):

| Test | Gerçek | CoreTune | Hata |
|---|---|---|---|
| 60 / 144 / 240 FPS sınırlı | 60 / 144 / 240 | 60 / 144 / 240 | %0 |
| Sınırsız (~9000 FPS) | 8979 | 8934 | −%0,5 |
| Gösterge açıkken 144 FPS | 144 | 144 | %0 |
| OpenGL 120 FPS sınırlı | 119,9 | 120,0 | %0 |
| Vulkan 90 FPS sınırlı | 89,9 | 90,0 | %0 |
| OpenGL / Vulkan sınırsız (~5100 / ~7600 FPS) | 5105 / 7576 | 5155 / 7421 | +%1 / −%2 |

- **GPU sıcaklığı / frekansı / gücü (NVIDIA):** sürücünün kendi kütüphanesinden (NVML) okunur; `nvidia-smi` ile birebir aynıdır.
- **CPU / GPU / RAM kullanımı:** Görev Yöneticisi ile aynı Windows sayaçları.
- **CPU sıcaklığı:** LibreHardwareMonitor çalışıyorsa gerçek değer; çalışmıyorsa Windows'un ACPI değeri
  (yaklaşık — göstergede **~** işaretiyle gösterilir).
- Oyun içi sayaçlar FPS'i farklı aralıklarla ortalayabilir; CoreTune son 1 saniyenin ortalamasını gösterir.
- Kenarlıksız modda oyunun üstünde duran herhangi bir pencere (CoreTune göstergesi, Xbox Game Bar widget'ları vb.)
  Windows'u ekranı birleştirmeye zorlayabilir; bu çok küçük bir gerçek kayıptır, ölçüm hatası değildir.

## 💻 Başka bilgisayarlarda kullanım (uyumluluk)

Kurulum dosyası herhangi bir Windows 10 (1903+) / Windows 11 bilgisayarda ek bir şey kurmadan çalışır.
Donanım otomatik algılanır; ayarlar ve profiller her bilgisayarda o bilgisayara özel tutulur.

| Özellik | Her PC'de çalışır mı? |
|---|---|
| Sistem bilgisi, CPU/GPU/RAM kullanımı, disk, ağ | ✅ Evet |
| FPS ölçümü ve gösterge | ✅ DirectX 9–12, Vulkan ve OpenGL oyunlar |
| GPU sıcaklığı / frekansı / gücü | ✅ NVIDIA · ⚠ AMD / Intel GPU'larda yalnızca LibreHardwareMonitor açıksa |
| CPU sıcaklığı | ⚠ Gerçek değer için LibreHardwareMonitor gerekir (Intel ve AMD) |
| SSD sağlığı | ✅ NVMe (tam), SATA (Windows sayaçları kadar) · ⚠ bazı USB/RAID kutularında okunamaz |
| Performans / ağ ayarları, temizlik, başlangıç | ✅ Evet |
| Nihai Performans güç planı | ⚠ Bazı dizüstülerde (Modern Standby) Windows izin vermez |

Bilinmesi gerekenler:
- Program **yönetici izni** ister (her açılışta UAC). "Windows ile başlat" seçeneği açıksa açılışta sormaz.
  Bu seçenek yalnızca kurulum dosyasıyla kurulmuş (Program Files) sürümde açılabilir; taşınabilir sürüm
  Masaüstü gibi standart kullanıcıların değiştirebildiği bir klasörde durduğu için güvenlik nedeniyle izin verilmez.
- `C:\ProgramData\CoreTune` klasörü her açılışta yalnızca yöneticilerin yazabileceği şekilde kilitlenir;
  yönetici olmayan bir hesabın bu klasöre eklediği dosyalar `.untrusted` uzantısıyla etkisiz hâle getirilir.
- Program dijital olarak imzalı olmadığı için **SmartScreen** uyarısı çıkabilir (*Ek bilgi → Yine de çalıştır*);
  bazı antivirüsler kayıt defteri değiştiren imzasız programlara şüpheyle bakabilir.
- Gösterge oyuna **enjekte edilmez** (ayrı bir pencere), bu yüzden Vanguard / EasyAntiCheat / BattlEye gibi
  hile korumalarıyla sorun çıkarmaz. Karşılığında özel (exclusive) tam ekranda görünmeyebilir.
  (İstisna: **DLSS 5 Modu** yalnızca siz bir oyuna kurduğunuzda o oyunun klasörüne ReShade ekler — hile korumalı oyunlarda kullanmayın.)
- Gösterge, oyunun açık olduğu monitörde belirir (çoklu monitör desteklenir).

## 🛡️ Güvenlik ve geri alma

- Her ayar uygulanmadan **önce** orijinal kayıt defteri değeri
  `C:\ProgramData\CoreTune\backup.txt` dosyasına yedeklenir.
- Bir ayarın anahtarını kapatmak onu orijinal değerine döndürür.
- **Tümünü Geri Al** yedekteki her şeyi geri yükler.
- Kaldırma sırasında "ayarlar geri alınsın mı?" diye sorulur (oyun profillerinin GPU tercihleri ve
  Windows ile başlatma görevi de temizlenir).
- Oyun profilleri ve oturumlar `C:\ProgramData\CoreTune\profiles.txt` / `sessions.txt` dosyalarında tutulur.
- "YENİDEN BAŞLATMA" etiketli ayarlar bilgisayar yeniden başlatılınca etkili olur.
- Performans kazancı donanıma göre değişir; hiçbir ayar mucize değildir. Bir sorun yaşarsanız
  ilgili ayarı kapatın veya **Tümünü Geri Al**'ı kullanın.

---

## 🗑️ Kaldırma

**Ayarlar → Uygulamalar → Yüklü uygulamalar → CoreTune → Kaldır**
(veya Denetim Masası → Programlar ve Özellikler).

---

## 🔧 Kaynaktan derleme

Gereken tek şey Windows 10/11 (içinde .NET Framework 4.8 ve C# derleyicisi zaten var).

```
build.bat
```

Çıktılar:
- `build\CoreTune.exe` — uygulama
- `dist\CoreTune_Setup.exe` — tek dosyalık kurulum sihirbazı (uygulama ve kaldırıcı içine gömülüdür)

İsteğe bağlı: [Inno Setup 6](https://jrsoftware.org/isdl.php) kuruluysa `installer\CoreTune.iss`
dosyasını derleyerek sihirbazlı, daha profesyonel bir kurulum dosyası (`dist\CoreTune_Setup_Inno.exe`) elde edebilirsiniz.

### Klasör yapısı
```
CoreTune\
├─ README.md             GitHub tanıtım sayfası
├─ BENIOKU.md            bu dosya
├─ build.bat             derle + kurulum dosyası üret
├─ app.manifest          yönetici izni, DPI, Windows 10/11 uyumluluğu
├─ assets\CoreTune.ico   uygulama simgesi
├─ src\
│  ├─ App\               Program.cs, MainForm.cs (pencere, kenar çubuğu), UpdateUi.cs
│  ├─ Core\              AppInfo.cs (sürüm), Updater.cs, tema, özel kontroller, donanım okuma, ayar motoru
│  └─ Pages\             her sekme için bir dosya
├─ installer\
│  ├─ Setup\SetupForm.cs kurulum sihirbazı + kaldırıcı (CoreTune_Setup.exe)
│  └─ CoreTune.iss       isteğe bağlı Inno Setup betiği
├─ docs\screenshots\     README görselleri
├─ tools\make-icon.ps1   simgeyi yeniden üretir
├─ .github\workflows\    release.yml: sürüm artınca derleyip GitHub Release yayınlar
├─ build\                derleme çıktısı
└─ dist\                 kurulum dosyası
```

---

## 🚀 Yol haritası (sonraki sürümler için fikirler)

- **Yerleşik CPU sıcaklık sensörü** — şu an LibreHardwareMonitor çalışıyorsa otomatik okunuyor (1.2.0); ileride ek program gerektirmeden
- ~~Oyun profilleri~~ ve ~~FPS göstergesi~~ — **1.1.0'da eklendi**
- ~~Vulkan / OpenGL FPS~~ — **eklendi** (DxgKrnl tabanlı ölçüm)
- **FPS benchmark modu** — belirli bir süre kayıt alıp önceki oturumlarla karşılaştırma, ayar değişikliği öncesi/sonrası
- **CPU çekirdek ataması** — profillere çekirdek (affinity) seçimi, X3D işlemcilerde V-Cache CCD tercihi
- **Zamanlayıcı çözünürlüğü (0.5 ms)** ve bekleme listesi (standby) RAM temizleme
- **Hizmet optimizasyonu** — gereksiz Windows hizmetlerini güvenli profil ile kapatma
- **Sürücü kontrolü** — GPU sürücüsü güncel mi? (NVIDIA/AMD sürüm karşılaştırma)
- **Gecikme testi geçmişi** — ping ölçümlerini kaydedip saat saat karşılaştırma (internet sağlayıcınıza kanıt)
- **Bloatware kaldırıcı** — önceden yüklü Mağaza uygulamalarını kaldırma
- **Sistem tepsisi modu** — küçültülünce tepside çalışma, sıcaklık uyarıları
- **Açık / koyu tema ve İngilizce dil desteği**
- ~~Otomatik güncelleme~~ — **1.7.0'da eklendi** · dijital imzalı kurulum dosyası

---

## ⚠️ Sorumluluk reddi

CoreTune sistem ayarlarını değiştirir. Tüm değişiklikler geri alınabilir şekilde tasarlanmış olsa da
kullanım sorumluluğu kullanıcıya aittir. Önemli değişikliklerden önce geri yükleme noktası oluşturun.
