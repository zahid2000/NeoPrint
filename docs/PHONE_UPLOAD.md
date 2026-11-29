# Telefondan yükləmə (T-503, T-504, T-505)

Layihə sahibinin qərarları (2026-11-29, `docs/TASKS.md` T-502 – T-505):
- Kiosk QR yaradır. QR login-siz bir yükləmə səhifəsini açır: fayl əlavə et və ya sənədi skan et, "Çapa göndər".
- Fayllar kioskun ekranında siyahı olur. Hər fayl **ayrıca** seçilir, ödənilir və çap olunur. Səbət və ya tək ödəniş yoxdur.
- Bir dəfədə ən çox **5** fayl. Bu, `PhoneUpload.MaxFiles` parametri ilə paneldən dəyişdirilir.
- Funksiya ümumi və kiosk üzrə açılıb-bağlanır: `kiosk_phone_upload` bayrağı, Kiosk platforması, kiosk üzrə override.
- Səhifə ayrıca subdomendədir: `upload.{host}`. API-nin özü verir, ayrıca sayt yoxdur.
- Skan: kənarları avtomatik tapır və kəsir. OpenCV.js (Apache-2.0) layihə sahibi tərəfindən təsdiqlənib.

## 1. Axın

1. Müştəri kioskda "Telefondan yüklə"yə toxunur. Kiosk `POST /api/kiosks/me/phone-uploads` ilə sessiya açır. Cavab: `id`, `url`, `expiresAt`, `maxFiles`, `maxBytes`. Kiosk QR-ı göstərir.
2. Telefon `https://upload.{host}/u/{açar}`-ı açır. Səhifə `GET /api/phone-uploads/{açar}` ilə vəziyyəti, limitləri və faylları alır.
   Kiosk QR ekranında hər 2 saniyədən bir `GET /api/kiosks/me/phone-uploads/{id}` soruşur: fayl sayı və "göndərildi" ondan bilinir. Hub hadisələri backend-dən gedir, kiosk onları hələ dinləmir: sorğu hub-sız da işləyir.
3. Hər fayl `POST /api/phone-uploads/{açar}/files` ilə gedir (multipart, bir fayl). `DELETE …/files/{fileId}` silir. Kiosk hər dəyişikliyi hub-dan alır: `PhoneUploadChanged(sessionId, fileCount)`.
4. "Çapa göndər": `POST /api/phone-uploads/{açar}/send`. Sessiya `Sent` olur, açar ölür. Hub: `PhoneUploadSent(sessionId)`.
5. Kiosk faylları alır: `GET /api/kiosks/me/phone-uploads/{id}` siyahını, `…/files/{fileId}` hər faylı verir. Kiosk onları öz şifrəli spool-una yazır və "Gələn fayllar" siyahısını açır.
6. Kiosk endirməni bitirəndə `DELETE /api/kiosks/me/phone-uploads/{id}` çağırır. Backend saxladığı faylları silir.
7. Kiosk QR ekranından çıxanda (ləğv, vaxtın bitməsi, ana ekran) eyni `DELETE`-i çağırır, açar ölür.
8. Kioskdakı fayllar müştəri sessiyası bitəndə ("Bitirdim", ana ekran, gözləmə vaxtı) silinir.

## 2. Təhlükəsizlik

- Açar 128-bit təsadüfi dəyərdir (base64url). Backend yalnız onun SHA-256-ını saxlayır, axtarış da hash ilə edilir.
- Açar yalnız kiosk ekranındakı QR-dadır. O kioskun açıq sessiyasına bağlıdır və 15 dəqiqə yaşayır. Göndərilmə, ləğv və ya vaxtın bitməsi ilə ölür. Kiosk yeni sessiya açanda köhnəsi ölür.
- Səhifə və API heç nə göstərmir: kiosk adı, başqa fayllar, istifadəçi məlumatı yoxdur. Yalnız bu sessiyanın öz faylları görünür.
- Limitlər:
  - fayl sayı (`PhoneUpload.MaxFiles`);
  - fayl ölçüsü (kioskun `FileIntake.MaxBytesAsync`);
  - fayl növü (kioskun çevirə bildikləri);
  - IP üzrə sorğu limiti (`phone-upload` siyasəti).
