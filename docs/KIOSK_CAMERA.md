# Kiosk kamerası (T-481)

Layihə sahibinin tələbi (2026-11-27): kioskda USB kamera olsun, çəkdiyi görüntü
admindən verilən gün sayı qədər kioskun diskində saxlanılsın. Məqsəd həm təhlükəsizlik
(vandalizm, oğurluq), həm də "çap olmadı" mübahisələridir.

| Hissə | Nə edir | Tapşırıq |
|---|---|---|
| M1 | Yazılış, şifrələmə, saxlama müddəti və disk limiti, kameranın vəziyyəti, ekranda nişan | T-482 |
| M2 | Admin paneldən canlı və saxlanmış görüntüyə baxış, `camera.view` icazəsi, audit | T-483 |
| M3 | Sifarişə və refund müraciətinə bağlama, məxfilik siyasəti, lövhə | T-484 |

## 1. Necə açılır

- **Feature flag `kiosk_camera`** (Admin → Funksiya açarları): default **söndürülüdür**.
  Kamera hər kiosk üçün ayrıca açılır (kiosk override-ı). Flag açıq olmayan kioska
  konfiqurasiyada `camera` bölməsi gəlmir, ona görə həmin kiosk heç nə yazmır.
- **Ayarlar** (Admin → Parametrlər → Kiosk kamerası). Bütün kiosklar üçün eynidir:

| Ayar | Default | Hədd | Nə edir |
|---|---|---|---|
| `Camera.Mode` | `Activity` | `Activity` / `Continuous` | `Activity` rejimində yalnız kioskda kimsə olanda, telefon qoşulanda və ya çap gedəndə yazır, bir dəqiqə əvvəli və sonrası ilə. `Continuous` fasiləsiz yazır |
| `Camera.RetentionDays` | 2 | 1–31 | Görüntü kioskun diskində bu qədər gün qalır |
| `Camera.MaxDiskGb` | 20 | 1–500 | Görüntünün ən çox tuta biləcəyi yer; dolanda ən köhnəsi silinir |
| `Camera.Resolution` | `1280x720` | `640x480`, `1280x720`, `1920x1080` | Kadrın ölçüsü |
| `Camera.Fps` | 10 | 2–30 | Saniyədə kadr sayı |
| `Camera.Quality` | `Medium` | `Low` / `Medium` / `High` | Sıxılma dərəcəsi (T-486): aşağı keyfiyyət az yer tutur |

Rejim, ölçü və keyfiyyət paneldə açılan siyahıdan seçilir.

Dəyişiklik kiosklara dərhal gedir: konfiqurasiya yenilənir. Ölçü və ya kadr sayı
dəyişəndə FFmpeg yenidən başlayır. Kiosk hədləri özü də yoxlayır (31 gündən çox
saxlamır), dəyişdirilmiş backend də onu buna məcbur edə bilməz.

## 2. Kioskda nə baş verir

- Yazılışı **kiosk tətbiqi** aparır. Agent bunu etmir: Agent backend-ə danışmır,
  kameraya isə kioskun öz sessiyası çatır. FFmpeg **ayrıca proses** kimi işləyir, kod
  ona qoşulmur.
- Kameranı tapmaq:
  - Windows-da DirectShow ilə: FFmpeg-in `-list_devices` siyahısından birinci kamera.
  - Linux-da `/sys/class/video4linux` ilə: `index` faylı `0` olan birinci cihaz.
  - `Kiosk:CameraDevice` ilə konkret kamera seçmək olar.
- Kodlayıcı (H.264), sıra ilə:
  1. `libopenh264` (BSD; Windows LGPL build-ində var);
  2. `h264_mf` (Windows Media Foundation);
  3. `libx264` (Ubuntu-nun öz `ffmpeg` paketi).
  Heç biri yoxdursa kamera yazmır, səbəb kimi `noRecorder` göstərilir.
- Fayllar:
  - Saat dəqiqəsi ilə bölünən 1 dəqiqəlik fragmented MP4. Hər 2 saniyə diskə yazılır, ona
    görə elektrik kəsiləndə də yarımçıq fayl oynadılır.
  - Səs yazılmır.
- **Sıxılma** (T-487):
  - Əvvəlki kadrla eyni olan kadr atılır (`mpdecimate`). Ən azı 5 saniyədə bir kadr qalır
    ki, vaxt axsın.
  - Kodlayıcı sabit keyfiyyət rejimində işləyir, üstündə tavan var. CRF: Low 32, Medium 28,
    High 23. Tavan 720p, 10 kadr/san üçün 600 / 1020 / 1800 kbit/s.
  - Ölçülüb (Ubuntu FFmpeg, `libx264`, 720p, bir dəqiqə):

    | Səhnə | Əvvəl | Medium | Low |
    |---|---|---|---|
    | Boş kiosk (tərpənməz) | ~1,4 MB | **~30–40 KB** | ~5 KB |
    | Daim hərəkət | ~9 MB | ~7,6 MB | ~4,6 MB |

  - Fasiləsiz yazılışda boş saatlar demək olar yer tutmur. Gün ərzində yer, əsasən,
    kioskun önündə hərəkət olan vaxt qədərdir.
  - Şifrəli faylı zip ilə sıxmaq yer qazandırmır, çünki video artıq sıxılıb.
  - Kodlayıcı "irəli baxma" buferindən istifadə etmir (`zerolatency`). Tərpənməz
    səhnədə kadr 5 saniyədə bir gəlir, irəli baxan kodlayıcı dəqiqələrlə videonu yaddaşda
    saxlayardı, elektrik kəsiləndə isə o itərdi. Bu, sınaqda görüldü.
- Qovluq `CameraDirectory`:
  - Linux: `/var/lib/neoprint/camera`, `kiosk:kiosk 700`.
  - Windows: `C:\ProgramData\NeoPrint\camera`.
  - `writing/`: FFmpeg-in yazdığı açıq fayllar.
  - `sealed/`: şifrələnmiş dəqiqələr, adı `20261127T101500Z-60.npcam`.
- **Şifrələmə** (`NeoPrint.Crypto.CameraSegmentCipher`):
  - Hər dəqiqə üçün təzə 256 bitlik açar yaranır. Məzmun chunked AES-256-GCM ilə
    şifrələnir (`EnvelopeEncryptor`, hər chunk autentifikasiyalıdır).
  - Açar backend-in kamera açıq açarı ilə RSA-OAEP-SHA256 ilə bağlanır.
  - Kiosk **yalnız açıq açarı** bilir, öz yazdığını oxuya bilmir. Oğurlanmış kiosk ən çox
    yazılmaqda olan dəqiqəni göstərə bilər. `Activity` rejimində bura saxlanıb-saxlanmayacağı
    hələ bilinməyən sonrakı dəqiqə də əlavə olunur.
- **Backend açarı** (`camera_keys`):
  - RSA-3072, ilk lazım olanda yaranır.
  - Gizli açar backend-in KEK-i ilə şifrəli envelope obyekti kimi Mongo-da saxlanılır.
  - Kioska konfiqurasiyada yalnız `keyId` və `publicKey` gedir.
- **Silmə**, hər 5 dəqiqədən bir:
  - `RetentionDays`-dən köhnə fayllar silinir.
  - `MaxDiskGb`-ni aşanda ən köhnələr silinir.
  - Diskdə 3 GB-dan az boş yer qalanda yenə ən köhnələr silinir. Telemetriyanın "disk
    azdır" həddi 2 GB-dır, ona görə kamera kioskun çap üçün yerini heç vaxt yemir. Yer yenə
    çatmırsa yazılış dayanır (`diskFull`).
  - Kamera söndürüləndə qalan yazılar son məlum saxlama müddəti bitəndə silinir.
- **Çöküşdən sonra:** FFmpeg-in prosesi `ffmpeg.pid` faylından tapılır və növbəti
  başlanğıcda dayandırılır. Kamera açıq ikən tətbiq bağlananda son dəqiqələr rejimdən
  asılı olmayaraq şifrələnib saxlanılır.
- **Ekranda** (qanuni tələb):
  - Kamera yazdığı müddətdə başlıqda, bütün ekranlarda, "Videomüşahidə aparılır" nişanı
    görünür (`DESIGN_SYSTEM.md`).
  - Kamera yazmırsa nişan yoxdur.

## 2a. Fayl serveri (T-485)

Görüntü kioskun diskindən əlavə **fayl serverinə** də yazıla bilər.