- Fayllar etibarsız sayılır: Temp bucket-də şifrəli saxlanır, kioskda izolə edilmiş çeviricidə açılır. Kiosk aldıqdan və ya sessiya bitdikdən sonra silinir. Saxlanmanın təmizlənməsi Hangfire ilə gedir.
- Ödənişsiz heç nə çap olunmur: hər fayl kioskda adi axından keçir.
- Qalan risk: QR-ı çiyindən çəkən biri o sessiyaya fayl göndərə bilər. Müştəri faylları ekranda görür, istəmədiyini çap etmir.

## 3. Hissələr (M)

| M | Nə | Tapşırıq |
|---|---|---|
| A | Backend: sessiya, endpoint-lər, bayraq, parametr, hub, təmizləmə | T-504 |
| B | Yükləmə səhifəsi (statik, API verir), Caddy subdomeni | T-504 |
| C | Kiosk: kart, QR ekranı, "Gələn fayllar" siyahısı (yalnız QR; USB tək-tək qalır) | T-503, T-504 |
| D | Skan: OpenCV.js, kənar tapma, perspektiv, PDF | T-505 |

## 4. Sənəd skanı (T-505)

- **Nə vaxt görünür:** "Sənədi skan et" düyməsi yalnız bu üç şərt ödənəndə görünür:
  - serverdə OpenCV.js var (API image-i onu `/app/vendor/opencv-4.10.0.js`-ə qoyur, səhifənin `<body data-scan>` atributu bunu bildirir);
  - brauzerdə kamera (`getUserMedia`) var;
  - brauzerdə WebAssembly var.
  Şərtlərdən biri yoxdursa, yalnız "Fayl əlavə et" qalır. Lokal `dotnet run`-da fayl olmadığı üçün düymə görünmür.
- **Yüklənmə:** `phone-scan.js` və OpenCV.js (10 MB, sıxılmış ~3.4 MB) yalnız düyməyə toxunanda yüklənir. Hər ikisi öz serverimizdəndir. OpenCV.js-in adında versiya var, ona görə telefon onu bir il keşdə saxlayır (`immutable`).
- **Şəkil telefondan çıxmır:** kənarları tapmaq, perspektivi düzəltmək və PDF-i yaratmaq brauzerdə edilir. Serverə yalnız hazır PDF gedir, adi fayl kimi (eyni növ, ölçü və say limitləri ilə).
- **Alqoritm** (`phone-scan.js` core):
  - Kadr uzun tərəfi 480 px-ə kiçildilir. Sonra boz rəngə keçirilir, Gaussian blur, Canny tətbiq olunur (hədlər kadrın orta parlaqlığından), boşluqlar bağlanır.
  - Konturların ən böyük qabarıq dördbucaqlısı seçilir: ən azı kadrın 1/5-i, amma kadrın öz kənarı yox.
  - Künclər dəqiqləşdirilir: hər tərəfə xətt oturdulur, künclər xətlərin kəsişməsindən alınır.
  - Kəsilmiş səhifə `warpPerspective` ilə düzəldilir, uzun tərəfi ən çox 2400 px olur (A4-də ~200 dpi), JPEG 0.85 kimi saxlanılır.
  - PDF-i öz kodumuz yazır: hər səhifə bir JPEG-dir (`DCTDecode`), uzun tərəfi 842 pt (A4).
- **Limitlər:** bir skanda ən çox 20 səhifə. PDF siyahıda bir fayl sayılır.
- **Yoxlama:**
  - `node tools/phone-scan-test/check.mjs` (CI `lint` işində) core-u Dockerfile-dakı pin ilə endirilən OpenCV.js-ə qarşı yoxlayır: düz və əyri səhifə, boş masa, kiçik kart, künc sırası, PDF quruluşu.
  - Bütün səhifə (skan → künclər → iki səhifə → PDF → yükləmə) saxta kamera ilə headless Chrome-da sınanıb. Alınan PDF-i PDFium açıb: 2 səhifə.