- **Hara yazılır.** Admin → Saxlama səhifəsindəki S3 provayderlərindən biri (MinIO, RustFS və ya başqa S3) seçilir.
  - Hamı üçün: Parametrlər → Kiosk kamerası → `Camera.ArchiveProvider`, siyahıdan. Boşdursa heç bir kiosk serverə yazmır.
  - Kiosk üçün ayrıca: Kiosk → "Qiymət" sekmesi → "Kamera görüntüsü — fayl serveri". Seçimlər: ümumi ayar, "serverə yazılmasın" və ya başqa server. Bunun üçün `storage.manage` icazəsi lazımdır.
- **Necə gedir.**
  - Kiosk şifrəli dəqiqəni `POST /api/kiosks/me/camera/segments` ilə **backend-ə** göndərir, backend onu serverə yazır.
  - Kioskda serverin parolu yoxdur.
  - Serverə gedən fayl kioskun diskindəki eyni şifrəli fayldır. Onu yalnız backend-in kamera açarı açır, ona görə server özü də görüntünü görə bilmir.
  - Yer: provayderin Files bucket-i, `camera/{kiosk}/{il}/{ay}/{gün}/…npcam`.
- **Kiosk tərəfi.**
  - Göndərilən dəqiqə `sealed/sent/` qovluğuna köçür və kioskda da öz müddəti qədər qalır.
  - Ən köhnə dəqiqə əvvəl gedir, bir dövrədə ən çox 20 dəqiqə.
  - Server əlçatan deyilsə bir dəqiqə sonra yenidən cəhd olunur.
  - Eyni dəqiqəni ikinci dəfə göndərmək yeni yazı yaratmır.
  - Serverin heç vaxt qəbul etməyəcəyi dəqiqə (vaxtı və ya forması səhv) yalnız kioskda qalır, digərlərini saxlamır.
- **Saxlama müddəti.** `Camera.ArchiveRetentionDays`: default **30**, 1–365. Saatlıq iş vaxtı keçəni serverdən silir.
- **Nəzarət.** Admin → Kiosk → Vəziyyət → Kamera bölməsində "Serverə göndərilməyib" (dəqiqə sayı) və "Serverə son göndəriş" görünür.
- **Xətt.** Kiosk görüntünü internetlə göndərir. `Activity` rejimində və tərpənməz kadrlar atıldığı üçün adətən gündə yüzlərlə MB-dır. Fasiləsiz rejimdə və hərəkətli yerdə bir neçə GB ola bilər.

## 2b. Paneldən baxış (T-483)

Admin → Kiosk → **"Kamera"** tabı (`camera.view` icazəsi). Hər baxış audit jurnalına yazılır.

- **Canlı.**
  - **Video axını (T-507).** FFmpeg yazdığı görüntünü eyni zamanda ikinci H.264 axını kimi verir:
    - kameranın öz kadr sayı ilə (`Camera.Fps`, default 10);
    - eni ən çox 1280 piksel;
    - təxminən 1 Mbit/s (`Bitrate`-in "Medium"-u, 1280 × 10 kadr üçün 1020 kbit/s);
    - saniyədə bir açar kadr, hər açar kadrda bir fMP4 fraqmenti.
  - **Niyə JPEG-dən keçdik.** T-501-in JPEG kadrları (1280 px, keyfiyyət 4, saniyədə 6) kadr başına ~50–150 KB, yəni 3–8 Mbit/s yükləmə istəyirdi. Üstəlik hər kadr ayrıca sorğu idi. KSK-9002-də görüntü axıcı deyildi.
  - **Kiosk tərəfi.**
    - Axın FFmpeg-in standart çıxışına gedir. Kiosk onu başlığa (`ftyp` + `moov`) və fraqmentlərə (`moof` + `mdat`) bölür.
    - Yaddaşda yalnız son 3 saniyə qalır, diskə heç nə yazılmır.
    - "Canlı bax" basılanda kiosk hub-la xəbər alır. Əvvəl başlığı, sonra hər fraqmenti hazır olan kimi göndərir (`POST kiosks/me/camera/live/video`).
    - Xətt videodan yavaşdırsa, gözləyən fraqmentlər atılır və ən təzəsi gedir: görüntü geri qalmır, irəli tullanır.
    - FFmpeg yenidən başlayanda yeni axın (yeni başlıq) olur.
  - **Backend** başlığı və son 4 fraqmenti Redis-də saxlayır: fraqmentləri 10 saniyə, başlığı 10 dəqiqə.
  - **Panel.**
    - 250 ms-dən bir yenisini soruşur (`GET …/live/video?stream=&after=`). Başlayanda başlıq və ən təzə fraqment gəlir.
    - Görüntü brauzerin `<video>`-sunda MediaSource ilə oynayır, gecikmə 1–3 saniyədir. 2.5 saniyədən çox geri qalanda ən təzə yerə keçir.
    - Chrome-da kioskun FFmpeg build-indən (libopenh264) çıxan axınla yoxlanılıb: 9 saniyədə 90 kadr, 1280×720.
  - **Köhnə kiosk versiyası** (m20.22 və əvvəlki) hələ JPEG kadr göndərir. Panel 3 saniyə video gözləyir, gəlməsə kadrları əvvəlki kimi göstərir (`live/frame`).
  - Panel kadr istəməyi dayandıranda (düymə, tabdan çıxmaq, səhifəni bağlamaq) 20 saniyə ərzində kiosk da dayanır.
  - Kimsə baxmırsa kioskdan heç nə getmir.
  - Kamera `Activity` rejimində də canlı görünür: FFmpeg həmişə işləyir, yalnız boş dəqiqələr saxlanmır.
- **Yazılmış.**
  - Tarix, saat və müddət (5–60 dəqiqə) seçilir.
  - Fayl serverində (T-485) olan dəqiqələr dərhal oynayır.
  - Olmayanlar üçün **"Kioskdan gətir"** var: kiosk həmin aralığın şifrəli dəqiqələrini göndərir. Backend onları əsas saxlama provayderində **24 saat** saxlayır.
  - Kiosk oflayndırsa sorğunu qoşulanda yerinə yetirir: hub hadisəsi gəlir, kiosk 2 dəqiqədən bir də özü yoxlayır. Sorğu 24 saat açıq qalır.
  - Backend dəqiqəni açır və panelə MP4 kimi verir. Açıq görüntü serverdə saxlanmır: müvəqqəti fayl ötürmə bitəndə silinir.
  - Dəqiqə bitəndə növbətisi özü başlayır. "Bu dəqiqəni yüklə" MP4 faylını endirir.
  - **"Bütün aralığı yüklə (N dəqiqə)" (T-508)** aralığın bütün dəqiqələrini bir MP4 faylında verir.
    - Panel dəqiqələri bir-bir alır, hər biri audit-ə ayrıca baxış kimi yazılır.
    - Faylda başlıq bir dəfə yazılır. Hər dəqiqənin fraqmentləri əvvəlkinin bitdiyi yerdən davam edir (`tfdt` yenidən yazılır), nömrələr ardıcıl olur.
    - Fərqli ölçü və ya kodlayıcı ilə yazılmış dəqiqəyə çatanda fayl orada bitir və panel bunu deyir.
    - Yoxlanış: kioskun FFmpeg build-i ilə yazılmış 3 dəqiqə birləşdi. FFmpeg 38 kadrın hamısını xətasız oxudu, Chrome faylı ortasından başlayıb sona qədər oynatdı.
  - **Vebdə oynamırdı (T-508).** Panelin CSP-sində `media-src` yox idi, ona görə `default-src 'self'` `blob:` videonu bloklayırdı ("Media load rejected by URL safety check"). Yüklənən fayl isə işləyirdi. İndi CSP-də `media-src 'self' blob:` var.
  - **"Kioskdan gətir" (T-509).** Sorğu yalnız aralığı bütöv əhatə edəndə həmin aralığın sorğusu sayılır. Əvvəl qonşu aralığın "heç nə tapılmadı" cavabı yeni aralıqda da düyməni gizlədirdi. Tarix, saat və ya müddət dəyişəndə köhnə nəticə gizlənir, "Göstər" yeni aralığı soruşur.
- **Trafik.**
  - Canlı baxış saniyədə təxminən 125 KB-dır (≈1 Mbit/s, 1280 px, 10 kadr). JPEG kadrlarla eyni keyfiyyət 3–8 Mbit/s idi.
  - Bir dəqiqəni gətirmək 1–8 MB-dır: keyfiyyətdən və hərəkətdən asılıdır.

## 2c. Sifarişdən və refund müraciətindən baxış (T-484)

- **Harada:** sifarişin detalında və refund araşdırmasında (Pul → Şübhəli işlər) **"Kamera görüntüsü"** düyməsi var. Yalnız `camera.view` və `kiosks.view` icazəsi olan görür.
- **Nə edir:** kioskun səhifəsini "Kamera" tabında açır: `/kiosks/{id}?tab=camera&at=<vaxt>`. Vaxt işin ilk çap cəhdinin başlanğıcıdır, cəhd yoxdursa sifarişin yaradılma vaxtıdır. Göstərilən aralıq o vaxtdan 5 dəqiqə əvvəl başlayır və 15 dəqiqə davam edir. Görüntü dərhal yüklənir. Serverdə olmayan dəqiqələr üçün "Kioskdan gətir" əvvəlki kimidir.
- **Audit:** baxış, adi baxış kimi, hər dəqiqə üçün audit jurnalına yazılır. Ayrıca backend endpoint-i yoxdur.
- **Hüquqi mətnlər:**
  - Məxfilik siyasətinə §3a "Kioskda videomüşahidə" bölməsi və saxlama cədvəlinə kamera sətirləri əlavə olundu (`docs/legal/PRIVACY_POLICY.az.md`, seed qaralaması da). Mətn qaralamadır, hüquqşünas yoxlamalıdır.
  - Mövcud bazada dərc olunmuş versiya özü dəyişmir: admin → "Hüquqi sənədlər"də yeni versiya dərc olunmalıdır.
  - Lövhə tələbi: `docs/KIOSK_SETUP.md` §8.

## 3. Nəzarət

- **Telemetriya** `camera` qrupu ilə gəlir: açıqdır, kamera tapılıb, yazır, rejim, səbəb,
  diskdə tutduğu yer, dəqiqə sayı, ən köhnə və son yazı. Admin → Kiosk → Vəziyyət bölməsində
  "Kamera" qrupu kimi görünür.
- **Incident `CameraDown`** (Medium) açılır: kamera açıqdır, amma 10 dəqiqə yazmır. Səbəb
  mətndə yazılır: kamera tapılmır, FFmpeg yoxdur, açar yoxdur, yazılış təkrar dayanır və ya
  diskdə yer azdır. Kamera yenidən yazanda incident özü bağlanır.

## 4. Quraşdırma

- **Linux** (provisioning **0.9.0**):
  - `apt` ilə `ffmpeg` quraşdırılır. Bu, Ubuntu-nun öz paketidir: GPL build, `libx264`
    ilə. NeoPrint onu paylamır, ayrıca proqram kimi işə salır, LibreOffice və Ghostscript
    kimi.
  - `kiosk` hesabı `video` qrupundadır.
  - `/var/lib/neoprint/camera` yaradılır.
- **Windows** (provisioning **0.7.0**):
  - Asılılıqlar qovluğuna BtbN-in **LGPL** build-i qoyulur: `ffmpeg-*-win64-lgpl*.zip`,
    məs. `ffmpeg-n8.1-latest-win64-lgpl-8.1.zip`. Skript onu
    `C:\Program Files\NeoPrint\ffmpeg\` qovluğuna açır.
  - Masaüstü tətbiqlərinə kamera icazəsi verilir (`ConsentStore\webcam` = `Allow`).
- **Lövhə:** kamera açılan kioskun üstündə "Videomüşahidə aparılır" lövhəsi olmalıdır
  (`docs/KIOSK_SETUP.md` §8, son yoxlama siyahısı).

## 4a. FFmpeg-i Agent özü quraşdırır (T-496)

Windows kiosk FFmpeg zip-i olmadan quraşdırılıbsa, heç kimin kioska getməsi lazım deyil.

- **Kiosk tətbiqi:** kamera açıqdır, amma FFmpeg tapılmır. Tətbiq `C:\ProgramData\NeoPrint\camera\ffmpeg.wanted` faylını yazır və FFmpeg-i hər dəqiqə yenidən axtarır. Tətbiqin özünün Program Files-a yazmaq hüququ yoxdur.
- **Agent** (LocalSystem): faylı görəndə FFmpeg-i endirir. Ünvan, ölçü və SHA-256 imzalı Agent-in içində sabitdir (`FfmpegPin.Windows`).
  - Hazırkı build: BtbN `autobuild-2026-10-31-12-59`, `ffmpeg-n8.1.3-27-g8dca1586f4-win64-lgpl-8.1.zip`, 167 778 744 bayt, SHA-256 `d4c2a426…6c613d`.
  - BtbN ayın sonuncu build-ini illərlə saxlayır, gündəlik build-ləri isə bir neçə gün.
  - Yoxlamadan keçən fayl `C:\Program Files\NeoPrint\ffmpeg\`-ə açılır, `ffmpeg.wanted` silinir.
  - Ölçüsü və ya hash-i uyğun gəlməyən fayl açılmır. Agent onu 6 saatdan sonra yenidən sınayır; şəbəkə xətasında 15 dəqiqədən sonra.
- **Nəticə:** endirmə (təxminən 170 MB) bitəndən bir dəqiqə sonra kamera özü yazmağa başlayır. Paneldə "Yazmır — FFmpeg yoxdur" "Yazır"-a dəyişir.
- **Tərpənməz kadrlar:** Windows-dakı LGPL build-də `mpdecimate` filtri yoxdur (GPL-dir). Kiosk `ffmpeg -filters`-ə baxır: filtr yoxdursa tərpənməz kadrları `select` ilə atır (səhnə dəyişməsi; ən az 5 saniyədə bir kadr). Bu, real LGPL build-də yoxlanıb. Linux-da (GPL build) `mpdecimate` qalır.
- **Yeni pin:** BtbN-in başqa build-inə keçmək üçün `FfmpegPin.Windows`-də ünvan, ölçü və SHA-256 dəyişdirilir və yeni Agent buraxılır. Hash `gh api repos/BtbN/FFmpeg-Builds/releases`-dəki `digest` ilə və faylı endirib `sha256sum` ilə yoxlanır.
- **Əl ilə (ehtiyat):** `tools/kiosk-camera/install-ffmpeg.ps1` (T-495) — internetsiz kiosk üçün `-Zip` ilə.
- **Linux (T-499):** provisioning 0.9.0 `apt` ilə quraşdırır. Kamera olmayan provisioning ilə (0.7.0 və s.) qurulmuş kioskda isə Agent özü quraşdırır, root və apt lazım deyil:
  - Kiosk tətbiqi `/var/lib/neoprint/updates/ffmpeg.wanted` yazır. Bu qovluğa iki hesab da yaza bilir; kamera qovluğu isə yalnız `kiosk` hesabınındır.
  - Agent BtbN-in statik LGPL build-ini endirir (`FfmpegPin.Linux`): `ffmpeg-n8.1.3-27-g8dca1586f4-linux64-lgpl-8.1.tar.xz`, 135 188 284 bayt, SHA-256 `a64f3171…ac3f1f3`. Hash yoxlanandan sonra sistemin `tar`-ı ilə `/var/lib/neoprint/agent/ffmpeg/`-ə açır. Bu qovluğu Agent yaza bilir, kiosk yalnız oxuyur.
  - Kiosk FFmpeg-i əvvəl `PATH`-da (apt), sonra orada axtarır. Build-də V4L2, `libopenh264` və `select` var. Docker-də (Ubuntu) real arxivlə yoxlanıb: açılır, test şəkli yazılır, canlı kadrlar gəlir.
  - Kamera qovluğu (`/var/lib/neoprint/camera`) yoxdursa, kiosk tətbiqi onu özü `700` ilə yaradır.
  - Niyə provisioning ilə yox: Agent-in istədiyi provisioning onun `ProtectSystem=strict` sandbox-ında qalır və heç nə yaza bilmir (T-500).

## 5. Lokal sınaq (kamera olmadan)

`Kiosk:FakeCamera=true` olanda kamera əvəzinə FFmpeg-in hərəkətli test şəkli
(`testsrc2`) yazılır. Bütün zəncir işləyir: FFmpeg, şifrələmə, saxlama, telemetriya,
nişan. Bunun üçün FFmpeg PATH-da olmalıdır və ya `Kiosk:FfmpegPath` ilə göstərilməlidir.
Ətraflı: `DEV_ENVIRONMENT.md` §7z-n.
