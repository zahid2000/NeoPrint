# NeoPrint API

Addım 1-in sonundaki vəziyyət. Bu sənəd yalnız **mövcud** endpoint-ləri təsvir
edir; planın Bölmə 6-dakı tam siyahısı sonrakı addımlarda gəlir.

Development-də Swagger UI: `http://localhost:5080/swagger`.

---

## Ümumi qaydalar

### Köhnə klientlərlə uyğunluq (ADR-0009)

Kioskun, provisioning skriptlərinin və mobil tətbiqin işlətdiyi endpoint-lər `contracts/client-api.json`-dadır. Onların yolu, metodu və cavab sahələri silinmir və dəyişdirilmir, yalnız əlavə olunur. CI yoxlayır (`contracts/README.md`).

**Köhnə mobil tətbiq (T-492).** Mobil tətbiq hər sorğuda `X-App-Version: 0.1.0` göndərir. Versiya dəstəklənən minimumdan köhnədirsə istənilən `/api` və `/hubs` sorğusu `426` alır: `{ code: "app.updateRequired", minVersion, title, detail }`. Minimum — `contracts/client-api.json`-dəki `minSupported.mobile` ilə `Mobile.MinVersion` ayarının böyüyü (ayar həddi yalnız qaldıra bilər; bir dəqiqə keşlənir). Başlıqsız sorğu (kiosk, admin panel) heç vaxt `426` almır.

### Base URL

| Mühit | URL |
|---|---|
| Development (birbaşa) | `http://localhost:5080` |
| Development (`ng serve` proxy) | `http://localhost:4200/api/...` |
| Docker Compose (nginx) | `http://localhost:8080/api/...` |

Admin paneli və API **eyni origin**-dədir (nginx `/api` və `/hubs` yollarını
backend-ə proxy edir) — admin refresh cookie `SameSite=Strict` olduğu üçün bu
məcburidir.

### Müştəri siyahılarının səhifələnməsi (T-413)

Mobil tətbiqin siyahıları scroll aşağı getdikcə növbəti hissəni yükləyir.
`GET /api/print-jobs/my`, `GET /api/schedules`, `GET /api/shares/sent`,
`GET /api/shares/received`, `GET /api/receipts`, `GET /api/me/claims` əlavə
`?page=1&pageSize=20` qəbul edir: `page` 1-dən, `pageSize` 1–100. Sıra — ən
yenisi əvvəl, bərabər vaxtda `id` ilə (səhifələr bir-birini təkrarlamır).
Cavabın forması dəyişmir; səhifə `pageSize`-dan az qaytarırsa — siyahının
sonudur. Parametrsiz — əvvəlki kimi ən yeni 100. `GET /api/files` və
`GET /api/wallet/transactions` öz `page` / `pageSize` parametrləri ilə,
`GET /api/notifications` `before` kursoru ilə səhifələnir.

### Autentifikasiya

Dörd növ token var, hamısı eyni sxem ilə yoxlanılır və `npt` claim-i ilə
ayrılır. Bir növün token-i digərinin endpoint-inə yaramır.

| Token | `npt` | Ömrü | Kim üçün |
|---|---|---|---|
| User | `user` | 15 dəq | Mobil istifadəçi |
| Admin | `admin` | 15 dəq | Admin / operator |
| Kiosk | `kiosk` | 1 saat | Aktivləşdirilmiş cihaz |
| Provisioning | `provisioning` | 1 saat | Aktivləşdirmə gözləyən cihaz |

`Authorization: Bearer <token>`.

**Cihaz token-ləri hər sorğuda cihazın cari vəziyyəti ilə yoxlanılır.** Cihaz
ləğv edilibsə token dərhal 403 alır — token-in bitməsini gözləmir.

Refresh token-ləri:
- **Mobil:** cavab gövdəsində, secure storage-da saxlanılır.
- **Admin:** `HttpOnly`, `SameSite=Strict` cookie (`neoprint_admin_rt`,
  `Path=/api/auth/admin`) — heç bir script onu oxuya bilmir.

Hər ikisi **istifadədə rotasiya olunur**. İstifadə olunmuş token təkrar
göndərilsə zəncir tamamilə ləğv olunur (replay aşkarlanması).

### CorrelationId

Hər sorğu `X-Correlation-Id` header-i ilə gələ bilər; yoxdursa server yaradır.
Hər iki halda cavab header-ində qaytarılır və serverin bütün log sətirlərində
olur. Uğursuz cavabın gövdəsində də `correlationId` sahəsi olur.

### Idempotency

Aşağıdakı endpoint-lər `Idempotency-Key` header-ini qəbul edir:

- `POST /api/devices/register`
- `POST /api/admin/devices/{id}/activate`
- `POST /api/admin/devices/{id}/revoke`
- `POST /api/admin/enrollment-tokens`
- `POST /api/consents`

| Vəziyyət | Nəticə |
|---|---|
| Açar yenidir | Sorğu normal icra olunur, cavab saxlanılır |
| Eyni açar, eyni gövdə, sorğu bitib | Saxlanılmış cavab qaytarılır (yeni iş görülmür) |
| Eyni açar, eyni gövdə, sorğu hələ icradadır | `409` — "Request in progress" |
| Eyni açar, **fərqli** gövdə | `409` — "Idempotency key reused" |
| Sorğu uğursuz oldu | Açar azad olunur, təkrar cəhd mümkündür |

Açar çağırana və endpoint-ə görə unikaldır: bir istifadəçinin açarı başqasının
cavabını qaytara bilməz. Maksimum 128 simvol, 24 saat saxlanılır.

### Dil (`Accept-Language`)

Serverin istifadəçiyə yazdığı hər mətn (xəta, validasiya, fayl emalı səbəbi, versiya qeydi, saxlama testi nəticəsi) `Accept-Language` başlığındakı dildə qaytarılır: `az` (standart), `en`, `ru`. Çəkili siyahı dəstəklənir (`de-DE,ru;q=0.5` → `ru`); dəstəklənməyən dil → `az`. Cavabda `Content-Language` başlığı seçilən dili göstərir. Mobil tətbiq, admin paneli və kiosk öz **interfeys** dilini göndərir (brauzerin dilini yox). Email isə həmişə alıcının öz dilində (`users.language`) gedir.

Mətnlər `backend/src/NeoPrint.Application/Localization/messages.{az,en,ru}.json` kataloqlarındadır. Bazada saxlanan səbəblər (məs. `files.failureReason`) açar + arqument kimi saxlanır və oxuyanın dilində yazılır; Addım 2-dən qalan köhnə mətnlər olduğu kimi göstərilir.

### Xəta formatı

RFC 7807 ProblemDetails; `title` və `detail` sorğunun dilindədir, `code` isə mesajın dildən asılı olmayan açarıdır (müştəri mətni parse etmədən konkret qaydaya reaksiya verə bilər):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Sorğu rədd edildi",
  "status": 409,
  "detail": "Bu cihaz ləğv edilib. Kiosk tətbiqini yenidən quraşdırın — yeni cihaz açarı yaradılacaq.",
  "code": "devices.revokedReinstall",
  "instance": "/api/devices/register",
  "correlationId": "69068640f208405dbe922627cf9b1638",
  "traceId": "0HNOQ1TUTAQ9H"
}
```

Validasiya xətasında (`400`) `errors` sahə üzrə mətnlərdir; tək xəta olanda `code` da verilir.

| Status | Nə vaxt |
|---|---|
| `400` | Validasiya (`errors` sahəsi ilə: sahə → mesaj siyahısı) |
| `401` | Token yoxdur və ya etibarsızdır |
| `403` | İcazə yoxdur, kiosk əhatəsindən kənardır, və ya cihaz ləğv edilib |
| `404` | Tapılmadı — **axtarılan dəyər cavabda qaytarılmır** |
| `409` | Domen qaydası pozuldu, konkurensiya, və ya idempotency konflikti |
| `429` | Rate limit |

`detail` sahəsi istifadəçiyə göstərilmək üçün yazılır və Azərbaycan dilindədir.

### Kiosk əhatəsi (T-245, T-261, T-295, T-301)

Əhatəsi məhdud hesab (`kioskScope`) yalnız öz kiosklarının qeydlərini görür və onlarla işləyir:

- **Siyahılar** öz kiosklarının qeydlərini qaytarır (`kioskId` ilə başqa kiosk soruşulsa — `404` və ya boş): kiosklar, printerlər,
  cihazlar (+ aktivləşdirmə gözləyənlər), sifarişlər, baxış gözləyən sifarişlər, ödənişlər, refund-lar, fiskal çeklər, qəbzlər,
  müraciətlər, incident-lər, servis tapşırıqları, xəbərdarlıqlar və qaydalar, anbar hərəkətləri, gəlir və pilot hesabatı.
  Kioskusuz qeyd (balans artırma, kioska bağlı olmayan app sifarişi) yalnız bütün kioskları görən hesaba görünür.
- **Tək qeyd** (`{id}`) başqa kioskundursa — `404` (oxuma, dəyişmə, təkrar, göndərmə, bağlama, silmə). Qeyd başqa kioska
  aid olduğu üçün rədd edilən yazma əməliyyatları: cihazın başqa kioskdan götürülməsi — `403`; bütün kiosklar üçün qayda —
  `403 supplyRules.outsideScope`.
- **Panel hadisələri** (`/hubs/admin`) yalnız həmin kioskun əhatəsindəki hesablara gedir.

Yoxlama: `PermissionMatrixTests` (hər kiosk qeydinin endpoint-i, siyahılar və hadisələr).

### Audit səbəbi (`X-Audit-Reason`)

Admin panelində dağıdıcı əməliyyat (silmə, mənbəni təmizləmə, ləğv) səbəb tələb edir
(plan 8A.1). Səbəb `X-Audit-Reason` başlığında **URL-encoded** göndərilir (başlıqlar UTF-8
deyil) və handler öz səbəbini yazmayıbsa `audit_logs.Reason`-a düşür. Yalnız admin
token-i ilə qəbul olunur, 500 simvoldan uzunu kəsilir.

### Rate limit

| Sahə | Limit |
|---|---|
| Auth (`/api/auth/*`) | IP üzrə, konfiqurasiya olunan pəncərə |
| Digər | Dəqiqədə 120 (`GlobalPerMinute`) — **çağıranın özünə görə** (T-306): daxil olmuş panel, telefon və kiosk öz token-i ilə (token növü + `sub`), anonim — IP üzrə |

Konfiqurasiya: `RateLimits:*`. Testdə `RateLimits:Disabled=true`.

**Proksi arxasında IP (T-306):** `X-Forwarded-For` yalnız `ForwardedHeaders:KnownNetworks`-dakı (CIDR, vergüllə və ya
massiv) şəbəkədən gələn sorğuda qəbul olunur, `ForwardedHeaders:ForwardLimit` (default 2: Caddy → admin nginx). Başqa
çağıranın başlığına inanılmır — limitdən yayınmaq üçün ünvan seçə bilməz. Səhv yazılmış şəbəkə API-ni başlatmır.

**`429` cavabı:** `Retry-After` başlığı (saniyə) və problem gövdəsi — `title` / `detail` sorğunun dilində ("N saniyədən sonra
yenidən cəhd edin"), `code: problem.tooManyRequests`, `retryAfter`.

---

## İstifadəçi autentifikasiyası

### `POST /api/auth/register`

Anonim. Qeydiyyat **token vermir** — email təsdiqlənməlidir.

```json
{
  "email": "user@example.com",
  "password": "Password123",
  "language": "az",
  "consents": [
    { "docType": "Privacy", "version": "0.1-draft" },
    { "docType": "Terms", "version": "0.1-draft" }
  ]
}
```

→ `200` `{ "userId", "email", "confirmationRequired": true }`

Mövcud email üçün də `200` qaytarılır (hesabın varlığını açmamaq üçün), lakin
yeni hesab yaradılmır.

### `POST /api/auth/confirm-email`

`{ "email", "code" }` → sessiya (`accessToken`, `accessTokenExpiresAt`,
`refreshToken`, `user`).

### `POST /api/auth/resend-confirmation`

`{ "email" }` → `204`. Çox tez təkrar istənilsə səssizcə iqnor olunur.

### `POST /api/auth/login`

`{ "email", "password" }` → sessiya. Email təsdiqlənməyibsə `400`.

`user.pendingConsents` — qəbul edilməli yeni sənəd versiyaları.

### `POST /api/auth/refresh`

`{ "refreshToken" }` → yeni sessiya. **Token rotasiya olunur.** Rədd cavabı (`400`) sessiyanın bitdiyini bildirir; `429` və `5xx` token haqqında heç nə demir — klient token-i saxlayır və sonra yenidən cəhd edir (T-269).

### `POST /api/auth/logout`

`{ "refreshToken", "fcmToken"? }` → `204`. Access token tələb etmir (o, çıxış anında bitmiş ola bilər).
`fcmToken` verilibsə və həmin refresh token-in hesabındadırsa, cihaz hesabın push siyahısından çıxarılır (T-268);
naməlum refresh token və ya başqa hesabın cihazı heç nəyi dəyişmir. Həmişə `204`.

---

## Hüquqi sənədlər və razılıqlar

### `GET /api/legal/{docType}?lang=az`

Anonim. `docType`: `Privacy` | `Terms`. Tərcümə yoxdursa Azərbaycan dili
qaytarılır.

→ `{ "docType", "version", "language", "content", "publishedAt" }`

### `GET /api/consents/pending?lang=az&scan=false`

User token. Qəbul edilməmiş sənəd versiyaları (Privacy, Terms). `scan=true` —
`ScanNotice` də (ilk skandan əvvəl soruşulur, girişdə yox; Addım 6).

### `POST /api/consents`

User token. `Idempotency-Key` qəbul edir.

```json
{ "consents": [ { "docType": "Terms", "version": "0.2" } ] }
```

→ `204`. **İdempotentdir:** eyni (istifadəçi, sənəd, versiya) üçün ikinci qeyd
yaradılmır; ilk qəbulun vaxtı, IP-si və cihazı olduğu kimi qalır.

---

## Cihaz qeydiyyatı və aktivləşdirmə

Bölmə 7.11. Kiosk tətbiqi **universal build**-dir: heç bir kiosk kimliyi
build-ə qoyulmur.

### `POST /api/devices/register`

Anonim. `Idempotency-Key` qəbul edir.

```json
{
  "publicKey": "<ECDSA P-256 SPKI, base64>",
  "fingerprint": { "hostname", "os", "osVersion", "machineId",
                   "macAddresses": [], "cpu", "ramGb", "screenResolution" },
  "platform": "Windows" | "Linux",
  "appVersion": "0.1.0",
  "agentVersion": "0.1.0",
  "provisioningVersion": "1",
  "enrollmentToken": "<hex>",
  "printers": [ { "name", "driverName", "isOnline", "color", "duplex", "a3" } ]
}
```

→ `{ "deviceId", "activated", "pairingCode", "pairingCodeExpiresAt", "kioskId", "kioskCode" }`

- Etibarlı `enrollmentToken` varsa cihaz **dərhal** aktivləşir
  (`activated: true`, `pairingCode: null`).
- Əks halda `XXXX-XXXX` formatında pairing kodu qaytarılır (30 dəq). Kod
  serverdə yalnız hash kimi saxlanılır.
- **Ləğv edilmiş cihaz** `409` alır: yenidən quraşdırma yeni açar yaradır.

### `POST /api/devices/challenge`

Anonim. `{ "deviceId" }` → `{ "nonce", "expiresAt" }` (5 dəq).

Nonce **bir dəfəlikdir** — istifadədən sonra silinir, ona görə tutulmuş imza
təkrar oynanıla bilməz.

### `POST /api/devices/token`

Anonim. `{ "deviceId", "nonce", "signature" }` (IEEE P1363 imza).

→ `{ "accessToken", "expiresAt", "tokenType": "kiosk" | "provisioning", "kioskId", "kioskCode" }`

Cihaz aktivdirsə `kiosk`, deyilsə `provisioning` token-i verilir.

### `GET /api/devices/me`

Cihaz token-i (provisioning və ya kiosk). Cihazın öz vəziyyəti.

→ `{ "deviceId", "status", "kioskId", "kioskCode", "hasValidPairingCode",
     "pairingCodeExpiresAt" }`

`status`: `Pending` | `Active` | `Revoked` | `Expired`

Activation ekranı **bunu poll edir**: aktivləşmə baş verib-vermədiyini
yoxlamağın ucuz yolu. `challenge` + `token` ilə yoxlamaq hər dövrdə iki sorğu
deməkdir və onlar giriş endpoint-ləri ilə birlikdə **10 sorğu/dəqiqə** limitini
paylaşır — bu endpoint isə ümumi limitdədir (120/dəqiqə), ona görə 5 saniyəlik
poll rahat keçir.

**Pairing kodunun özü qaytarılmır** — bazada yalnız hash saxlanılır və kod
ekranda artıq mövcuddur. `hasValidPairingCode: false` olanda kiosk
`POST /api/devices/me/pairing-code` ilə yenisini alır.

Ləğv edilmiş cihaz `403` alır (hər sorğuda cihazın aktivliyi yoxlanılır) və
Activation ekranına qayıdır.

### `POST /api/devices/me/pairing-code`

Provisioning token. Ekrandaki kodu yeniləyir → `{ "pairingCode", "expiresAt" }`

### `PUT /api/devices/me/printers`

Device token (provisioning və ya kiosk).

`{ "printers": [ { "name", "driverName", "isOnline", "color", "duplex", "a3" } ] }` → `204`

---

## Admin autentifikasiyası

### `POST /api/auth/admin/login`

Anonim. `{ "email", "password" }`

→ `{ "accessToken", "accessTokenExpiresAt", "admin" }` + `Set-Cookie: neoprint_admin_rt`

**Refresh token cavab gövdəsində yoxdur** — yalnız cookie-də.

5 uğursuz cəhddən sonra hesab 15 dəqiqəyə bloklanır; mesaj nə qədər qaldığını
deyir.

### `POST /api/auth/admin/refresh`

Cookie ilə, gövdə yoxdur. → yeni `accessToken` + yeni cookie.

Rədd edilmiş hər hal **`401`** qaytarır və hamısı eyni mətni verir
(«Sessiya bitib. Yenidən daxil olun.»): cookie yoxdur, token tanınmır, vaxtı
keçib, artıq bir dəfə istifadə olunub (rotasiya — bu halda bütün ailə ləğv
edilir) və ya hesab deaktiv edilib. Hallar bir-birindən ayrılmır — fərq yalnız
hücumçuya faydalıdır, detal log-a yazılır.

`400` deyil, məhz `401`: sorğu düzgün formalaşdırılıb, sadəcə sessiya bitib.
`400` alan klient sorğusunun səhv olduğunu düşünüb təkrar cəhd edər; `401`
isə yenidən giriş deməkdir.

### `POST /api/auth/admin/logout`

→ `204`, cookie silinir.

### `POST /api/auth/admin/change-password`

Admin token. `{ "currentPassword", "newPassword" }` → `204`.

**Bütün sessiyalar ləğv olunur**, o cümlədən cari sessiya. Seed edilmiş
SuperAdmin ilk girişdə bunu etməlidir (`admin.mustChangePassword`).

### `GET /api/admin/me`

Admin token. → `AdminSummary`:

```json
{
  "id", "email", "fullName",
  "roles": ["SuperAdmin"],
  "permissions": ["kiosks.view", "..."],
  "allKiosks": true,
  "kioskIds": [],
  "mustChangePassword": false
}
```

İcazələr **token-dən yox, resolver-dən** oxunur — rol dəyişikliyi yenidən login
olmadan görünür.

### `GET /api/admin/permissions`

`roles.manage`. İcazə kataloqu, rol redaktorunun qrupları ilə.

→ `[ { "key": "kiosks", "title": "Kiosklar", "permissions": ["kiosks.view", ...] } ]`

---

## Rollar

Hamısı `roles.manage` tələb edir.

| Metod | Yol | Nəticə |
|---|---|---|
| `GET` | `/api/admin/roles` | `RoleResponse[]` |
| `GET` | `/api/admin/roles/{id}` | `RoleResponse` / `404` |
| `POST` | `/api/admin/roles` | `RoleResponse` |
| `PUT` | `/api/admin/roles/{id}` | `RoleResponse` / `404` |
| `POST` | `/api/admin/roles/{id}/clone` | `RoleResponse` / `404` |
| `DELETE` | `/api/admin/roles/{id}` | `204` / `404` — səbəb `X-Audit-Reason` başlığında, `roles.delete` audit-inə düşür |

`RoleResponse`: `{ "id", "name", "description", "permissions", "isSystem", "userCount", "updatedAt" }`

Gövdə (create / update): `{ "name", "description", "permissions": [] }`
Gövdə (clone): `{ "name" }`

Qaydalar:
- Ad unikaldır → `409`.
- **Sistem rolu** (SuperAdmin) redaktə və silinə bilməz → `409`. Klonlanıb
  redaktə edilə bilər; klon **effektiv** icazələri alır, ona görə SuperAdmin-in
  klonu boş deyil.
- İstifadədə olan rol silinə bilməz → `409` (nə qədər istifadəçi olduğunu
  deyir).
- `permissions` kataloqdan kənar açar saxlaya bilməz → `409`.
- Dəyişiklik **dərhal** tətbiq olunur: resolver keşi təmizlənir və açıq
  panellərə SignalR ilə `PermissionsChanged` göndərilir.

---

## Dashboard (`/api/admin/dashboard`)

### `GET /api/admin/dashboard`

İcazə: `dashboard.view`. Plan Bölmə 8A.3-ün kartları addım-addım əlavə olunur; Addım 2:

```json
{
  "files": {
    "count": 124,
    "totalBytes": 734003200,
    "inProgress": 2,
    "failedLast24Hours": 1,
    "failedLast7Days": 3
  },
  "storage": {
    "providers": [
      { "id": "…", "name": "Local RustFS", "type": "RustFS", "role": "Primary",
        "healthStatus": "Healthy", "lastCheckedAt": "2026-09-27T16:40:00Z" }
    ],
    "activeSync": null,
    "lastSync": { "…": "StorageSyncJobResponse, storage bölməsindəki kimi" }
  }
}
```

- `files.totalBytes` — silinməmiş faylların orijinal ölçüləri (şifrələnmədən əvvəl).
- `failedLast24Hours` / `failedLast7Days` — `state_transitions`-dakı `StoredFile → Failed` keçidlərindən sayılır.
- `storage` yalnız `storage.manage` icazəsi olan hesaba qaytarılır (Admin rol şablonunda storage icazəsi yoxdur); provayder üçün endpoint, açar izi və bucket adları verilmir.
- Canlı yenilənmə: panel `/hubs/admin`-in `StorageSyncProgress`, `StorageSyncCompleted`, `StorageHealthChanged` hadisələrində sorğunu təkrarlayır.

---

## Admin hesabları

Hamısı `admins.manage` tələb edir.

| Metod | Yol | Nəticə |
|---|---|---|
| `GET` | `/api/admin/admins` | `AdminUserResponse[]` |
| `GET` | `/api/admin/admins/{id}` | `AdminUserResponse` / `404` |
| `POST` | `/api/admin/admins` | `AdminUserResponse` (idempotent) |
| `PUT` | `/api/admin/admins/{id}` | `AdminUserResponse` / `404` |
| `POST` | `/api/admin/admins/{id}/active` | `204` / `404` |
| `POST` | `/api/admin/admins/{id}/reset-password` | `204` / `404` |

`AdminUserResponse`: `{ "id", "email", "fullName", "roleIds", "roleNames",
"allKiosks", "kioskIds", "isActive", "mustChangePassword", "isLockedOut",
"lastLoginAt", "createdAt" }`

**Şifrə hash-i və uğursuz giriş sayğacı cavabda yoxdur** — panelin onlara
ehtiyacı yoxdur (`docs/SECURITY_THREAT_MODEL.md`).

Gövdə (create): `{ "email", "fullName", "password", "roleIds": [], "allKiosks", "kioskIds": [] }`
Gövdə (update): `{ "fullName", "roleIds": [], "allKiosks", "kioskIds": [] }` — **email dəyişmir**, hesabı o müəyyən edir.
Gövdə (active): `{ "isActive", "reason" }` — səbəb audit log-a yazılır.
Gövdə (reset-password): `{ "newPassword" }`

Qaydalar:
- Email unikaldır → `409`.
- Ən azı bir rol məcburidir; mövcud olmayan rol → `400`.
- Əhatəsi məhdud hesab (`allKiosks: false`) ən azı bir kiosk saxlamalıdır.
- Şifrə ən azı **12** simvol (`change-password` ilə eyni qayda).
- Yeni hesab və şifrə sıfırlanması `mustChangePassword: true` qoyur.
- **Son aktiv SuperAdmin** deaktiv edilə və ya rolundan çıxarıla bilməz →
  `409`. Panelə heç kimin girə bilməməsi bərpa olunmayan vəziyyətdir.
- Deaktivləşdirmə və şifrə sıfırlanması hesabın **bütün refresh token-lərini
  ləğv edir** və icazə keşini təmizləyir: deaktiv hesabın açıq access token-i
  ilk sorğuda `403` alır (`Admin` policy-də `AdminIsActiveRequirement`).

---

## Tənzimləmələr

### `GET /api/admin/settings`

`settings.manage`. Bütün parametrlər, hər biri sənədləşdirilmiş default dəyəri
ilə.

→ `[ { "key", "value", "defaultValue", "valueType", "description", "isDefault",
      "updatedAt", "updatedBy" } ]`

`valueType`: `String` | `Integer` | `Decimal` | `Boolean` | `Json`

### `PUT /api/admin/settings`

`settings.manage`. `{ "values": { "Queue.DisplayLimit": "5" } }` → yenilənmiş
bütün siyahı.

Bir sorğuda bir necə parametr, çünki panel sahə deyil **səhifə** yadda saxlayır;
yarım tətbiq olunmuş səhifə heç nədən pisdir, ona görə bir tranzaksiyada gedir.
Kataloqda olmayan açar və ya tipi uyğun gəlməyən dəyər **heç nə yazılmadan**
rədd edilir → `400`.

Saxlama müddətləri də buradan idarə olunur: `Retention.StateTransitionDays`
(default `365`) və `Retention.ProviderEventDays` (default `180`). Dəyişiklik
API-nin növbəti başlanğıcında Mongo TTL indeksinə tətbiq olunur
(`docs/DATA_RETENTION.md`).

---

## Hüquqi sənədlərin idarəsi

### `GET /api/admin/legal-documents`

`legal.manage`. Bütün dərc olunmuş versiyalar, yenisi əvvəldə.

→ `[ { "id", "docType", "version", "language", "content", "publishedAt",
      "publishedBy", "isCurrent", "acceptances" } ]`

### `POST /api/admin/legal-documents`

`legal.manage`, idempotent. `{ "docType", "version", "language", "content" }` →
`LegalDocumentResponse`.

Sənəd **redaktə edilmir, yeni versiya dərc olunur**: razılıq qeydi istifadəçinin
həqiqətən gördüyü versiyaya istinad edir (Bölmə 2.13). Eyni tip, dil və versiya
təkrarlana bilməz → `409`. Köhnə versiyalar saxlanılır
(`docs/DATA_RETENTION.md`).

Yeni versiya dərc olunan kimi `GET /api/consents/pending` onu qaytarır —
istifadəçilər yenidən razılıq verməlidir.

---

## Kiosk (kiosk token-i ilə)

Kiosk tətbiqi **universal build-dir**: onu bu kiosk edən hər şey backend-dən
gəlir (Bölmə 7.11). Hər iki endpoint kiosk token-i tələb edir və hər sorğuda
cihazın hələ aktiv olduğunu yoxlayır — ləğv edilmiş cihaz `403` alır və
Activation ekranına qayıdır.

### `GET /api/kiosks/me/config`

```json
{
  "kioskId", "code", "name", "status", "defaultLanguage",
  "selectedPrinter", "effectiveCapabilities": { "color", "duplex", "a3" },
  "availablePrinters": [ { "name", "driverName", "isOnline", "detectedCapabilities" } ],
  "adminPinHash",
  "queueDisplayLimit", "maxFileSizeMb", "maxPages", "pricingProfileId",
  "paperStock": { "A4": { "capacity", "current" } },
  "features": { "scan.enabled": true },
  "heartbeatSeconds", "cacheTtlHours", "serverTime",
  "camera": { "mode", "retentionDays", "maxDiskGb", "resolution", "fps", "keyId", "publicKey", "quality", "archive" }
}
```

- `camera` (T-482): **yalnız `kiosk_camera` flag-i bu kiosk üçün açıq olanda**; yoxdursa (və ya `null`) kiosk
  yazmır. `mode` `Activity` / `Continuous`, `retentionDays` 1–31 (default 2), `maxDiskGb` 1–500 (20),
  `resolution` `640x480` / `1280x720` / `1920x1080`, `fps` 2–30 (10), `quality` `Low` / `Medium` / `High` (`Medium`, T-486), `archive` — dəqiqələr fayl serverinə də göndərilsin (T-485) — `Camera.*` ayarları, server yenidən
  sərhədləyir. `keyId` + `publicKey` (X.509 SubjectPublicKeyInfo, base64): backend-in kamera açıq açarı (RSA-3072) —
  kiosk görüntünü onunla bağlayır, aça bilmir; gizli açar backend-dən çıxmır (`docs/KIOSK_CAMERA.md`).

**Backend secret-i yoxdur** — admin PIN-i kiosk üçün yalnız PBKDF2 hash kimi
gedir, cihaz onunla tutuşdurur (Bölmə 2.13, 7.11).

`sleep: { enabled, window, afterIdleMinutes }` (T-448) — gecə yuxusu: `Kiosk.SleepEnabled` (standart `true`), `Kiosk.SleepWindow` (`"23:00-06:00"`, kioskun yerli saatı; kiosk aralığın sonunda oyanır), `Kiosk.SleepAfterIdleMinutes` (30; ayar `5–240` aralığında, `"SS:dd-SS:dd"` formatı yoxlanır — `settings.valueTimeRange`, `settings.valueRange`). Bu ayarlar dəyişəndə kiosklar konfiqurasiyanı dərhal yenidən çəkir (T-326).

`cacheTtlHours` — backend əlçatmaz olanda bu konfiqurasiya nə qədər müddət
etibarlıdır. Müddət keçəndən sonra kiosk sifariş qəbul etmir
(`docs/OFFLINE_BEHAVIOR.md`). `serverTime` cihazın saatı sürüşəndə istinad
nöqtəsidir.

Cihaz heç bir kioska bağlı deyilsə → `403`.

### `POST /api/kiosks/me/analytics`

Kiosk token, `Idempotency-Key` — **paketin** açarı (itən cavabdan sonra eyni paket eyni açarla yenidən gəlir, bir dəfə saxlanılır). `{ "events": [{ "event", "sessionId", "at", "props": { … } }] }`, ən çox 200 hadisə → `202 { "accepted", "rejected" }`. Yalnız kataloqdakı hadisə və sahələr saxlanılır (plan 2.17): `screen_view {screen}`, `file_selected {format, sizeMb, pages}`, `conversion_failed {format, error}`, `options_set {copies, color, duplex, paper, pagesPerSheet, range}`, `price_shown {total, currency}`, `order_placed {sheets, jobCode}`, `print_completed {sheets, jobCode}`, `print_failed {sheets, error, jobCode}`, `flow_abandoned {lastScreen, seconds}`, `payment_started {method}`, `payment_succeeded {method, seconds}`, `payment_failed {method, seconds}`, `payment_expired {method, seconds}` (T-214); başqa sahə (məs. fayl adı) və naməlum hadisə atılır, dəyər 64 simvola kəsilir. 7 gündən köhnə və ya 5 dəqiqədən çox gələcəkdə olan hadisə atılır. Pis hadisə bütün paketi rədd etmir. `analytics_events` — MongoDB time-series, `Analytics.RetentionDays` (180) sonra özü silinir.

### `POST /api/kiosks/heartbeat`

`{ "appVersion", "agentVersion", "printerOnline", "safeMode", "printerProblem", "sleepingUntil" }` →
`{ "status", "nextInSeconds", "configurationChangedAt", "serverTime" }`

**Gecə yuxusu (T-448).** `sleepingUntil` (UTC) — kiosk gecə yuxusuna gedir və bu vaxt özü oyanır; yatmazdan əvvəlki heartbeat-lərdə gəlir. Backend onu `Kiosk.SleepingUntil`-də saxlayır; keçmiş vaxt və ya 24 saatdan uzaq vaxt qəbul olunmur (`null` sayılır). `sleepingUntil`-siz hər heartbeat onu silir. `KioskHeartbeatMonitor` yatan kiosku **oyanma vaxtı + 10 dəqiqəyə** qədər `Offline` etmir və incident açmır; vaxtında oyanmayan kiosk adi qaydada `Offline` olur (`ConnectionLost`). İctimai kiosk axtarışında yatan kiosk əlçatmazdır (son heartbeat köhnədir).

**Printerin vəziyyəti (plan 9.6, ssenari A; T-209).** `printerOnline: false` — seçilmiş printer çap edə
bilmir; `printerProblem` nə olduğunu mesaj açarı ilə deyir (`printer.offline`, `printer.outOfPaper`,
`printer.paperJam`, `printer.notFound`; tanınmayan dəyər `printer.error` kimi oxunur — kioskun
uydurduğu açar saxlanılmır). Bu, `Kiosk.PrinterFaultAfterSeconds` (30) davam edəndə kiosk `Paused` olur,
incident (Critical) açılır, qonaqların gözləyən bank ödənişləri qaytarılır, qeydiyyatlı sahiblərə seçim
təklif olunur. Bir pis oxunuş heç nə etmir. `printerOnline: true` deyən ilk heartbeat kiosku `Online`-a
qaytarır, incident-ləri bağlayır və dayanmış sifarişləri yenidən növbəyə qoyur
(`docs/STATE_MACHINES.md`). Printer seçilməyən kioskda bu sahələr nəzərə alınmır.

`safeMode: true` həm də incident açır (`AppCrash`, Critical); `false` onu bağlayır.

`safeMode: true` — kiosk tətbiqi 10 dəqiqədə `Kiosk.CrashLoopThreshold` dəfə
çökdüyü üçün təhlükəsiz rejimdə açılıb ("Texniki xidmət", sifariş yoxdur;
Bölmə 7.12). `Online` kiosk `Maintenance`-ə keçir (səbəb `kiosks.safeMode`),
admin kioskunda `safeModeSince` görünür, yeni sifariş `printJobs.kioskNotTakingOrders`
ilə rədd olunur. `safeMode: false` gələndə yalnız təhlükəsiz rejimin gətirdiyi
`Maintenance` `Online`-a qayıdır; adminin özünün qoyduğu `Maintenance` qalır.

Kiosk bununla **geri qayıdır** da: heartbeat-i dayandığı üçün `Offline`
işarələnmiş kiosk növbəti heartbeat-də xidmətə qayıdır, operator müdaxiləsi
olmadan (Bölmə 7.9).

`nextInSeconds` — növbəti heartbeat nə vaxt; interval panelden dəyişdirilir,
kiosk yenidən yayımlanmır. `configurationChangedAt` irəli gedibsə kiosk
konfiqurasiyanı yenidən çəkir — bütün konfiqurasiyanı poll etmək lazım deyil.

### `POST /api/kiosks/me/telemetry`

Kiosk token-i. Kioskun öz vəziyyəti haqqında hesabatı, hər `Kiosk.TelemetrySeconds`
(default 30; `GET kiosks/me/config` → `telemetrySeconds`) saniyədə (plan 7.9). → `204`.

```json
{
  "sentAt": "2026-10-11T13:58:53Z",
  "app": { "version", "startedAt", "screen", "session", "lastCrashAt" },
  "system": { "os", "osVersion", "hostname", "cpuPercent", "memoryUsedBytes", "memoryTotalBytes",
              "systemDiskFreeBytes", "spoolDiskFreeBytes", "uptimeSeconds" },
  "network": { "connectionType", "wifiSignalPercent", "localIp", "backendLatencyMs",
               "hubConnected", "hubLastReconnectAt", "hubDisconnectedSeconds" },
  "peripherals": { "flashInserted", "qrScannerLastReadAt", "screenWidth", "screenHeight" },
  "work": { "queueLength", "currentJob", "jobsToday", "sheetsToday", "spoolFiles",
            "failedFlashUploads", "pendingCommands" },
  "services": { "libreOffice", "ghostscript", "configurationAt", "featureFlags" },
  "camera": { "enabled", "connected", "recording", "mode", "error", "storedBytes", "segments",
              "oldestAt", "lastSegmentAt" }
}
```

- `camera` (T-482, `docs/KIOSK_CAMERA.md`): yalnız kamerası açıq olan kiosk göndərir. `mode`:
  `Activity` / `Continuous`; `error` (yazmayanda niyə): `noCamera` / `noRecorder` / `noKey` /
  `recorderFailed` / `diskFull`, başqa dəyər atılır. Kamera açıq olub 10 dəqiqə yazmayanda
  `CameraDown` incident-i açılır (`breaches.camera`).

- **Hər qrup və hər sahə istəyə bağlıdır.** Kioskun oxuya bilmədiyi dəyər göndərilmir
  (`null`) — panel onu "məlumat yoxdur" kimi göstərir, sıfır kimi yox.
- `session`: `Mobile` / `UserQr` / `Anonymous`; `connectionType`: `Ethernet` / `WiFi` / `Other`.
- Kiosk etibarsız cihazdır: server hər dəyəri saxlamazdan əvvəl sərhədləyir — aralıqdan
  kənar rəqəm "məlumat yoxdur" olur, mətn 128 simvola kəsilir, idarəetmə simvolları atılır.
- Saat fərqi (`system.clockOffsetMs`) `sentAt`-dan server tərəfində hesablanır: kioskun
  hesabata yazdığı vaxt minus serverin onu aldığı vaxt. Fərqə hesabatın yolda keçirdiyi vaxt
  da daxildir, ona görə onun həddi 60 saniyədən aşağı qoyulmur.
- 5 saniyədən tez gələn ikinci hesabat saxlanmır (`204` qaytarılır).
- Hədlər (plan 7.9) hər hesabatda yoxlanır və kiosk + hədd üçün **bir** açıq incident
  yaradır; göstərici normaya qayıdanda incident özü bağlanır
  (`incidents.resolution.telemetryRecovered`):

| Hədd | Nə vaxt | Incident |
|---|---|---|
| Sistem və ya spool diskində < 2 GB | dərhal | `DiskLow`, Medium |
| Yaddaş > 90% | 5 dəqiqə fasiləsiz | `MemoryHigh`, Medium |
| Backend gecikməsi > 2000 ms | 5 dəqiqə fasiləsiz | `BackendSlow`, Medium |
| SignalR bağlantısı qopuq | 2 dəqiqə | `ConnectionLost`, High |
| Kioskun saatı server saatından ≥ 60 saniyə irəli və ya geri | 5 dəqiqə fasiləsiz | `ClockOff`, Medium |

  İki hesabat arasında 3 dəqiqədən çox fasilə "fasiləsiz"i pozur.

### `GET /api/admin/kiosks/{id}/telemetry`

`kiosks.view`. Kioskun son hesabatı (Redis `kiosk:status:{id}`; Redis boşdursa
`kiosk_telemetry`-nin son sətri) + serverin özünün bildiyi:

`{ "kioskId", "sample": { …hesabat…, "timestamp", "breaches": { "disk": "<nə vaxtdan>" } }, "stale", "intervalSeconds", "status": { "status", "lastHeartbeatAt", "openIncidents", "paper": { "A4": { "capacity", "current", "lastRefillAt" } } } }`

`sample` yoxdursa kiosk hələ heç nə göndərməyib; `stale: true` — son hesabat üç
intervaldan köhnədir (rəqəmlər "indi" deyil). `system.memoryUsedPercent` hesablanmış sahədir.

### `GET /api/admin/kiosks/{id}/telemetry/history?from=&to=&points=120`

`kiosks.view`. Qrafiklər üçün: aralıq (default son 1 saat, ən çox 31 gün) `points`
(10–500) dilimə bölünür, hər dilimin ortalaması qaytarılır:

`[ { "at", "cpuPercent", "memoryUsedPercent", "systemDiskFreeBytes", "spoolDiskFreeBytes", "backendLatencyMs", "queueLength", "samples" } ]`

Dilimdə həmin göstərici üçün dəyər yoxdursa sahə göndərilmir. `from` ≥ `to` → `400 telemetry.rangeInvalid`.

`/hubs/admin` → **`KioskTelemetryUpdated`** (`GET …/telemetry`-nin cavabı ilə eyni gövdə): hər
hesabat gələndə `admins` və `admin-kiosk:{kioskId}` qruplarına.

### `POST /api/kiosks/me/printers/telemetry`

Kiosk token-i. Printerlərin özləri haqqında dedikləri (plan 7.10): seçilmiş printer hər 60
saniyədə, digər aşkarlanan printerlər hər 10 dəqiqədə. → `204`.

```json
{ "printers": [ {
    "name": "HP_LaserJet",
    "manufacturer", "model", "serialNumber", "firmware", "driverName", "driverVersion",
    "connection": "Usb | Network | Other", "address", "macAddress", "uri",
    "state": "idle | printing | stopped", "stateReasons": ["media-empty", "toner-low"], "online", "lastError",
    "supplies": [ { "name", "type": "toner | ink | drum | fuser | waste | other", "color", "levelPercent" } ],
    "trays": [ { "name", "media", "levelPercent" } ],
    "lifetimePages", "colorPages", "monoPages",
    "features": { "color", "duplex", "paperSizes": [], "trays": [], "resolutionDpi", "nativeFormats": [] },
    "spoolerJobs": [ { "id", "sizeBytes", "state", "submittedAt" } ]
} ] }
```

- **Yalnız `name` məcburidir.** Printerin vermədiyi dəyər göndərilmir (`null`) — paneldə "Printer
  bu məlumatı vermir". Adsız sərf / lotok / iş sətri atılır, bütün hesabat rədd olunmur; ən çox
  16 printer, 32 sərf materialı, 16 lotok, 50 spooler işi; mətnlər kəsilir, idarəetmə simvolları atılır.
- Mənbələr (kiosk tərəfində): Linux — IPP `get-printer-attributes` (`ipptool`) və `lpstat`;
  Windows — WMI (`Win32_Printer`, `Win32_PrinterDriver`, `Win32_PrintJob`); şəbəkə printerində
  hər ikisində SNMP (Printer MIB, RFC 3805) sistemin vermədiyini doldurur.
- Sistem spooler-ində **5 dəqiqədən çox** qalan iş → printer üçün **bir** `SpoolerStuck` (High)
  incident; növbə hərəkət edəndə özü bağlanır.

### `GET /api/admin/kiosks/{id}/printers/telemetry`

`printers.view`. Kioskun hər printerinin son oxunuşu, seçilmiş printer birinci (7 gündən köhnə
oxunuşu olan printer siyahıdan düşür): `[ { "kioskId", "sample": { …yuxarıdakı sahələr…, "timestamp",
"printer": { "kioskId", "printerName" }, "selected" }, "stale" } ]`. `stale` — seçilmiş printer üçün
3 dəqiqə, digərləri üçün 30 dəqiqə xəbər yoxdursa.

### `GET /api/admin/printers`

`printers.view`. "Printerlər (ümumi)" səhifəsi (plan 8A.3, T-212): hesabın əhatəsindəki **bütün** kioskların hər
printerinin son oxunuşu — element yuxarıdakı ilə eynidir (`{ kioskId, sample, stale }`), kiosk üzrə, seçilmiş printer
birinci. 7 gündən köhnə oxunuş düşür. Süzgəc ("az toner", "xətalı", "offline") paneldə tətbiq olunur — siyahı kiçikdir
(kiosk başına bir neçə printer) və `PrinterTelemetryUpdated` ilə canlı yenilənir.

### `GET /api/admin/kiosks/{id}/printers/telemetry/history?printer=&from=&to=&points=120`

`printers.view`. Qrafik üçün: aralıq (default son 1 gün, ən çox 31 gün) dilimlərə bölünür, hər
dilimin son oxunuşu: `[ { "at", "lifetimePages", "supplyLevels": { "Black Cartridge": 40 } } ]`.

### `GET /api/admin/kiosks/{id}/printers/telemetry/events?printer=&from=&to=`

`printers.view`. Printerin tarixçəsi (default son 30 gün, ən çox 366 gün, ən çox 500 sətir),
yenidən köhnəyə:

```json
[ { "at", "kind", "subject", "from", "to", "fromLevel", "toLevel", "lifetimePages" } ]
```

Hadisələr hesabat gələn anda — əvvəlki oxunuşla müqayisədən — `printer_events` kolleksiyasına
yazılır və xam oxunuşlar silinəndən sonra da qalır (`Kiosk.PrinterEventRetentionDays`, default 365).
Printerin ilk oxunuşu hadisə yaratmır: tarixçə ondan başlayır.

| `kind` | Nə vaxt | `subject` |
|---|---|---|
| `State` | `idle` / `printing` / `stopped` dəyişdi | — |
| `Online` | Printer əlçatan / əlçatmaz oldu | — |
| `Reasons` | Printerin öz səbəb siyahısı dəyişdi (hər dəyişiklik) | — |
| `Error` | Yeni xəta mətni | — |
| `SupplyReplaced` | Sərf materialının səviyyəsi bir oxunuşda ≥ 20 faiz bəndi qalxdı (yeni kartric); `fromLevel` / `toLevel` faizlə | Materialın adı |
| `PaperRefilled` | Lotokun səviyyəsi ≥ 20 faiz bəndi qalxdı | Lotokun adı |
| `JamStarted` / `JamEnded` | Səbəblərdə "jam" göründü / itdi | Printerin səbəbi (məs. `media-jam-error`) |
| `PaperOutStarted` / `PaperOutEnded` | `media-empty…` / `media-needed…` göründü / itdi | Printerin səbəbi |
| `CoverOpened` / `CoverClosed` | `cover-open…` / `door-open…` göründü / itdi | Printerin səbəbi |

`lifetimePages` — həmin andakı ümumi sayğac ("bir kartric neçə səhifə getdi" buradan hesablanır).
Eyni dəyişiklik eyni əvvəlki oxunuşdan iki dəfə tapılsa (hesabat təkrarlansa) bir sətir olur.
Test çaplar `GET …/commands`-da, printer seçimi dəyişiklikləri audit log-dadır.

`/hubs/admin` → **`PrinterTelemetryUpdated`** `{ kioskId, printers: [ …GET-dəki kimi… ] }`.

---

## Kiosk axtarışı (mobil tətbiq, Addım 5)

Yalnız mobil istifadəçi token-i (`401` anonim, `403` kiosk / admin token-i).
Müştəri yalnız gedə biləcəyi kioskları görür: `Online`, `Paused`, `Offline`,
`Maintenance`. `NotActivated`, `NotConfigured`, `Disabled` kiosk axtarışda
yoxdur, detalı `404 notFound.kiosk`.

`status` — müştərinin gözləyəcəyi: saxlanan status, amma son heartbeat-i
`Kiosk.OfflineAfterSeconds`-dan (60) köhnə olan kiosk `Offline` göstərilir
(statusu saxlayan monitor Addım 7-dədir, T-083).

### `GET /api/kiosks?search=&lat=&lng=&radiusKm=`

→ `{ "items": [ { "id", "code", "name", "address", "lat", "lng", "status", "distanceKm" } ] }`, ən çox 100.

- `search` — ad, kod və ya ünvanın bir hissəsi, böyük-kiçik hərf fərqi yoxdur (ən çox 100 simvol; mətn kimi axtarılır, pattern deyil). Kioskun `id`-si verilərsə dəqiq uyğunluq.
- `lat` + `lng` — ən yaxın birinci, `distanceKm` ilə (`2dsphere`, `Location.Point`). Məkansız sorğuda `distanceKm` yoxdur, sıra koda görədir.
- `radiusKm` — 0,1–100, yalnız `lat` / `lng` ilə.
- Xətalar (`400`): `kiosks.searchTooLong`, `kiosks.searchPointIncomplete` (yalnız biri verilib), `kiosks.latitudeRange`, `kiosks.longitudeRange`, `kiosks.searchRadiusWithoutPoint`, `kiosks.searchRadiusRange`.

### `GET /api/kiosks/{idOrCode}`

`idOrCode` — `id` və ya kod (`ksk-9002` də olar).

```json
{
  "id", "code", "name", "address", "lat", "lng", "status",
  "capabilities": { "color", "duplex", "a3" },
  "paper": [ { "size": "A4", "availableSheets": 480, "state": "Ok" } ],
  "queueLength": 1,
  "prices": { "profileName", "bwPerSide", "colorPerSide", "paperMultipliers", "minOrder", "tiers", "currency" }
}
```

`paper` — kioskun lotoku olan hər ölçü (A3 yalnız printer A3 bacaranda).
`availableSheets` — sayğac minus hələ çap olunmamış sifarişlərə ayrılmış vərəqlər;
lotok tutumu təyin olunmayıbsa sahə yoxdur və `state` = `Unknown`. `state`:
`Ok`, `Low` (200 vərəqdən az — plan 2.15-in A4 Warning seed həddi; admin qaydaları
Addım 7-də), `Out`. `prices` — kioskun qiymət profili (yoxdursa default);
sifariş zamanı qiymət serverdə yenidən hesablanır.

### `GET /api/kiosks/{id}/queue`

**Növbə sətir-sətir (T-379):** cavabda həm də `entries: [{ position, sides, printedSides, status (Printing | Queued), isMine, jobCode?, readyInMinutes }]` — çap olunan birinci. **Başqasının sifarişinin kodu qaytarılmır** (kioskda kod sifarişi ləğv edir); `isMine` və `jobCode` yalnız soruşanın öz sifarişindədir. `readyInMinutes` — kiçik ofis printerinin tempi ilə (4 san/səhifə + 8 san/iş) kobud təxmin, ən az 1.

→ `{ "kioskId", "length" }` — növbədə və çapda olan sifarişlərin **sayı**; kimin olduğu heç vaxt verilmir.

### `GET /api/kiosks/{id}/photo` (T-340)

Kioskun şəkli (tətbiq istifadəçisi; müştərinin tapa bildiyi kiosk). Şəkil yoxdursa `404`.
Cavab şəklin öz tipi ilə gəlir (`image/jpeg` | `image/png` | `image/webp` — tip baytlardan təyin olunur).
Başlıqlar: `X-Content-Type-Options: nosniff`, `ETag` = versiya, `Cache-Control: private, max-age=604800`.
Yeni şəkil URL-də yeni `v` deməkdir.

Siyahıda və detalda `photoUrl` gəlir: API-yə nisbi yol (`api/kiosks/{id}/photo?v={versiya}`). Şəkil yoxdursa bu sahə də yoxdur.

Axtarış bir nöqtənin ətrafında edilibsə, ən yaxın 10 kiosk üçün `queueLength` da gəlir (T-342). Qalanlarında bu sahə yoxdur.

---

## Kiosklar

### `GET /api/admin/kiosks`

`kiosks.view`. **Çağıranın kiosk əhatəsinə görə filtrlənir** — əhatəsi məhdud
operator yalnız öz kiosklarını görür.

→ `[ { "id", "code", "name", "status", "platform", "address", "defaultLanguage",
      "activeDeviceId", "appVersion", "selectedPrinter", "lastHeartbeatAt",
      "lat", "lng", "pricingProfileId" } ]` — `lat`/`lng` xəritə görünüşü üçündür.

`status`: `NotActivated` | `NotConfigured` | `Online` | `Paused` | `Offline` |
`Maintenance` | `Disabled`

**Null sahələr JSON-a yazılmır** (məs. cihazsız kioskda `activeDeviceId` yoxdur).

### Kiosk yarat / redaktə (Addım 2)

Hamısı çağıranın **kiosk əhatəsinə** tabedir: əhatədən kənar kiosk `404` qaytarır
(`403` yox — cavab kioskun mövcudluğunu təsdiqləmir). Hər dəyişiklik
`audit_logs`-a yazılır (admin PIN və onun hash-i heç vaxt yazılmır) və
`configurationChangedAt`-i yeniləyir — kiosk bunu növbəti heartbeat-də görüb
konfiqurasiyasını yenidən alır.

| Metod | Yol | İcazə | Məna |
|---|---|---|---|
| `GET` | `admin/kiosks/{id}` | `kiosks.view` | Detal (aşağıda) |
| `POST` | `admin/kiosks` | `kiosks.create` | Cihazsız kiosk → `201`, status `NotActivated`. `code` boşdursa növbəti `KSK-XXXX` |
| `PUT` | `admin/kiosks/{id}` | `kiosks.edit` | `{ name, lat, lng, address, defaultLanguage, queueDisplayLimit }` |
| `DELETE` | `admin/kiosks/{id}` | `kiosks.delete` | → `204`. **Yalnız heç vaxt cihaz bağlanmamış** kiosk; tarixçəsi olan `400` |
| `PUT` | `admin/kiosks/{id}/limits` | `kiosks.limits.manage` | `{ maxFileSizeMb?, maxPages? }` — `null` = "Default istifadə et" |
| `PUT` | `admin/kiosks/{id}/pricing-profile` | `pricing.manage` | `{ pricingProfileId? }` — `null` = default profil; mövcud olmayan profil `400` |
| `PUT` | `admin/kiosks/{id}/fiscal-terminal` | `fiscal.manage` | `{ fiscalTerminalId? }` |
| `PUT` | `admin/kiosks/{id}/paper/capacity` | `kiosks.edit` | `{ a4, a3 }` (0–100000 vərəq). Kapasitet azaldılanda sayğac ona endirilir |
| `POST` | `admin/kiosks/{id}/admin-pin` | `kiosks.edit` | `{ pin }` — 4–12 rəqəm; yalnız hash saxlanılır |
| `PUT` | `admin/kiosks/{id}/photo` | `kiosks.edit` | Multipart, fayl sahəsi `photo` (T-340). Panel şəkli brauzerdə kiçildib JPEG kimi göndərir. Server yenə yalnız baytlara baxır: JPEG / PNG / WebP imzası, ≤ 2 MB, tip baytlardan. → `{ version, contentType, updatedAt }`. Şəkil şifrəli saxlanılır, köhnəsi silinir. Audit: `kiosks.photo` |
| `DELETE` | `admin/kiosks/{id}/photo` | `kiosks.edit` | → `204` (şəkil yoxdursa da). Audit: `kiosks.photo-removed` |
| `GET` | `admin/kiosks/{id}/photo` | `kiosks.view` | Şəkil (tətbiqdəki cavab kimi). Detalda `photoUrl` |
| `GET` / `PUT` | `admin/kiosk-branding` | `settings.manage` | Bütün kiosklar üçün ana ekran mətnləri (T-387). `PUT` gövdəsi `{ values: { açar: { az, en, ru } } }`. Açarlar: `heroTitle`, `heroSubtitle`, `usbTitle`, `usbHint`, `phoneTitle`, `phoneHint`, `codeTitle`, `codeHint`, `featureSizes(Hint)`, `featureColor(Hint)`, `featureFast(Hint)`, `featureSafe(Hint)`, `hotline`; hər mətn ≤ 160 simvol. Boş mətn saxlanmır (kiosk öz mətnini göstərir); naməlum açar və ya uzun mətn — `400 kiosks.brandingTextInvalid`, heç nə dəyişmir. → `{ kioskId, texts, defaults, image, defaultImage, keys, maxLength, updatedAt }`. Saxlananda bütün kiosklara `KioskConfigChanged`. Audit: `kiosks.branding` |
| `PUT` / `DELETE` / `GET` | `admin/kiosk-branding/image` | `settings.manage` | Ana ekranın şəkli (multipart, sahə `image`): kiosk fotosu kimi yoxlanır (JPEG / PNG / WebP imzası, ≤ 2 MB), şifrəli saxlanılır. Audit: `kiosks.branding-image`, `kiosks.branding-image-removed` |
| `PUT` | `admin/kiosk-branding/layout` | `settings.manage` | Ana ekranın yerləşdirməsi (T-441), paneldə drag and drop ilə: `{ layout: { cards: ["usb","phone","code"], features: ["featureSizes", …], imageLeft } \| null }`. `cards` — üç giriş yolunun hamısı, hər biri bir dəfə (`400 kiosks.layoutCards`); `features` — göstərilən imkanlar sırası ilə, buraxılan gizlədilir, təkrarsız, yalnız tanınan açarlar (`400 kiosks.layoutFeatures`); `imageLeft` — şəkil solda. `null` — kioskun öz düzülüşü. Eyni yerləşdirmə təkrar göndəriləndə heç nə yazılmır. Cavab `KioskBrandingView`-dur (`layout`, kiosk üçün `defaultLayout`). Kiosk konfiqurasiyasında `branding.layout` — kioskun özününkü, yoxdursa ümuminin; yoxdursa sahə yoxdur. Saxlananda kiosklara `KioskConfigChanged`. Audit: `kiosks.branding-layout` |
| `PUT` | `admin/kiosks/{id}/branding/layout` | `kiosks.edit` | Bir kioskun öz yerləşdirməsi (T-441), eyni gövdə; `null` — ümumini izləyir |
| `GET` / `PUT` | `admin/contact-channels` | `settings.manage` | Tətbiqin "Əlaqə" kanalları (T-438): `[{ kind: Phone \| WhatsApp \| Telegram \| Email, value, isActive, link }]` — hər növ bir dəfə, həmişə dördü qaytarılır. `PUT` gövdəsi `{ channels: [{ kind, value, isActive }] }`; boş dəyər deaktiv saxlanılır. `link`-i server hesablayır və yalnız dörd yerə ola bilər: `tel:`, `https://wa.me/…` (və ya `api.whatsapp.com` / `chat.whatsapp.com` linki), `https://t.me/…` (və ya `telegram.me`), `mailto:`. Səhv dəyər / aktiv boş kanal — `400` (`contact.invalidPhone` / `invalidWhatsApp` / `invalidTelegram` / `invalidEmail` / `valueRequired`), heç nə dəyişmir. Audit: `settings.contact` |
| `GET` | `contact` | anonim | Tətbiq üçün yalnız **aktiv** kanallar, tətbiqin sırası ilə: `[{ kind, value, link }]`; heç biri yoxdursa `[]`. Bir dəqiqəlik keş (`ResponseCache`) |
| `GET` / `PUT` | `admin/kiosks/{id}/branding` | `kiosks.view` / `kiosks.edit` | Bir kioskun öz mətnləri (T-387): yuxarıdakı kimi; `defaults` — kioskun öz mətni olmayan yerdə göstərilən default. Yalnız həmin kiosk `KioskConfigChanged` alır |
| `PUT` / `DELETE` / `GET` | `admin/kiosks/{id}/branding/image` | `kiosks.edit` / `kiosks.view` | Bir kioskun öz şəkli; yoxdursa kiosk default-un şəklini göstərir |
| `GET` | `admin/kiosks/{id}/devices` | `devices.view` | Cihaz tarixçəsi: bağlı və ayrılmış bütün cihazlar (`isActive`, platforma, versiya, hostname, aktivləşdirmə / ayrılma vaxtı və səbəbi, son əlaqə) |

**POST gövdəsi:**

```json
{
  "name": "Nizami küçəsi",
  "code": null,
  "lat": 40.4093, "lng": 49.8671, "address": "Nizami küç. 10, Bakı",
  "defaultLanguage": "az",
  "queueDisplayLimit": 5,
  "maxFileSizeMb": null, "maxPages": null,
  "pricingProfileId": null,
  "fiscalTerminalId": null,
  "paperCapacityA4": 500, "paperCapacityA3": 250,
  "adminPin": "482915"
}
```

Qaydalar: ad və ünvan məcburi; `queueDisplayLimit` 3 və ya 5; `defaultLanguage`
az / en / ru; limitlər 1–2048 MB və 1–10000 səhifə; kod `KSK-0000` formatında və unikal.

**Detal cavabı:** `id, code, name, status, lat, lng, address, defaultLanguage,
queueDisplayLimit, maxFileSizeMb { override, default, effective }, maxPages { … },
pricingProfileId, pricingProfileName` (bağlı və ya default profil)`, fiscalTerminalId,
paper { A4: { capacity, current, lastRefillAt, counted }, A3: { … } }, hasAdminPin,
activeDeviceId, platform, appVersion, selectedPrinter, lastHeartbeatAt,
configurationChangedAt, createdAt, revision`. **PIN heç vaxt qaytarılmır.**

Printerlər, əmrlər, telemetriya və status əməliyyatları kiosk tətbiqi ilə birlikdə
Addım 3-dədir.

---

## Cihazların idarəsi

### `GET /api/admin/devices?status=Pending`

`devices.view`. `status`: `Pending` | `Active` | `Revoked` | `Expired` (boş
buraxılsa hamısı).

→ `[ { "id", "status", "platform", "appVersion", "agentVersion", "hostname",
      "os", "lastIp", "registeredAt", "lastSeenAt", "kioskId", "kioskCode",
      "hasValidPairingCode", "pairingCodeExpiresAt", "reportedPrinters": [] } ]`

**Pairing kodu qaytarılmır** — yalnız hash kimi saxlanılır. Panel kodun
etibarlı olub-olmadığını göstərir, kodu isə operator kiosk ekranından oxuyur.

### `POST /api/admin/devices/lookup`

`kiosks.activate`. `{ "codeOrQr": "K7QM-4XPT" }` — bare kod və ya
`neoprint://activate/{deviceId}?code=...` QR məzmunu.

→ `DeviceDetails`: `{ "deviceId", "status", "platform", "appVersion",
"fingerprint" {...}, "printers": [...], "lastIp", "registeredAt",
"lastSeenAt", "kioskId", "kioskCode" }`

Tapılmasa `404` — **axtarılan kod cavabda qaytarılmır**. QR məzmununda `code` varsa, o, həmin cihazın kodu ilə tutuşdurulur: cihazın id-si düz, kodu səhv olan QR da `404` alır (T-265).

### `POST /api/admin/devices/{id}/activate`

`kiosks.activate`. `Idempotency-Key` qəbul edir. `newKiosk` göndərilibsə əlavə olaraq `kiosks.create` tələb olunur — onsuz `403` (T-265: Operator rolu cihazı mövcud kioska bağlayır, kiosk yaratmır). `kioskId` çağıranın kiosk əhatəsindən kənardadırsa `403`. Operator panelinin "Kiosk aktivləşdir" ekranı (`/operator/activate`) bu iki sorğudan başqa heç nə işlətmir.

```json
{
  "kioskId": null,
  "newKiosk": {
    "name": "Mərkəz filialı",
    "code": null,
    "lat": 40.4093, "lng": 49.8671,
    "address": "Bakı, ...",
    "pricingProfileId": null,
    "maxFileSizeMb": null, "maxPages": null, "queueDisplayLimit": null,
    "defaultLanguage": "az",
    "fiscalTerminalId": null,
    "paperCapacityA4": 500, "paperCapacityA3": 250,
    "adminPin": "135790"
  },
  "selectedPrinterName": "HP LaserJet"
}
```

`kioskId` **və ya** `newKiosk` verilir. `code` boş buraxılsa növbəti `KSK-nnnn`
avtomatik verilir. `adminPin` ən azı 4 rəqəm; kioska yalnız PBKDF2 hash-i gedir.

→ `{ "deviceId", "kioskId", "kioskCode", "kioskStatus" }`

- Mövcud kiosk çağıranın əhatəsindən kənardırsa `403`.
- Kioskda artıq cihaz varsa **köhnə cihaz ləğv olunur** (avadanlıq dəyişmə
  axını) — kiosk kodunu, konfiqurasiyasını və sayğaclarını saxlayır.
- Printer seçilməsə kiosk `NotConfigured` statusunda aktivləşir.
- Təkrar çağırış (eyni cihaz, eyni kiosk) xəta deyil.

### `POST /api/admin/devices/{id}/revoke`

`devices.revoke`. `Idempotency-Key` qəbul edir. `{ "reason": "..." }` → `204`

Səbəb audit log-a yazılır. Cihaz **dərhal** etibarsız olur: mövcud token-i
növbəti sorğuda 403 alır. Kiosk `NotActivated` olur, hər şeyini saxlayır.

### Ən son buraxılış — anonim (T-327)

Provisioning skripti (kimliyi olmayan yeni kiosk) üçün. Giriş yoxdur; ünvan üzrə saatda `RateLimits:ReleaseDownloadPerHour`
(60) sorğu, artıq olsa `429`.

| Metod | Yol |
|---|---|
| `GET` | `/api/releases/latest/{component}/{platform}?channel=stable\|pilot` |
| `GET` | `/api/releases/{component}/{platform}/{version}/{file}` — `file`: `manifest`, `signature`, `package` |

`component`: `app`, `agent`, `provisioning`; `platform`: `win-x64`, `linux-x64`. Göstərilən yalnız: açar dəsti
**production** olan, serverin production açarları ilə imzası yoxlanan (hər sorğuda yenidən), **dərc olunmuş**
(`channel=stable` — Stabil kanalda; `pilot` — Pilot və Stabil), geri çəkilməmiş və heç bir yayımı geri qaytarılmamış
(`RolledBack`) buraxılış; ən yüksək versiya. Staging açarı qəbul edən server (test serveri, development) heç nə
göstərmir (`404`). Cavab: `{ component, platform, version, channel, keySet, keyId, minAgentVersion, fileName, size,
sha256, builtAt, manifestPath, signaturePath, packagePath }` — kimin yüklədiyi, yayımlar, saxlama yeri yoxdur. Fayllar
manifest və imzanın **imzalanmış baytlarıdır**; şərtə uyğun gəlməyən versiyanın faylı `404`. Etibar mənbəyi deyil:
skript imzanı flaşdakı Agent ilə özü yoxlayır (`docs/KIOSK_PROVISIONING.md`). `400 releases.channelInvalid`.

### Enrollment token-lər

`devices.enroll`.

| Metod | Yol |
|---|---|
| `GET` | `/api/admin/enrollment-tokens` |
| `POST` | `/api/admin/enrollment-tokens` (`Idempotency-Key`) |
| `DELETE` | `/api/admin/enrollment-tokens/{id}` — gövdə `{ "reason" }` (istəyə görə, ≤ 500; panel soruşur), audit-in `reason`-una yazılır (T-327) |

`POST` gövdəsi: `{ "kioskId", "newKiosk", "ttlHours", "maxUses" }` — ya `kioskId` (mövcud, cihazı olmayan kiosk; `maxUses` yalnız 1), ya `newKiosk` (aktivləşdirmə sihirbazının sahələri, kod boş — hər kiosk növbəti `KSK-nnnn`-i alır; `maxUses` 1–50, golden image-in klonları üçün, T-327). `ttlHours` 1–720 (verilməsə `EnrollmentTokenTtlHours`). Pozuntular: `devices.enrollmentUsesInvalid`, `devices.enrollmentCodeForOne`, `devices.enrollmentTtlInvalid`, şablon sahələri sihirbazdakı kimi (`kiosks.pinTooShort` …).

→ `{ "id", "token", "expiresAt", "kioskId", "kioskCode", "windowsCommand", "linuxCommand", "maxUses" }`

`GET` sətri: `{ …, "maxUses", "uses", "isUsable" }`. Hər istifadə atomikdir (eyni anda təqdim edən cihazlardan son istifadəni yalnız biri alır) və `devices.enrollmentToken.use` kimi audit-ə yazılır (açarı verən admin adına: cihaz, kiosk kodu, "use N of M"). Qeydiyyat limiti (T-309) bu açar üzrə saatda `max(EnrollmentTokenPerHour, 2 × maxUses)`.

**`token` yalnız bu bir dəfə qaytarılır** — serverdə yalnız hash-i saxlanılır.
Yaratma və ləğv `audit_logs`-a düşür (`devices.enrollmentToken.create` — hədəf kiosk və bitmə vaxtı; `devices.enrollmentToken.revoke`), tokenin özü heç vaxt yazılmır (T-165).
`windowsCommand` / `linuxCommand` provisioning skripti üçün hazır əmrdir.

`GET` token-in özünü qaytarmır:
`{ "id", "kioskId", "kioskCode", "newKioskName", "createdAt", "expiresAt",
"usedByDeviceId", "revokedAt", "isUsable" }`

Token **bir dəfəlikdir**.

---

## Feature flag-lar

### `GET /api/features`

Anonim və ya hər hansı token. Çağıran üçün qiymətləndirilmiş flag-lar.

→ `{ "scheduled_print": true, "data_export": false, ... }` (açarlar `FeatureFlag.MvpFlags`; mobil
tətbiq göndərilməyən açarı "açıq" sayır, backend də elə)

Qiymətləndirmə sırası: kiosk override → allowlist → faiz (yalnız qeydiyyatlı
istifadəçi üçün; anonim kiosk sessiyasında default qərar verir) → default.

### `GET /api/admin/features`

`features.manage`. Tam konfiqurasiya.

→ `[ { "id", "key", "description", "defaultEnabled", "platforms",
      "kioskOverrides": { "<kioskId>": true }, "userAllowlist": [],
      "rolloutPercent", "updatedAt" } ]`

### `PUT /api/admin/features/{key}`

`features.manage`.

`{ "defaultEnabled", "rolloutPercent", "kioskOverrides", "userAllowlist" }` →
yenilənmiş flag. Saxlanan kimi Redis keşi (`features:all`) təmizlənir — dəyişiklik dərhal tətbiq olunur.

### Söndürülmüş flag: yalnız yeni istifadə bağlanır (T-148)

Rədd cavabı həmişə eynidir: `404`, `code = features.unavailable`, `feature = <açar>`
(`[RequireFeature]` atributu və ya use-case daxilində `FeatureDisabledException`). Kiosk bəlli olan
yoxlamalar use-case-dədir ki, kiosk override (pilot) tətbiq olunsun.

| Flag | Bağlanan (yeni) | Açıq qalan (artıq yaradılmış / ödənilmiş) |
|---|---|---|
| `scheduled_print` | `POST schedules` | siyahı, vaxtı dəyiş, "Çapa ver", ləğv, ödənilməmişin ödənişi |
| `user_qr_print` | `POST prepared-prints`, `POST prepared-prints/paid`, kioskda `POST print-jobs/pending-for-user/prepared/{id}`; QR oxunanda ödənilməmiş hazırlıqlar siyahıya düşmür | `GET users/me/qr(.png)`, kioskda QR oxutma + ödənilmiş sifarişin `release`-i, siyahı, ləğv |
| `mobile_session_print` | `POST sessions` (yeni sessiya) | açıq sessiyanın uzadılması və ondakı sifariş |
| `mobile_payment_at_kiosk` | kioskda `POST payments/intents` (`MobileApp`), kiosk kanalı ödənişinin `GET payments/{id}/app` və `pay-with-app`-i (ödənilməmiş, rezervasiyasız) | başlamış / ödənilmiş ödəniş, bank QR, tətbiqdə ödənilən sifarişlər (`Mobile` kanalı) |
| `promo_codes` | promokodun tətbiqi (`promos.disabled`) | — |
| `data_export` | `POST users/me/export` | `GET users/me/export`, hazır arxivin linki |

---

## SignalR hub-ları

| Hub | Kim | Nə üçün |
|---|---|---|
| `/hubs/provisioning` | Provisioning token | Aktivləşdirmə anında cihaza xəbər verilir — cihaz kod ekranından özü keçir |
| `/hubs/admin` | Admin token | `PermissionsChanged`, `DeviceRegistered` / `DeviceActivated` / `DeviceRevoked`, `QueueUpdated` (yalnız hesabın əhatəsindəki kiosklar üçün); `KioskStatusChanged` (`{kioskId, status}` — kioskun statusu **hər** dəyişəndə: printer dayandı / qayıtdı, heartbeat itdi / qayıtdı, administrator fasilə verdi / davam etdirdi, test çap keçdi, cihaz bağlandı / ayrıldı; status yazılan yerdə göndərilir — T-248), `IncidentRaised` (`{incidentId, type, severity, kioskId}`) və `IncidentResolved` (`{incidentId, type, status, kioskId}` — təsdiqləndi və ya bağlandı): kioska aid hadisə yalnız həmin kioskun əhatəsindəki hesablara, kioska aid olmayan — bütün kioskları görənlərə gedir; `RefundStatusChanged` (`{refundId, paymentId, status}`), `PaymentSucceeded` (`{paymentId, kioskId, amount}` — ödəniş təsdiqlənəndən sonra), `FiscalStatusChanged` (`{receiptId, status}`); `AccountChanged` (gövdəsiz, yalnız həmin hesabın bağlantılarına — əhatəsi / rolları dəyişdi: panel profilini yenidən oxuyur və yenidən qoşulur) |

**`/hubs/admin` — kim nəyi eşidir (T-245, T-261).** Hər hadisənin auditoriyası var: eyni məlumatı REST ilə oxuya bilən hesablar — səhifənin sorğusunun tələb etdiyi icazə **və** kioskun əhatəsi. Bağlantı yalnız daxil olduğu auditoriyaların qruplarına qoşulur; `admins` qrupuna (hamı) yalnız məlumat daşımayan `PermissionsChanged` gedir.

| Hadisələr | İcazə (hər hansı biri) | Əhatə |
|---|---|---|
| `KioskStatusChanged`, `KioskTelemetryUpdated`, `CommandResult` | `kiosks.view` | kiosk |
| `KioskPrintersUpdated`, `PrinterTelemetryUpdated` | `printers.view` | kiosk |
| `QueueUpdated` | `jobs.view` | kiosk |
| `SupplyAlertRaised`, `SupplyAlertCleared` | `supplies.view` | kiosk |
| `ServiceTaskAssigned`, `ServiceTaskUpdated` | `service.tasks.view` (təyin olunan hesab öz tapşırığını bu icazəsiz də eşidir) | kiosk |
| `IncidentRaised`, `IncidentResolved` | `incidents.view` | kiosk; kioska aid olmayan — yalnız bütün kioskları görənlər |
| `PaymentSucceeded` | `payments.view` | ödənişin kioskı; kiosksuz (balans artırma) — yalnız bütün kioskları görənlər |
| `RefundStatusChanged` | `refunds.view`, `payments.view` | ödənişin kioskı (eyni qayda) |
| `FiscalStatusChanged` | `fiscal.view`, `receipts.view`, `payments.view` | çekin kioskı (eyni qayda) |
| `DeviceRegistered`, `DeviceActivated`, `DeviceRevoked` | `devices.view` | — |
| `StorageSyncProgress`, `StorageSyncCompleted`, `StorageHealthChanged` | `storage.manage`, `dashboard.view` | — |
| `FeatureFlagsChanged` | `features.manage` | — |

Auditoriya qoşulma anında hesablanır; rolun icazələri dəyişəndə həmin rolu daşıyan hesabların bağlantıları da bağlanır (aşağıda). Hər bildirişin həqiqətən göndərildiyini `HubContractTests` yoxlayır (çağıranı olmayan bildiriş testi düşürür).

**`/hubs/admin` bağlantısının ömrü (T-248, T-249).** Bağlantının hansı kioskların hadisələrini alacağı qoşulma anında hesablanır, ona görə server bağlantını bağlayır: (1) hesabın kiosk əhatəsi / rolları dəyişəndə, daşıdığı rolun icazələri dəyişəndə (T-261), hesab söndürüləndə və şifrəsi sıfırlananda — dərhal; (2) bağlantının açıldığı access token-in müddəti bitəndə (15 dəqiqə). Klient özü yenidən qoşulmalıdır və hər qoşulmada **etibarlı** token verməlidir: müddəti bitmiş və ya bitməyə 30 saniyədən az qalmış token-i əvvəlcə `POST auth/admin/refresh` ilə dəyişir. "Sorğu göndər, `401` gəlsə dəyiş" burada işləmir — API müddəti bitmiş token-i saat fərqi tolerantlığı (30 saniyə) ərzində hələ qəbul edir, hub isə belə token ilə açılan bağlantını dərhal bağlayır (T-262). Hadisə yalnız bağlantı olanda çatır: yenidən qoşulandan sonra klient göstərdiyi məlumatı REST ilə yenidən oxuyur; bağlantı yoxdursa 30 saniyədən bir sorğu ilə izləyir.
| `/hubs/kiosk` | Kiosk token | Qrup `kiosk:{kioskId}` (token-dəki kiosk). `QueueUpdated` (`{kioskId, queue[]}`), `JobAdded`, `JobCancelled` (`{kioskId, jobId}`), `PrinterConfigChanged`, `KioskConfigChanged`, `KioskCommand`, `PaymentConfirmed` (`{kioskId, paymentId, jobId}`), `SessionOpened` (`{kioskId, sessionId, expiresAt}` — telefon qoşuldu; kim olduğu yoxdur, ekran ictimaidir), `SessionClosed` (`{kioskId, sessionId, reason}`: `Closed` / `Expired` / `Replaced`) |
| `/hubs/user` | User token | Qrup `user:{userId}` (token-dəki istifadəçi; başqasının hadisəsi heç vaxt gəlmir). `JobStatusChanged` (`{jobId, jobCode, status}` — `Suspected` daxil), `PaymentStatusChanged` (`{paymentId, jobId, status}`), `RefundStatusChanged` (`{refundId, paymentId, jobId, status, amount, destination}`), `SessionClosed` (`{sessionId, kioskId, reason}`). Mesaj yalnız xəbərdir: cari statusu daşıyır, təfərrüat API-dən oxunur; itən və ya təkrar gələn mesaj heç nəyi pozmur |

Redis backplane ilə işləyir, ona görə bir necə API instansiyası eyni qrupları
xidmət edə bilir.

---

## Sessiyalar (`/api/sessions`, mobil tətbiq, Addım 5)

Yalnız mobil istifadəçi token-i. Sessiya — tətbiqin bir kioskla müvəqqəti əlaqəsi
(Bölmə 9.3): Redis-də `session:{id}` → `{UserId, KioskId, ExpiresAt}`, ömrü
`KioskSession.TtlMinutes` (10) fəaliyyətsizlik; sessiyada verilən hər sifariş müddəti
yenidən başladır. İstifadəçinin eyni anda bir sessiyası olur. Redis itsə açıq
sessiyalar itir, istifadəçi yenisini açır; verilmiş sifarişlər MongoDB-dədir.

### `POST /api/sessions`

`{ "kiosk": "KSK-9002" }` (kod — hərf fərqi yoxdur — və ya `id`) → `{ id, kioskId, kioskCode, kioskName, expiresAt, ttlMinutes }`.
Eyni kioskda təkrar açmaq **eyni sessiyanı** uzadır (ikiqat toxunuş iki sessiya açmır);
başqa kioskda açmaq əvvəlkini bağlayır (`SessionClosed`, `Replaced`). Kiosk `SessionOpened`
alır. Kiosk `Online` deyilsə → `409 sessions.kioskNotTakingOrders`; aktivləşdirilməmiş,
quraşdırılmamış, söndürülmüş və ya olmayan kiosk → `404 notFound.kiosk`; boş → `400 sessions.kioskRequired`.

### `GET /api/sessions/current` · `GET /api/sessions/{id}`

İstifadəçinin açıq sessiyası (`current` — yoxdursa `204`). Bitmiş, bağlanmış və ya başqasının sessiyası → `404 notFound.session`.

### `DELETE /api/sessions/{id}`

`204`. Kiosk `SessionClosed` (`Closed`) alır. Artıq bitmiş sessiya üçün də `204` (idempotent), heç kimə ikinci dəfə xəbər verilmir.

Vaxtı bitən sessiyalar dəqiqədə bir (`kiosk-session-expiry` Hangfire işi) kioska və tətbiqə
`SessionClosed` (`Expired`) kimi bildirilir — hər biri bir dəfə.

### `POST /api/sessions/{id}/print-jobs` (`Idempotency-Key` məcburi)

Plan 9.3 addım 2 (`Source=MobileSession`): hesabdakı hazır faylın sessiya kioskunda sifarişi.
`{ "fileId", "options": { copies, pageRange, color, duplex, paper, orientation, pagesPerSheet, scaling } }` →
`{ jobId, jobCode, paymentId, amount, currency, expiresAt, pages, sheets }`.

- Kioskun `POST /api/print-jobs`-i ilə **eyni qaydalar**: səhifə limiti, printerin imkanları, kağız (`Paper.BlockWhenInsufficient`), qiymət kioskun profilindən snapshot (`PrintOrderRules`).
- Sifariş `PendingPayment`; cavabdakı `paymentId` tətbiqin öz ödənişidir (`MobileApp`, kanal `Mobile`, istifadəçiyə bağlı) — `GET /api/payments/{id}/app` və `POST /api/payments/{id}/pay-with-app` ilə ödənilir (balans / kart / bonus / promokod, kiosk QR-ı ilə eyni). `Payment.TimeoutMinutes` keçərsə sifariş vaxtı bitir.
- Sifariş faylın **o anki PDF-ini** saxlayır (`PrintFile`); sifariş bitməyənə qədər (ödəniş gözləyir, ödənilib, növbədə, çapda, dayanıb, baxışda) faylı redaktə etmək və silmək → `409 files.inUseByOrder`.
- Xətalar: sessiya yoxdur / bitib / başqasınındır → `404 notFound.session`; fayl başqasınındır və ya yoxdur → `404 notFound.file`; fayl hazır deyil → `409 files.notReadyNamed`; kiosk sifariş qəbul etmir → `409 sessions.kioskNotTakingOrders`.
- Plan `POST print-jobs` yazır; həmin marşrut kioskundur (yalnız kiosk token-i), ona görə tətbiqin sifarişi sessiyanın altındadır (`DECISIONS.md`, 2026-10-03).

---

## Health check-lər

| Yol | Nə yoxlayır |
|---|---|
| `/health/live` | Proses qalxıb (heç bir asılılıq yoxlanmır) |
| `/health/ready` | Mongo, Redis, RabbitMQ, MassTransit, OpenBao |
| `/health` | Hamısı, detallı JSON cavabla |

Production-da OpenBao-da məcburi açar olmasa API **başlamır**.

## Fayllar (`/api/files`)

Hamısı **istifadəçi token-i** tələb edir (`files/formats` istisna). Başqasının
faylı **`404`** qaytarır, `403` yox: `403` id-nin mövcudluğunu təsdiqləyər və
sayma hücumuna imkan verər.

### `POST /api/files`

`multipart/form-data`:

| Sahə | Tip | Məna |
|---|---|---|
| `file` | fayl | Məcburi |
| `kioskId` | GUID | Seçilibsə həmin kioskun ölçü limiti tətbiq olunur |
| `source` | mətn | Yalnız `Uploaded` (default). `Scan` / `Layout` / `Shared` → `400 files.sourceNotAllowed`: onların öz endpoint-i və yoxlamaları var (Addım 6) |
| `isSensitive` | bool | Şəxsi sənəd — avtomatik silinmə defolt olaraq `AfterPrint` olur |

→ `201` + fayl obyekti.

**Format uzantı ilə deyil, məzmun imzası ilə müəyyən edilir.** Uzantı yalnız
konteyner formatlarında (OOXML/OpenDocument, köhnə Office) qeyri-müəyyənliyi
həll edir. Məzmunla uzantı ziddiyyət təşkil edərsə fayl rədd olunur.

Ölçü limiti **iki dəfə** yoxlanılır: elan edilmiş uzunluqla (oxumadan əvvəl) və
faktiki uzunluqla (yazıldıqdan sonra).

Cavabda `status` = `Pending`: konvertasiya sorğudan sonra, ayrıca prosesdə
işləyir. `Ready` olandan sonra `pageCount` doludur.

### `GET /api/files?page=&pageSize=`

→ `{ "items": [...], "total": n }`. Yenidən köhnəyə doğru, silinmişlər yoxdur.

### `GET /api/files/{id}`

→ Fayl obyekti: `id`, `fileName`, `extension`, `mediaType`, `source`, `status`
(`Pending` / `Converting` / `Ready` / `Failed`), `failureReason`, `sizeBytes`,
`pageCount`, `isSensitive`, `autoDelete`, `versionCount`, `createdAt`,
`editLocked` (saxlanılmış skan — yalnız çap, Addım 6), `hasLayout` ("Tərtibatı
redaktə et" açılır), `documentType`, `physicalWidthMm`, `physicalHeightMm` (skan),
`currentExtension` (cari versiyanın formatı — səhifə redaktəsindən sonra sənəd `pdf` olur; Office redaktoru buna baxır, T-459).

### `GET /api/files/{id}/content`

Faylın **ilk yüklənən** variantı, deşifrə olunmuş. Range dəstəklənir. Redaktədən sonra cari variant `GET /api/files/{id}/versions/{n}/content`-dədir (`isCurrent` olan versiya); mobil "Cihaza yüklə" və mətn redaktoru onu götürür (T-519).

**Pre-signed link verilmir:** store-dakı baytlar şifrəlidir (link yararsız
olardı) və link sahiblik yoxlamasını yan keçərdi.

### `GET /api/files/{id}/pdf`

Çevrilmiş PDF — preview, səhifə sayı və çap bunu işlədir. Fayl hələ
çevrilirsə və ya uğursuz olubsa `400` + izah.

### `GET /api/files/{id}/pages/{n}.png?width=`

Bir səhifə PNG kimi (mobil "Fayllarım" önizləməsi). `n` 1-dən başlayır.
`width` 320 / 640 / 960 / 1280 / 1600-dən ən yaxın böyüyə yuvarlanır (default 960;
hündürlük səhifənin nisbətinə görə). Fayl `Ready` olmalıdır, əks halda `400` +
izah; olmayan səhifə `400`; başqasının faylı `404`.

`Cache-Control: private, max-age=86400` və PDF məzmununa bağlı `ETag` — eyni
səhifə üçün `If-None-Match` göndərilsə `304`, yenidən render olunmur.

**Server keşi.** Çəkilmiş səhifə şəkli API-nin yaddaşında saxlanılır (açar: PDF-in hash-i +
səhifə + en; ən çox 64 MB, son istəkdən 10 dəqiqə sonra unudulur —
`Conversion:PreviewCacheMegabytes`, `Conversion:PreviewCacheMinutes`). `ETag`-ı olmayan
klient (ikinci telefon, təmizlənmiş keş, paylaşılan faylın alıcısı) eyni səhifəni istəyəndə
converter prosesi başlamır. Keş yalnız icazə yoxlamasından sonra oxunur; Redis-ə və diskə
yazılmır; eyni səhifə üçün eyni anda gələn sorğular bir çəkilişi paylaşır.

Səhifəni API özü çəkmir: şəbəkəsiz `converter` konteynerindəki alət çəkir
(ADR-0005). Converter işləmirsə cavab **`503`**-dür:

```json
{
  "title": "Sənəd emalı xidməti cavab vermir",
  "detail": "Sənəd emalı xidməti hazırda işləmir, ona görə bu əməliyyat alınmadı. Fayllarınız yerindədir — bir az sonra yenidən cəhd edin.",
  "status": 503,
  "code": "files.processingUnavailable"
}
```

Eyni `503` converter-ə ehtiyacı olan bütün sorğularda gəlir: `POST
files/{id}/edit` (səhifə və şəkil redaktəsi), `POST files/scan`, `POST
files/layout`, `PUT files/{id}/layout`, `GET shares/{id}/pages/{n}.png`.
Klient bunu "faylda problem var" kimi yox, "bir az sonra yenidən cəhd et" kimi
göstərir; sorğu təkrar göndərilə bilər.

**Converter məşğul olanda.** Kiminsə gözlədiyi sorğular üçün eyni anda ən çox
`Conversion:InteractiveParallel` (3) converter prosesi işləyir; onların arxasında ən çox
`Conversion:InteractiveQueueLength` (48) sorğu, hər biri ən çox
`Conversion:InteractiveQueueSeconds` (10 saniyə) gözləyir. Növbəyə sığmayan və ya vaxtı
bitən sorğu **`503`** + **`Retry-After: 3`** alır — asılı qalmır:

```json
{
  "title": "Sənəd emalı xidməti məşğuldur",
  "detail": "Sənəd emalı xidməti hazırda məşğuldur, ona görə bu əməliyyat növbəyə sığmadı. Fayllarınız yerindədir — bir neçə saniyədən sonra yenidən cəhd edin.",
  "status": 503,
  "code": "files.processingBusy"
}
```

Rədd olunan sorğu heç bir proses başlatmır və spool-a heç nə yazmır. Bu, converter-in
ümumi həddidir; bir çağıranın öz həddi ayrıdır — dəqiqədə 120 sorğu, aşanda `429`.

### `POST /api/files/{id}/edit`

Redaktəni **yeni versiya** kimi saxlayır (plan 2.2). Orijinal toxunulmaz qalır;
fayl `Pending` olur və upload kimi yenidən çevrilir — səhifə sayı, önizləmə və
qiymət redaktəyə uyğunlaşır. Gövdədə **yalnız biri**:

```json
{ "pages": [ { "page": 3, "rotate": 90 }, { "page": 1, "rotate": 0 } ] }
{ "image": { "rotate": 90, "crop": { "x": 0, "y": 0, "width": 0.5, "height": 1 },
             "grayscale": true, "brightness": 10, "contrast": -5 } }
{ "text": "mətn faylının yeni məzmunu" }
```

- `pages` — nəticənin səhifələri, sırası ilə: göstərilməyən səhifə silinir, sıra
  dəyişir, `rotate` (0/90/180/270, saat əqrəbi ilə) fırladır. Cari PDF üzərində
  işləyir, ona görə Office faylları üçün də (konvertasiyadan sonra) — nəticə PDF versiyadır.
- `image` — yalnız şəkil faylları: kəsmə (0–1 nisbətlər), fırlatma, ağ-qara,
  parlaqlıq / kontrast (-100…100), bu ardıcıllıqla. JPEG/PNG/WebP öz formatında,
  qalanları PNG kimi yazılır.
- `text` — yalnız düz mətn faylları: TXT, JSON, CSV, XML, HTML/HTM (ən çox 1 000 000 simvol, T-458). Versiya faylın öz formatında saxlanılır (CSV yenə CSV, JSON yenə JSON); Office faylları burada redaktə olunmur (`400 files.edit.textOnly`).
- PS / PCL / XPS redaktə olunmur (`400`) — çapda səhifə aralığı seçilir.
- Fayl `Ready` deyilsə `400`. "Səhifədə yerləşdir" `files/layout`-dadır (plan 2.11).
- Saxlanılmış skan (`editLocked`) → `400 files.edit.scanLocked`; tərtibat faylı →
  `400 files.edit.useLayoutEditor` (`PUT files/{id}/layout` ilə dəyişdirilir).

Ən çox `Files.VersionsToKeep` (default 5) versiya saxlanılır; köhnələri storage-dan
silinir. Əvəz olunan çevrilmiş PDF də silinir.


Bu faylla verilmiş sifariş hələ bitməyibsə → `409 files.inUseByOrder` (sifariş qiymətləndirildiyi PDF-i çap edir).

### `POST /api/files/{id}/office-session` (T-459)

Word / Excel / PowerPoint faylını (və OpenDocument qohumlarını; makrolu `docm`, `xlsm` və `wps` xaric)
Collabora Online redaktorunda açır. `office_editor` flag-i söndürülüdürsə (default) → `404`.

→ `{ "editorPath", "accessToken", "accessTokenTtl" }`, `Cache-Control: no-store`.

- `editorPath` — redaktor səhifəsi **API-nin öz origin-ində** (`/browser/{hash}/cool.html?WOPISrc=...`);
  admin nginx `/browser/`, `/cool/.../ws` və `/cool/clipboard`-u Collabora-ya ötürür.
- `accessToken` — səhifəyə `POST` forması ilə `access_token` kimi göndərilir, **URL-ə yazılmır**.
  Təsadüfi, şəffaf olmayan tokendir; Redis-də yalnız SHA-256 həşi saxlanılır, 30 dəqiqə yaşayır.
- `accessTokenTtl` — tokenin bitmə vaxtı, Unix millisaniyə (WOPI belə istəyir).

Xətalar: `400 office.notOffice` (cari versiya Office sənədi deyil, məs. səhifə redaktəsindən sonra PDF),
`400 files.edit.notReady` / `scanLocked` / `useLayoutEditor`, `409 files.inUseByOrder`,
`409 office.unavailable` (Collabora bu serverdə işləmir və ya başlayır).

Redaktorda "Saxla" (və ya redaktordan çıxış) faylın **öz formatında** yeni versiyadır
(`files.note.officeEdited`), fayl əvvəlki redaktələr kimi yenidən çevrilir. Avtomatik saxlama söndürülüb.

**WOPI host (`/wopi/files/{id}`)** — yalnız stack daxilində Collabora üçündür, nginx onu xaricə ötürmür:
`GET` CheckFileInfo (çap / ixrac / paylaşma söndürülüb, `SupportsLocks=false`; `PostMessageOrigin` — sessiyanın açıldığı ictimai origin, tətbiq redaktor səhifəsində `Doc_ModifiedStatus` / `Action_Save_Resp` mesajlarını dinləyir, T-465),
`GET contents` GetFile, `POST contents` + `X-WOPI-Override: PUT` PutFile (`X-COOL-WOPI-IsModifiedByUser: false` olan saxlama versiya yaratmır). Hər çağırış sessiyanın
`access_token`-ini tələb edir və yalnız öz faylını açır (başqa halda `401`); Lock və qalanları `501`.

### `GET /api/files/{id}/versions`

→ `[ { "number", "extension", "sizeBytes", "createdAt", "note", "isCurrent" } ]`, yenisi əvvəldə.

### `GET /api/files/{id}/versions/{n}/content`

Bir versiyanın məzmunu, deşifrə olunmuş.

### `PUT /api/files/{id}/auto-delete`

`{ "rule": "Never" | "AfterPrint" | "AfterOneDay" | "AfterSevenDays" | "AfterThirtyDays" }`
→ fayl obyekti. Silinmə `FileAutoDeleteJob`-dadır (T-147): `AfterPrint` — bu faylla sifariş kioskda çap olunan kimi,
amma faylın açıq sifarişi və ya aktiv planlanmış çapı varsa sonuncudan sonra; `After…Days` — yükləmədən N gün sonra
(hər 5 dəqiqə). Bütün obyektlər bütün provayderlərdən silinir, istifadəçiyə `FileAutoDeleted` bildirişi gedir.

### `DELETE /api/files/{id}`

→ `204`. Obyektlər **bütün** provayderlərdən silinir (mirror və migrasiya
nüsxələri daxil).


Bu faylla verilmiş sifariş hələ bitməyibsə → `409 files.inUseByOrder` (sifariş qiymətləndirildiyi PDF-i çap edir).

### Skan və səhifə tərtibatı (Addım 6, plan 2.11)

Tərtibat JSON-u (`NeoPrint.Layout`, backend və kiosk eyni renderer):

```json
{ "version": 1, "paper": "A4", "orientation": "Portrait", "marginMm": 10,
  "pages": [ { "elements": [
    { "image": "front.jpg", "xMm": 62.2, "yMm": 89.52, "widthMm": 85.6, "heightMm": 53.98, "rotationDeg": 0 } ] } ] }
```

- `paper`: `A4` / `A3` / `A5`; `orientation`: `Portrait` / `Landscape`; ölçülər mm,
  kağızın sol yuxarı küncündən; `rotationDeg` qutunun mərkəzi ətrafında saat əqrəbi ilə.
  Şəkil qutusunun ölçüsü onun **çap ölçüsüdür** (real ölçü, 100%).
- Limitlər: 1–50 səhifə, səhifədə 1–40 şəkil, ən çox 50 müxtəlif şəkil, kənar
  0–50 mm, şəkil tərəfi 1–1000 mm, şəklin mərkəzi kağızın üzərində olmalıdır,
  JSON ≤ 512 KB. Pozulma → `400 layout.*` (izahlı mesajla).
- Şəkillər 300 DPI-dan yüksək saxlanılmır (yerləşdirildiyi ən böyük ölçüyə görə
  kiçildilir), EXIF oriyentasiyasına görə düzəldilir; 100 MP-dən böyük şəkil `400`.

#### `POST /api/files/scan`

Skan — bitmiş PDF kimi saxlanılır, **sonra redaktə olunmur** (`editLocked`),
şəkillər saxlanılmır (DECISIONS 2026-10-05). `multipart/form-data`:

| Sahə | Məna |
|---|---|
| `images` | Səhifə şəkilləri (JPEG/PNG…, imza ilə yoxlanılır), hər hissənin fayl adı `layout`-dakı `image` adıdır. Ən çox 50 |
| `layout` | Tərtibat JSON-u (skan sessiyasının son addımındakı yerləşdirmə) |
| `documentType` | `IdCard`, `Id2`, `Passport`, `Photo3x4`, `Photo10x15`, `A6`, `A5`, `A4` və ya `Custom` |
| `physicalWidthMm`, `physicalHeightMm` | Yalnız `Custom` üçün, 1–1000 |
| `isSensitive` | `IdCard` / `Id2` / `Passport` üçün göndərilməsə də `true` olur |
| `fileName` | Göstərilən ad — başlıqdır, fayl yolu deyil: `/` və `\` " - " ilə əvəz olunur, sondakı `.pdf` təkrarlanmır, başqa nöqtələr qalır ("Dr. Əliyev arayış" → `Dr. Əliyev arayış.pdf`); boşdursa `scan-<tarix>.pdf`. `POST files/layout`-da da belədir (T-197) |

→ `201` + fayl obyekti (`source` = `Scan`, `extension` = `pdf`). Şərt: istifadəçi
`ScanNotice`-in **cari versiyasını** qəbul edib (`GET /api/consents/pending?scan=true`
→ `POST /api/consents`), əks halda `400 scan.noticeRequired`. Saxlanılmış skan başqa
tərtibata mənbə ola bilməz (`400 files.layout.scanNotSource`).

#### `POST /api/files/layout`

`{ "layout": { ... }, "fileName": "Fotolar" }` → `201` + fayl obyekti (`source` =
`Layout`, `hasLayout` = `true`). Şəkil adları:

- `file:{id}` — şəkil faylının cari məzmunu (şəkil deyilsə 1-ci səhifə);
- `file:{id}:{n}` — istənilən faylın PDF-inin `n`-ci səhifəsi, şəkil kimi (A4 eni 300 DPI).

Tərtibat hər şəklin **öz şifrəli nüsxəsini** saxlayır (`asset:{key}` adı ilə):
mənbə fayl silinsə də yenidən açılır. Mənbələrdən biri həssasdırsa tərtibat da
həssasdır (avtomatik silinmə default `AfterPrint`). Başqasının faylı `404`.

#### `POST /api/files/layout/upload` (T-473)

Şəkillər tərtibatla **bir sorğuda** göndərilir: təzə çəkilmiş fotolar ayrıca
fayl kimi heç vaxt saxlanılmır, siyahıda yalnız tərtibat görünür.
`multipart/form-data`, ən çox 200 MB:

| Sahə | Məna |
|---|---|
| `images` | şəkillər (ən çox 50), hər biri öz fayl adı ilə; növü baytlarından yoxlanır |
| `layout` | tərtibat JSON-u mətn kimi. Göndərilən şəkil `upload:{fayl adı}` adlanır; `file:…` adları da `POST files/layout`-dakı kimi işləyir |
| `fileName` | göstərilən ad (`POST files/scan`-dakı qayda) |

→ `201` + fayl obyekti (`source` = `Layout`). Tərtibat yalnız adını çəkdiyi
şəkillərin nüsxəsini saxlayır. Göndərilməmiş `upload:` adı
`400 files.layout.imageRef`, şəkil olmayan fayl `400 files.layout.notAPicture`,
50-dən çox şəkil `400 files.layout.tooManyPictures`, təkrarlanan və ya boş ad
`400 files.layout.pictureName`.

**Şəklin istiqaməti (T-473):** telefonun EXIF-də yazdığı fırlatma həm
çevirmədə (şəkil faylının PDF-i və önizləməsi), həm şəkil redaktəsində, həm
tərtibatda nəzərə alınır. Şəkil hər yerdə eyni tərəfə baxır.

#### `GET /api/files/{id}/layout`

→ `{ "fileId", "layout": { ...şəkillər "asset:{key}" adı ilə... }, "assets": [ { "name", "mediaType", "sizeBytes" } ] }`.
Tərtibat faylı deyilsə `400 files.layout.notLayout`.

#### `GET /api/files/{id}/layout/assets/{key}`

Tərtibatın şəkli, deşifrə olunmuş (`Cache-Control: private`), redaktorda çəkmək üçün.

#### `PUT /api/files/{id}/layout`

`{ "layout": { ... } }` — dəyişmiş tərtibat **yeni versiya** kimi saxlanılır
(`files.note.layoutEdited`), fayl `Pending` olur və yenidən çevrilir. Mövcud
şəkillər `asset:{key}`, yeniləri `file:…` adı ilə. İstifadə olunmayan şəkil
nüsxələri silinir. Açıq sifariş varsa `409 files.inUseByOrder`; həssaslıq heç
vaxt azalmır.

### `GET /api/files/formats`

Anonim. **Hazırda aktiv olan** uzantıların siyahısı (`Files.AllowedFormats`; admin-in
söndürdüyü format burada yoxdur) — mobil fayl seçicisi bununla filtrləyir.

### `GET /api/admin/files/formats` · `PUT /api/admin/files/formats`

`formats.manage` ("Fayl formatları" səhifəsi). GET →
`{ formats: [ { extension, mediaType, group, route, printerNative, enabled } ],
defaultMaxSizeMb, defaultMaxPages, userQuotaGb }`.
`group`: `Pdf` | `TextDocument` | `Spreadsheet` | `Presentation` | `Image` | `PageDescription`;
`route`: `None` | `LibreOffice` | `Ghostscript` | `Image`.

PUT `{ enabled: ["pdf", "docx", …], defaultMaxSizeMb, defaultMaxPages, userQuotaGb }`.
Kataloqda olmayan format (məs. `exe`) və boş siyahı `400` — format əlavə etmək
konvertor tələb edir, bu konfiqurasiya deyil. Söndürülmüş format upload-da
rədd olunur. Hər dəyişən ayar üçün ayrıca audit (`formats.update`).


---

## Storage idarəsi (`/api/admin/storage`)

Hamısı **`storage.manage`** icazəsi tələb edir (defolt olaraq yalnız
SuperAdmin-də var). Dəyişiklik edən hər əməliyyat `audit_logs`-a yazılır.

**Secret key heç vaxt serverdən çıxmır** — nə açıq, nə şifrəli. Access key yalnız
son 4 simvolu ilə göstərilir (`accessKeyHint: "••••test"`).

### Provayderlər

| Metod | Yol | Məna |
|---|---|---|
| `GET` | `providers` | Siyahı: ad, tip, endpoint, bucket-lər, rol (`Primary` / `Secondary` / `Inactive`), sağlamlıq, son yoxlama |
| `POST` | `providers/test` | Hələ saxlanmamış credential-ları yoxlayır (formadakı "Bağlantını yoxla"). Hər bucket-də yazma → oxuma → müqayisə → silmə |
| `POST` | `providers` | Əlavə edir. **Bağlantı testi keçməzsə saxlanmır** (`400`). Yeni provayder `Inactive` olur |
| `PUT` | `providers/{id}` | Redaktə. `secretKey` boşdursa saxlanılan qalır (forma onu heç vaxt almır). İstifadədəki provayder yeni parametrlərlə testdən keçməlidir |
| `POST` | `providers/{id}/test` | Saxlanmış provayderi yoxlayır və nəticəni qeyd edir |
| `POST` | `providers/{id}/set-primary` | Provayderi Primary edir (plan Bölmə 6). Əvvəlki Primary `Inactive` olur |
| `POST` | `providers/{id}/set-secondary` | Provayderi mirror-un Secondary-si edir. Əvvəlki Secondary `Inactive` olur |
| `PUT` | `providers/{id}/role` | `{ "role": "Primary" \| "Secondary" \| "Inactive" }` — yuxarıdakı iki qısa yolun ümumi forması; `Inactive` (söndürmə) yalnız bununla. Rolu tutan digər provayder əvvəlcə `Inactive` olur — heç vaxt iki Primary olmur. Primary birbaşa söndürülə bilməz; aktiv sinxronizasiya varsa rol dəyişmir |
| `DELETE` | `providers/{id}` | Provayderi silir → `204`. Yalnız `Inactive`, heç bir fayl ona istinad etmirsə və aktiv sinxronizasiya işində iştirak etmirsə (əks halda `400`). **İçindəki obyektlərə toxunmur** |

Provayder gövdəsi:

```json
{
  "name": "Scality RING",
  "type": "Scality",
  "endpoint": "https://s3.example.az",
  "region": "us-east-1",
  "useSsl": true,
  "accessKey": "…",
  "secretKey": "…",
  "buckets": { "files": "neoprint-files", "receipts": "neoprint-receipts", "temp": "neoprint-temp" }
}
```

`type`: `RustFS` | `Scality` | `MinIO` (böyük-kiçik hərf fərqi yoxdur). Tip yalnız sağlamlıq yoxlamasının readiness endpoint-ini seçir (RustFS `/health/ready`, MinIO `/minio/health/ready`, Scality — yalnız imzalı S3 yoxlaması); bütün oxuma və yazılar eyni S3 API ilə gedir.

### Sinxronizasiya

| Metod | Yol | Məna |
|---|---|---|
| `GET` | `sync-jobs` | Son 50 iş |
| `GET` | `sync-jobs/{id}` | Bir iş: status, obyekt və bayt sayğacları, checkpoint bucket-i, xəta səbəbi; mənbənin təmizlənməsi: `sourcePurgeAllowedFrom` (tamamlanma + `Storage.SourceRetentionDays`, yalnız tamamlanmış migrasiyada), `sourcePurgeRequestedAt`, `sourcePurgedAt`, `sourcePurgedObjects`, `sourceKeptObjects` |
| `POST` | `sync-jobs` | `{ "mode": "Migration" \| "Mirror", "targetId", "switchPrimaryOnComplete" }` — mənbə həmişə cari Primary-dir. **Eyni anda yalnız bir aktiv iş.** Mirror hədəfi dərhal `Secondary` olur |
| `POST` | `sync-jobs/{id}/pause` \| `resume` \| `cancel` | Dayandır / davam et / ləğv et |
| `POST` | `sync-jobs/{id}/retry-failed` | Uğursuz işi yenidən verification-a göndərir — hədəfdə çatışmayan **hər şey** (uğursuzlar dəqiq) köçürülür, yalnız sonra keçid olur |
| `GET` | `sync-jobs/{id}/failures` | Köçürülə bilməyən obyektlər (bucket, key, xəta, cəhd sayı, həll olunubmu) |
| `POST` | `sync-jobs/{id}/purge-source` | **Mənbəni təmizlə** (admin təsdiqi). Yalnız tamamlanmış migrasiya, `sourcePurgeAllowedFrom` keçibsə və mənbə `Inactive`-dirsə (əks halda `400` — nə vaxt mümkün olacağı mesajda). Fonda işləyir; obyekt mənbədən **yalnız** hədəfdə eyni açar və ölçü ilə varsa və heç bir fayl qeydi onu mənbədən oxumursa silinir, qalanlar saxlanılır və sayılır. Təkrar çağırış eyni təsdiqdir (idempotent); yarıda qalan təmizləmə davam etdirilir |
| `POST` | `rewrap` | KEK rotasiyasından sonra bütün obyektləri yeni açara keçirir (fonda, provayder × bucket üzrə) → `202` |

**Canlı progress:** `/hubs/admin` üzərindən `StorageSyncProgress` hadisəsi (iş
başına saniyədə ən çox 2 dəfə; status dəyişikliyi həmişə göndərilir):
`{ jobId, mode, status, totalObjects, copiedObjects, failedObjects, totalBytes, copiedBytes, failureReason, at }`.
İş `Completed` olanda eyni məzmunla əlavə olaraq `StorageSyncCompleted` göndərilir (provayder
siyahısını yeniləmək üçün — Primary dəyişmiş ola bilər). Hər dəqiqəlik health check-də status
dəyişən provayder üçün `StorageHealthChanged`: `{ providerId, name, role, status, message, at }`.

Migrasiya **restart-safe**-dir: hər obyektdən sonra checkpoint yazılır, worker
ölsə lease 2 dəqiqədə bitir və dəqiqəlik yoxlama işi checkpoint-dən davam
etdirir.

---

## Qiymət (`/api/pricing`, `/api/admin/pricing-profiles`, `/api/admin/pricing-campaigns`)

### `POST /api/pricing/quote`

İstənilən daxil olmuş çağıran (mobil, kiosk, panel).

```json
{
  "kioskId": "…",              // null → default profil
  "options": { "pageCount": 10, "copies": 1, "duplex": false, "color": false, "paper": "A4", "pagesPerSheet": 1 },
  "promoCode": null,           // qəbul olunur, Addım 4-dən tətbiq edilir
  "useBonus": false            // qəbul olunur, Addım 4-dən tətbiq edilir
}
```

→ `{ profileId, profileName, price: { pages, sides, sheets, copies, color, duplex, paper, pricePerSide, paperMultiplier, basePrice, discountPercent, volumeDiscount, promoDiscount, bonusPages, minimumApplied, finalPrice, currency, campaignPercent, campaignDiscount, campaignName } }` — `campaign*` kioskda işləyən kampaniyadır (T-436), yoxdursa `0` / `null`.

Formul (plan 2.3), yuvarlaqlaşdırma 2 onluq, half-to-even:

```
sides   = ceil(pageCount / pagesPerSheet) * copies
sheets  = duplex ? ceil(sides / 2) : sides
base    = sides * qiymət(rəng) * kağızƏmsalı
dərəcə(pillə) = qiymət pilləsi ? pillənin öz qiyməti(rəng) : qiymət(rəng) * (1 − faiz / 100)
WholeOrder: bütün üzlər çatılan ən böyük pillənin dərəcəsi ilə
Graduated : hər aralıq öz pilləsinin dərəcəsi ilə (ilk pilləyə qədər — əsas qiymət), toplanır
pilləli = yuxarıdakı * kağızƏmsalı
final   = max(MinOrder, pilləli − kampaniya faizi)
```

Pillə (T-436) ya faizdir (`discountPercent`), ya da — `bwPricePerSide` və `colorPricePerSide` ikisi də verilibsə — üzün öz qiymətidir. Profilin `tierMode`-u (`WholeOrder` | `Graduated`) pillələrin necə oxunduğunu deyir. `WholeOrder` + faiz pilləsi əvvəlki hesablamanı dəyişmədən saxlayır.

Hesablama `NeoPrint.Pricing`-dədir və **kiosk da eyni kodu işlədir** — ekranda
görünən qiymət tutulanla eynidir. Sifariş yaradılanda qiymət **snapshot** kimi
saxlanılır (dərəcələrin kopyası ilə); profil sonradan dəyişsə də snapshot
dəyişmir.

### Admin (`pricing.manage`)

| Metod | Yol | Məna |
|---|---|---|
| `GET` | `/api/admin/pricing-profiles` | Siyahı, hər profilə bağlı kiosk sayı ilə; default birinci |
| `GET` | `…/{id}` | Profil + bu profillə qiymətlənən kiosklar (default profil üçün öz profili olmayanlar da) |
| `POST` | `…` | Yarat. A4 əmsalı məcburi, qiymətlər mənfi ola bilməz, endirim 0–100 arası (sərhədlər daxil deyil), pillə üz sayları unikal. `volumeTiers[]`: `{ minSides, discountPercent, bwPricePerSide?, colorPricePerSide? }` (qiymət pilləsində iki qiymət də, `pricing.tierPricesRequired`); `tierMode`: `WholeOrder` (default) / `Graduated` |
| `PUT` | `…/{id}` | Redaktə. Əvvəlki dəyərlər `History`-yə yazılır, `revision` artır; iki admin eyni anda redaktə etsə ikincisi `409` alır |
| `DELETE` | `…/{id}` | Default profil və kioska bağlı profil silinmir (`400`, neçə kioska bağlı olduğu yazılır) |
| `POST` | `…/{id}/default` | Default et — həmişə tam olaraq bir default qalır |
| `POST` | `…/{id}/assign` | `{ "kioskIds": [...] }` — bir neçə kiosku eyni anda bu profilə bağla (plan Bölmə 6) |
| `POST` | `…/calculate` | Kalkulyator: `{ "profileId" }` və ya saxlanmamış `{ "draft": {...} }` + `options` → qiymət təfərrüatı |

Profil redaktə olunanda, default dəyişəndə və kiosk profilə bağlananda kiosklara `KioskConfigChanged` göndərilir — ekrandakı qiymət dərhal yenilənir (T-436).

### Kampaniyalar (`pricing.manage`, T-436)

Kod yazılmır: kampaniya işlədiyi müddətdə seçilmiş kiosklarda hər sifarişin qiymətini müəyyən edir; promokod bunun üstündən tətbiq olunur. Sifarişin snapshot-unda `campaignId` və `campaignName` saxlanılır.

| Metod | Yol | Məna |
|---|---|---|
| `GET` | `/api/admin/pricing-campaigns` | Siyahı: əvvəl işləyənlər, sonra gözləyənlər; hər birində `state` — `Running` / `Scheduled` / `Ended` / `Off` |
| `GET` | `…/{id}` | Bir kampaniya; yoxdursa `404 notFound.pricingCampaign` |
| `POST` | `…` | Yarat (`Idempotency-Key`) |
| `PUT` | `…/{id}` | Redaktə; `revision` ilə, eyni anda iki redaktədə ikincisi `409` |
| `DELETE` | `…/{id}` | Sil — kiosklar dərhal profilin qiymətinə qayıdır; bu kampaniya ilə verilmiş sifarişlər dəyişmir |

```json
{
  "name": "Noyabr",                 // müştəri görür; 1–80 simvol
  "kind": "Percent",                // Percent | Price
  "percent": 20,                    // Percent: 0 < x < 100
  "bwPricePerSide": null,           // Price: hər ikisi məcburi, ≥ 0
  "colorPricePerSide": null,
  "volumeTiers": [],                // Price: öz pillələri (profil formatında), boş ola bilər
  "tierMode": "WholeOrder",         // Price: pillələrin oxunuşu
  "startsAt": null,                 // null — indidən
  "endsAt": null,                   // null — müddətsiz; startsAt-dan sonra olmalıdır
  "kioskIds": [],                   // boş — bütün kiosklar; tanınmayan kiosk → 400
  "isActive": true
}
```

- **Bir kioskda eyni anda bir kampaniya:** kioska aid olan bütün kiosklara aid olanı üstələyir, sonra ən son başlayan, sonra ən yeni.
- **Faiz kampaniyası** profilin və pillələrinin hesabladığı məbləğdən çıxılır, minimum sifarişdən əvvəl. **Qiymət kampaniyası** profilin üz qiymətlərini və pillələrini əvəz edir; minimum sifariş və kağız əmsalları profildən qalır.
- Yaradılanda, dəyişəndə, silinəndə və başlanğıc / son vaxtı çatanda (hər dəqiqə `pricing-campaign-boundaries` işi) bütün kiosklara `KioskConfigChanged` gedir. Kiosk konfiqurasiyasının `prices` bloku kampaniyanı artıq daşıyır: `tiers[].bwPerSide/colorPerSide`, `tierMode`, `campaignPercent`, `campaignName`.
- Audit: `pricing.campaign.create` / `update` / `delete`.

---

## Çap sifarişləri (`/api/print-jobs`, Addım 3)

Kiosk token-i ilə. Hər endpoint yalnız token-dəki kioskun sifarişləri ilə işləyir; başqa kioskun sifarişi `404` qaytarır.

### `POST /api/print-jobs` (`Idempotency-Key` məcburi)

Flash-dan sifariş. Fayl kioskda qalır (şifrəli spool, Bölmə 7.5) — serverə yalnız ad, səhifə sayı və parametrlər gəlir.

```json
{
  "localFileName": "hesabat.pdf",
  "pageCount": 10,
  "options": { "copies": 1, "pageRange": "1-3,5", "color": false, "duplex": false,
               "paper": "A4", "orientation": "Auto", "pagesPerSheet": 1, "scaling": "Fit" },
  "dev": true
}
```

- Qiyməti server kioskun profilindən hesablayır və **snapshot** kimi saxlayır (`price`) — profil sonradan dəyişsə/silinsə də sifarişin qiyməti dəyişmir (T-047).
- Yoxlamalar: kiosk `Online` olmalıdır (`409 printJobs.kioskNotTakingOrders`); səhifə sayı kioskun limitindən çox deyil (`printJobs.tooManyPages`); printerin effektiv imkanları (`printJobs.colorUnavailable` / `duplexUnavailable` / `a3Unavailable`); parametrlər (nüsxə 1–50, kağız A4/A3, vərəqdə 1/2/4 səhifə, aralıq `1-3,5,8-10`); kağız: `Paper.BlockWhenInsufficient` açıqdırsa, lotokdakı vərəq − hələ çap olunmamış sifarişlərə ayrılan vərəq < lazım olan → `409 printJobs.notEnoughPaper`. Lotok tutumu təyin olunmayıbsa (0) yoxlama edilmir.
- `dev: true` — **yalnız Development**: ödəniş keçilir, sifariş dərhal `Queued` olur (`paymentSkipped: true`). Başqa mühitdə `400 printJobs.paymentSkipNotAllowed`. Bayraqsız sifariş `PendingPayment`-də gözləyir (ödəniş Addım 4-də).
- `201` + sifariş: `id`, `jobCode` (6 rəqəm), `status`, `price {total, currency, basePrice, volumeDiscount, discountPercent, minimumApplied, sides, sheets, profileId, profileName, takenAt}`, `requiredSheets` (fiziki vərəq), `queuePosition`.

### `GET /api/print-jobs/{id}`, `GET /api/print-jobs/by-code/{code}`

Sifariş; kod ilə axtarış ləğv ekranı üçündür (Bölmə 7.3, ekran 11).

### `POST /api/print-jobs/{id}/cancel` (`Idempotency-Key`)

`Draft`, `PendingPayment`, `Queued`, `Interrupted` → `Cancelled`. Çap olunan sifariş ləğv olunmur (`409 printJobs.cancelWhilePrinting`). Ödənilmiş sifarişin geri qaytarılması Addım 4-dədir.

### `POST /api/print-jobs/{id}/status`

Kiosk çapın gedişini bildirir: `{ "status": "Printing" | "Completed" | "Interrupted", "printedSides": 8, "printedSheets": 4, "errorCode": "printer.outOfPaper" }`. Eyni hesabat təkrar gəlsə heç nə dəyişmir (idempotent). Printer sifarişdən çox vərəq bildirsə sayğac sifarişin həddinə qədər azalır. Tanınmayan `errorCode` → `printer.error`. Xəta kodları: `printer.offline`, `printer.outOfPaper`, `printer.paperJam`, `printer.notSelected`, `printer.notFound`, `printer.spoolFailed`, `printer.fileMissing`, `printer.restarted`, `printer.error`.

İstəyə bağlı `attempt` — hesabatın aid olduğu çap cəhdi, `print_attempts`-ə yazılır (plan 2.5; "çap olubmu?" sualının sübutu): `{ "number": 1, "printer", "spoolerJobId", "startedAt", "finishedAt", "counterBefore", "counterAfter", "counterUnit": "sheets" | "impressions", "recovered" }`. `spoolerJobId` — CUPS request id və ya Windows sənəd adı; `counterBefore`/`counterAfter` — printerin SNMP sayğacı (şəbəkə printeri deyilsə `null`); `recovered: true` — nəticə kiosk restart-dan sonra spooler və sayğacla müəyyən edilib. Bir iş + nömrə = bir sətir: təkrar hesabat sətri yeniləyir. Yanlış məlumat → `400 printJobs.attemptInvalid`. Cəhd job-un statusu dəyişməsə də (məs. job artıq ləğv olunub) yazılır.

### `GET /api/print-jobs/my` (User token)

Tətbiqdə "Sifarişlərim": hesabın sifarişləri, ən yenisi əvvəl, `?page=&pageSize=` ilə səhifə-səhifə (parametrsiz — son 100; "Müştəri siyahılarının səhifələnməsi") —
`[{ id, jobCode, status, kioskId, kioskCode, kioskName, fileName, pages, copies, color, paper, amount, currency, printedSides, reason, paymentId, createdAt, finishedAt, scheduledAt, canCancel, kioskStopped, fileId, duplex, pageRange, pagesPerSheet, held }]`. `held` (T-427) — tətbiqlə əvvəlcədən ödənilib və sahibinin QR-ını kioskda gözləyir (`Paid`, "Kiosk üçün hazırla"): printerə getməyib, `canCancel: true` — `POST my/{id}/cancel` ilə ləğv olunur, pul balansa qayıdır (planlı çap `/api/schedules`-dən ləğv olunur).
Tətbiqlə ödənilən kiosk sifarişi ödəniş anında hesaba bağlanır və burada görünür; bank QR ilə ödənilən anonim sifariş görünmür. `amount` — kioskda göstərilən qiymət (promokod daxil); faktiki tutulan məbləğ qəbzdədir. `reason` — dayanma və ya ləğv səbəbi oxuyanın dilində.

Hər sətirdə həm də: `canCancel` — sahibi indi ləğv edə bilər (`Queued` və ya `Interrupted`);
`kioskStopped` — sifarişin kioskunda printer hazırda işləmir (plan 9.6): tətbiq "gözlə və ya ləğv et"
seçimini göstərir. `fileId` (T-378) — sifarişin hesabdakı faylı ("Yenidən çap et"); flash sifarişində `null`.
`duplex`, `pageRange`, `pagesPerSheet` (T-408) — `copies`, `color`, `paper` ilə birlikdə "Yenidən çap et"in başladığı seçimlər.
`printedSides` tətbiqdə "5 / 12 səhifə" kimi göstərilir (səhifə × nüsxə).

### `POST /api/print-jobs/my/{id}/cancel` (User token)

Sahibi öz sifarişini ləğv edir (plan 6; 9.6 A.5) → `204`. Yalnız gözləyən sifariş: `Queued` və ya
`Interrupted`. Ödənilən məbləğ plan 2.5 qaydası ilə qayıdır (`PrintJobCancelled` → refund modulu; tətbiqlə
ödənilən — balansa). Təkrar çağırış heç nə dəyişmir (`204`). `Printing` → `409 printJobs.cancelWhilePrinting`;
bitmiş və ya `Suspected` → `409 printJobs.cancelNotWaiting`; başqasının sifarişi → `404`.

### `POST /api/incidents` (Kiosk token)

Kiosk backend-in özü görə bilmədiyini bildirir (plan 6, "Incidents"): `{ "type" }` → `204`.

| `type` | Nə olur |
|---|---|
| `PrinterOffline`, `PaperOut`, `PaperJam`, `SelectedPrinterMissing` | Printer nasazlığı **dərhal** elan olunur (heartbeat-in gözləməsi olmadan): kiosk `Paused`, incident (Critical), plan 9.6 A |
| `AppCrash` | Tətbiq çökdü və yenidən qalxdı: incident (High). Kiosk işləyir |

Başqa hər növ (`RefundFailed`, `DiskLow`, `Other`, …) → `400 incidents.typeNotReportable`: onlar
backend-in öz nəticələridir. Kiosk etibarsız cihazdır — yalnız növ göndərir, mətni saxlanılmır; kiosk və növ
üzrə eyni anda bir açıq incident ola bilər, ona görə nə qədər çağırsa da siyahını doldura bilmir.

### `GET /api/print-jobs/{id}/file` (Kiosk token)

Tətbiqdən verilmiş sifarişin (`MobileSession`) çap PDF-i, deşifrə olunmuş (plan 7.4): kiosk onu şifrəli
spool-a yazıb oradan çap edir. Yalnız sifarişin kioskuna və yalnız ödənildikdən sonra, bitməmiş halda
(`Paid`, `Queued`, `Printing`); əks halda `409 printJobs.fileNotPrintable`. Başqa kioskun sifarişi,
fləş sifarişi və ya faylsız sifariş → `404`. Bayt-bayt sifarişin qiymətləndirildiyi PDF-dir.

### `GET /api/print-jobs/{id}/refunds` (Kiosk token)

Kiosk ekranındakı refund kartı üçün: `[{ id, amount, currency, status, destination ("Card" | "Wallet" | "Voucher"), statusUrl, voucherCode? }]`. `statusUrl` — ictimai status səhifəsinin ünvanı (`{Public.SiteUrl}/refund/{refundId}`), kiosk onu QR kimi göstərir. Yalnız həmin kioskun sifarişi; başqa kioskun sifarişi → `404`.

### `POST /api/print-jobs/{id}/flash-upload` (Kiosk token, `multipart/form-data`, sahə `file`)

Fləşkadan gələn və **NeoPrint tətbiqi ilə ödənilən** sifarişin faylı müştərinin hesabına keçir (Bölmə 9.2, addım 5): `{ jobId, fileId, alreadyKept }`. Sifariş fləşkadan deyilsə və ya arxasında hesab yoxdursa → `409 printJobs.flashUploadNotForThis`; başqa kioskun sifarişi → `404`. Sifarişin artıq faylı varsa təkrar göndəriş onu qaytarır (`alreadyKept: true`, idempotent). Maksimum 200 MB. Kiosk faylı şifrəli spool-da saxlayır və şəbəkə yoxdursa sonra yenidən göndərir.

### `GET /api/kiosks/me/queue`

Növbə sırası ilə (`Queued` + `Printing`): `[{ jobId, jobCode, position, status, pages, copies, userInitial?, fileName?, queuedAt }]`. Qonaq sifarişində `userInitial` yoxdur.

Növbə Redis sorted set-dədir (`queue:{kioskId}`, bal = növbəyə düşmə vaxtı); həqiqət mənbəyi MongoDB-dir. Redis cavab verməsə oxuma MongoDB-dən gedir, boş set MongoDB ilə yoxlanıb bərpa olunur, `print-queue-reconciliation` Hangfire işi hər dəqiqə bütün növbələri MongoDB-dən yenidən qurur.

### `GET /api/kiosks/me/sessions` (T-170)

Bu kioska indi qoşulan telefonlar: `[{ sessionId, expiresAt }]` (bitmə vaxtına görə). **Kimin olduğu yoxdur** — ekran ictimai yerdədir. Kiosk açılanda və hub-a yenidən qoşulanda soruşur və başlıqdakı "N telefon qoşulub" nişanını bundan qurur (hub-ın `SessionOpened` / `SessionClosed` mesajları qaçırılmış ola bilər). Mənbə Redis-dəki `sessions:info`-dur; bağlanan və vaxtı keçən sessiya orada qalmır. İstifadəçi token-i ilə — `403`.

### Printerlər və əmrlər (Bölmə 7.7, 7.8)

Kiosk (kiosk token):

- `PUT /api/kiosks/me/printers` — `{ printers: [{ name, driverName, isOnline, color, duplex, a3 }] }`: işə düşəndə, siyahı dəyişəndə və `RefreshPrinters` əmri gələndə. Siyahı dəyişibsə panelə `KioskPrintersUpdated`.
- `GET /api/kiosks/me/commands` — cavablanmamış əmrlər (kiosk offline olanda göndərilənlər). 24 saatdan köhnə əmr `Expired` olur və icra edilmir.
- `POST /api/kiosks/me/commands/{id}/ack` — "aldım, icra edəcəyəm" (`Sent → Acknowledged`); `RestartApp` və `Reboot` üçün: nəticəni yenidən qalxan tətbiq göndərir. Təkrar çağırış heç nə dəyişmir; başqa kioskun əmri — `404`. `/hubs/admin` `CommandResult` ilə panelə bildirilir.
- `POST /api/kiosks/me/commands/{id}/result` — `{ succeeded, messageKey, sheetsUsed }`; təkrar cavab heç nə dəyişmir. Uğurlu `TestPrint`: `NotConfigured` kiosk → `Online`; istifadə olunan vərəq A4 sayğacından çıxılır.
- `GET /api/kiosks/me/config` indi `prices` (profil adı, ağ-qara/rəngli üz qiyməti, kağız əmsalları, minimum sifariş, pillələr — seçim ekranında canlı qiymət üçün; sifarişin əsl qiymətini server hesablayır), `allowedFormats` (boşdursa bütün kataloq), `paperBlockWhenInsufficient`, `idleResetSeconds` da qaytarır.

Admin:

| Endpoint | İcazə | |
|---|---|---|
| `GET /api/admin/kiosks/{id}/printers` | `printers.view` | Aşkarlanan printerlər, seçilən, aşkarlanan / override / effektiv imkanlar |
| `PUT /api/admin/kiosks/{id}/printer` | `printers.select` | `{ name }` — yalnız kioskun bildirdiyi printer; override-lar sıfırlanır; kioska `PrinterConfigChanged` |
| `PUT /api/admin/kiosks/{id}/capabilities` | `printers.capabilities.manage` | `{ color?, duplex?, a3? }` — yalnız söndürmək olar (`false`); printerin olmayan imkanını yandırmaq `400 printers.cannotEnable` |
| `POST /api/admin/kiosks/{id}/printers/refresh` | `printers.refresh` | `RefreshPrinters` əmri |
| `POST /api/admin/kiosks/{id}/test-print` | `printers.testprint` | `TestPrint` əmri; printer seçilməyibsə `409 printer.notSelected`; nəticə `/hubs/admin` `CommandResult` |
| `GET /api/admin/kiosks/{id}/sessions` | `kiosks.view` (kiosk əhatəsi) | Kioskda açıq telefon sessiyaları (T-362): `[{ id, userId, userPublicId, openedAt, expiresAt }]` — müştərinin adı, telefonu, emaili qaytarılmır |
| `POST /api/admin/kiosks/{id}/sessions/{sessionId}/close` | `kiosks.commands.pause` (kiosk əhatəsi) | `{ reason }` məcburi (3+ simvol, audit `kiosks.session.close`). Kiosk və tətbiq `SessionClosed { reason: "ClosedByStaff" }` alır; tətbiq bildiriş göstərir. Başqa kioskun sessiyası və artıq bitmiş sessiya — `404`; `204` |
| `POST /api/admin/kiosks/{id}/pause` | `kiosks.commands.pause` | `Pause`: kiosk **dərhal** `Maintenance` olur və yeni sifariş rədd edilir (kiosk offline olsa da); növbə çap olunur, ekranda "Texniki xidmət". Heartbeat və safe mode-dan çıxış fasiləni götürmür |
| `POST /api/admin/kiosks/{id}/resume` | `kiosks.commands.pause` | `Resume`: `Maintenance → Online` (printer seçilməyibsə `NotConfigured`) |
| `POST /api/admin/kiosks/{id}/restart-app` | `kiosks.commands.restart` | `RestartApp`: kiosk təsdiqləyir (`Acknowledged`), cari çap bitəndə tətbiq yenidən başlayır və özü `Succeeded` yazır |
| `POST /api/admin/kiosks/{id}/reboot` | `kiosks.commands.reboot` | `Reboot`: eyni qayda ilə kompüter yenidən yüklənir; kompüter yüklənməyibsə `Failed` — "tətbiq yenidən başladı, amma kompüter yenidən yüklənmədi" |
| `GET /api/admin/kiosks/{id}/commands` | `kiosks.view` | Son 20 əmr |

Dörd əmrin hamısı `200` + əmrin özünü qaytarır (`{ id, kioskId, type, status, result, createdAt, completedAt }`),
audit log-a `kiosks.command.<Növ>` yazılır. **Təkrar göndərmə təkrar əmr yaratmır:** eyni növdən hələ açıq
(`Sent` / `Acknowledged`) əmr varsa o qaytarılır. Kioska cihaz bağlı deyilsə `409 kioskCommands.noDevice`.
`status`: `Sent`, `Acknowledged`, `Succeeded`, `Failed`, `Expired`.

**Audit (`audit_logs`, T-233).** Hər uzaqdan əmr — `RefreshPrinters` və `TestPrint` də — iki cür sətir yazır;
hamısında `EntityType = Kiosk`, `EntityId` = kiosk, `AdminUserId` = əmri göndərən administrator:

| `Action` | Kim yazır (`ActorType`) | `Ip` | `Before` / `After` |
|---|---|---|---|
| `kiosks.command.<Növ>` | `Admin` — hər göndərişdə, təkrar göndərişdə də (`Reason = kioskCommands.reason.alreadyOpen`) | Administratorun ünvanı | `After` = əmrin `id`-si |
| `kiosks.command.<Növ>.Acknowledged` | `Kiosk` | Kioskun ünvanı | `Before` = əmrin `id`-si |
| `kiosks.command.<Növ>.Succeeded` / `.Failed` | `Kiosk` | Kioskun ünvanı | `Before` = əmrin `id`-si, `After` = nəticənin mesaj açarı (məs. `kioskCommands.rebooted`) |
| `kiosks.command.<Növ>.Expired` | `System` | — | `Before` = əmrin `id`-si |

Nəticə açarla yazılır, mətnlə yox — jurnal hər dildə oxunur.
| `GET /api/admin/kiosks/{id}/supplies?limit=50` | `supplies.view` | "Sərf" tabı: `paper` (ölçü üzrə `capacity`, `current`, `lastRefillAt`, `counted` — `false`: sayğac hələ təyin edilməyib, T-258) + `events[]` (`resource` `PaperA4`/`PaperA3`, `type` `JobPrinted`/`TestPrint`/`Refill`/`Recount`, `delta`, `before`, `after`, `jobId`, `by`, `at`), ən yenilər əvvəl |
| `POST /api/admin/kiosks/{id}/paper/refill` | `paper.refill` | `Idempotency-Key`. `{ "paper": "A4", "mode": "Add" \| "Full" \| "Exact", "sheets": 200 }` — əlavə edilən vərəq / tutuma qədər (sheets nəzərə alınmır) / sayılmış dəqiq say. Tutumdan çox → `409 kiosks.paperRefillInvalid`; lotok tutumu 0 → `409 kiosks.paperNoTray`. `supply_events` + audit (`paper.refill`); kioska `KioskConfigChanged`. Cavab: "Sərf" tabının özü |

Kağız sayğacı (plan 2.15): job `Completed` və ya `Interrupted` olanda onun `printedSheets`-i (sifarişin `requiredSheets`-i ilə məhdud) kioskun həmin kağız ölçüsü sayğacından çıxılır — status hesabatı ilə **eyni tranzaksiyada**, bir dəfə (təkrar hesabat heç nə dəyişmir). Test səhifəsi də A4-dən çıxılır (`TestPrint`). Sayğac 0-dan aşağı düşmür.

### Admin (`/api/admin`)

| Endpoint | İcazə | |
|---|---|---|
| `GET /api/admin/print-jobs?kioskId=&status=Queued,Printing&from=&to=&code=&page=&pageSize=&sort=` | `jobs.view` | Ən yenilər əvvəl; yalnız hesabın kiosk əhatəsi. `sort` (T-424): `createdAt`, `finishedAt`, `total`, `code` — artan, önündə `-` ilə azalan; tanınmayan sütun → `400 common.sortInvalid` |
| `GET /api/admin/print-jobs/{id}` | `jobs.view` | Sifariş + `history[]` (`from`, `to`, `actorType`, `reason`, `at`) + `attempts[]` (`number`, `printer`, `spoolerJobId`, `startedAt`, `finishedAt`, `counterBefore`, `counterAfter`, `counterUnit`, `reportedSides`, `reportedSheets`, `status`, `error` — oxuyanın dilində, `recovered`) |
| `POST /api/admin/print-jobs/{id}/cancel` | `jobs.cancel` | `Idempotency-Key`; `{ "reason" }` **məcburidir** (boş → `400 printJobs.cancelReasonRequired`, sifariş toxunulmur); `audit_logs`-a `printJobs.cancel` (əvvəlki → sonrakı status, səbəb, IP) — artıq ləğv edilmiş sifarişə təkrar sorğu ikinci audit yazmır (T-165) |
| `GET /api/admin/kiosks/{kioskId}/queue` | `jobs.view` | Kioskun canlı növbəsi |

## Ödənişlər (`/api/payments`, Addım 4)

Kioskda ödənişin gedişi (plan Bölmə 9.1): kiosk job-u yaradır (`PendingPayment`)
→ intent açır → müştəri ödəyir → bank imzalı callback göndərir → job `Paid` →
`Queued`, kioska SignalR `PaymentConfirmed`. Məbləğ job-un qiymət
snapshot-undan götürülür, sonradan yenidən hesablanmır.

### `POST /api/payments/intents` (Kiosk token, `Idempotency-Key` məcburi)

`{ "jobId": "…", "method": "BankQr" | "MobileApp" }` → `200`:

```json
{ "id": "…", "jobId": "…", "jobCode": "565946", "method": "BankQr", "status": "Pending",
  "amount": 0.20, "currency": "AZN", "qrContent": "MOCKBANK:…", "expiresAt": "…", "secondsLeft": 300 }
```

- `secondsLeft` serverin saatı ilədir, kiosk geri sayımı bundan başlayır; müddət
  `Payment.TimeoutMinutes`-dir (paneldə dəyişəndə növbəti intent yeni dəyərlə açılır).
- Eyni job və metod üçün hələ ödənilə bilən intent varsa **eyni** intent qaytarılır —
  iki ödənilə bilən QR heç vaxt olmur. Metod dəyişəndə əvvəlki QR bankda bağlanır; müştəri
  onu artıq ödəyibsə həmin ödəniş qəbul olunur və qaytarılır (ikinci ödəniş açılmır).
- `MobileApp` → `qrContent` = `neoprint://pay/{id}`.
- Bank cavab vermirsə `503` (`code: payments.providerUnavailable`) — heç nə tutulmayıb, job ödəniş gözləməyə davam edir.
- Job ödəniş gözləmirsə `409` (`payments.jobNotAwaitingPayment`).
- Ödənilmiş, vaxtı keçmiş və ya rədd olunmuş ödənişdə `qrContent` qaytarılmır.

### `GET /api/payments/{id}` (Kiosk token)

Yuxarıdakı cavab; kiosk `PaymentConfirmed` gəlmədikdə bununla yoxlayır (polling).

### `POST /api/payments/callback/{provider}` (anonim, imzalı)

Provayderin webhook-u. İmza gövdənin **dəqiq baytları** üzərindədir (mock bank:
`X-MockBank-Signature` = HMAC-SHA256, açar `NEOPRINT_BANK_CALLBACK_SECRET`).
İmza yanlışdırsa `401`, tanınmayan provayder `404`. Eyni hadisə (`provider_events`
unikal indeksi) ikinci dəfə gələndə `200 { "outcome": "Duplicate" }` — heç nə dəyişmir.
Bankın bildirdiyi məbləğ ödənişlə üst-üstə düşmürsə tətbiq edilmir (Critical log).

### Fon işləri

| İş | Tezlik | Nə edir |
|---|---|---|
| `PaymentExpirationJob` | 1 dəq | Vaxtı keçmiş intent-i bankda bağlayır (bank "ödənilib" deyirsə ödəniş qəbul olunur), sonra `Expired`; job-un başqa açıq intent-i yoxdursa job da `Expired`. Intent açılmadan qalmış job-lar da `Payment.TimeoutMinutes` sonra `Expired` |
| `PaymentReconciliationJob` | 5 dəq | `Payment.ReconcileAfterMinutes`-dən köhnə, cavabı gəlməmiş (`Pending` / `Expired`) ödənişlərin statusunu bankdan soruşur — itmiş və ya gec callback |

Bank pulu job artıq ödənilə bilməyəndə (vaxtı keçib, ləğv olunub, başqa ödənişlə
ödənilib) təsdiqləsə ödəniş `Succeeded` yazılır və eyni tranzaksiyada qaytarma
tələb olunur (`RefundRequested`, səbəb `LatePayment` / `DuplicatePayment`).

### Tətbiqlə ödəniş (`User` token)

| Endpoint | Nə edir |
|---|---|
| `GET /api/payments/{id}/app` | Kioskdakı `neoprint://pay/{id}` QR-ı skan edəndən sonra təsdiq ekranı: məbləğ, kiosk, sifariş (səhifə, nüsxə, rəng, kağız), balans, bonus səhifələr və bu sifarişdə istifadə oluna bilən bonus (`bonusPagesUsable`, `bonusValue`). Bank QR-ı və başqasının götürdüyü ödəniş `404` |
| `POST /api/payments/{id}/pay-with-app` (`Idempotency-Key`) | `{ "source": "Wallet" \| "Card", "useBonus": true, "expectedAmount"?: 0.15, "promoCode"?: "YAZ10" }` — `promoCode` yalnız kioskda kod verilməyibsə nəzərə alınır (sifarişdə bir kod), uyğun deyilsə `400` (`errors.promoCode`) və heç nə tutulmur; əvvəl bonus səhifələr (1 səhifə = sifarişin bir üzünün qiyməti, ən çox `Referral.MaxBonusPagesPerJob`), qalanı balansdan və ya kartdan. Job, qəbz və flaş faylı istifadəçinin hesabına bağlanır |

Qaydalar: balans və bonus hissəsi kart çıxılmazdan **əvvəl** ledger-də ayrılır
(`payment:{id}:{cəhd}`); kart rədd etsə geri qaytarılır (`release:{id}:{cəhd}`) və
ödəniş açıq qalır — istifadəçi balansla yenidən cəhd edə bilər. Kartın cavabı itibsə
(`503`, `payments.outcomeUnknown` — "yenidən ödəməyin") ayrılan məbləğ uzlaşdırma
kartın öz statusunu öyrənənə qədər saxlanılır. Balans çatmırsa `409 wallet.insufficient`,
heç nə ayrılmır. Eyni ödəniş paralel iki dəfə göndərilsə pul bir dəfə çıxılır.

## Qaytarmalar (refund)

Qaytarma qərarı (`RefundRequested`) ödənişin **hər hissəsi üçün ayrıca** refund yaradır
(kart/bank → `OriginalMethod` və ya `Wallet`, balans → yalnız `Wallet`, bonus → yalnız
`Bonus`). Üç qoruyucu ikiqat qaytarmanı qeyri-mümkün edir: refund-un unikal `DedupKey`-i
(eyni qərar bir refund), hər hissə üzrə cəm (bir ödənişin refund-ları heç vaxt onu keçmir,
`Payment.ApplyRefund` də yoxlayır) və provayderə göndərilən açar (refund-un id-si — təkrar
sorğu ilk nəticəni qaytarır).

| Nə | Necə işləyir |
|---|---|
| A ssenarisi (printer xətası, kiosk əlaqədədir) | Kiosk `Interrupted` bildirəndə, ödəniş anonim **bank QR**-dırsa: çap olunmayan hissə sübutla hesablanır, job `Cancelled`, məbləğ avtomatik karta qaytarılır. Qeydiyyatlı istifadəçi üçün avtomatik refund yoxdur (təklif) |
| Sübut ardıcıllığı | Printer sayğacı (`print_attempts` əvvəl/sonra) → spooler ("tamamlandı") → kiosk jurnalı (`PrintedSides`) → heç biri yoxdursa **tam məbləğ**. Mənbələr ziddiyyətlidirsə **ən az çap olunmuş** saya inanılır (müştərinin xeyrinə). Seçilən mənbə və bütün dəyərlər refund-da (`evidence`) saxlanır |
| Job ləğvi | Kiosk (kodla), admin və ya sistem ləğv edəndə açıq intent-lər bankda bağlanır; ödənilmiş məbləğ qaytarılır (anonim — karta, qeydiyyatlı — balansa) |
| Provayder uğursuzluğu | `Refund.ProviderMaxAttempts` cəhd, aralarında 1, 2, 4… dəqiqə; sonra refund `Failed`, ödəniş `RefundFailed`, incident (`RefundFailed`, High), admin qərar verir |
| Voucher | Yalnız anonim müştərinin bank refund-u alınmayanda admin seçir: `RF-XXXX-XXXX`, `Refund.VoucherValidDays` gün; `POST /api/wallet/vouchers/redeem` ilə bir dəfə balansa köçür |

### İctimai status

`GET /api/refunds/{id}/public` (anonim) — kiosk ekranındakı / qəbzdəki QR bu səhifəni açır:
`{ status, amount, currency, destination ("Card" | "Wallet" | "Voucher"), createdAt, completedAt, voucherCode? }`. Şəxsi məlumat yoxdur.

`GET /refund/{id}?lang=az|en|ru` (anonim, API tərəfindən verilən HTML səhifə) — QR-in açdığı səhifənin özü: məbləğ, hara qaytarıldığı, status və izah, dil keçidləri və "Problem barədə bildir" forması. Forma `POST /api/refunds/{id}/claim` göndərir (`Idempotency-Key`, `{ text, contact? }`, rate limit `RateLimit.SupportClaimPerHour`) — refund-a bağlı müştəri müraciəti açılır. Səhifənin ünvanının əsası `Public.SiteUrl` tənzimləməsidir (default `https://neoprint.az`).

### Admin

| Endpoint | İcazə | Nə edir |
|---|---|---|
| `GET /api/admin/payments/{id}/refund-options` | `payments.refund` | Qaytarıla bilən: cəm, kart/bank, balans, bonus; kart hissəsinin mümkün istiqamətləri; job ləğv oluna bilərmi |
| `POST /api/admin/payments/{id}/refund` (`Idempotency-Key`) | `payments.refund` | `{ amount?, destination?, reason, cancelJob }` — səbəb məcburi (`400`), qalan məbləğdən çox olmaz (`409`); refund-lar eyni tranzaksiyada yaranır və dərhal icra olunur; audit `payments.refund` |
| `GET /api/admin/refunds?status=&reason=&paymentId=` · `GET /api/admin/refunds/{id}` | `refunds.view` | Siyahı və detal (cəhdlər, növbəti cəhd, xəta, sübut, voucher) |
| `POST /api/admin/refunds/{id}/retry` (`Idempotency-Key`) | `refunds.retry` | `{ destination?, note? }` — yalnız `Failed` refund; yeni cəhd limiti; anonim → kart və ya voucher, qeydiyyatlı → kart və ya balans, balans hissəsi → yalnız balans; audit |

### Development

| Endpoint | Nə edir |
|---|---|
| `POST /api/dev/refunds/{id}/simulate-fail` | Bu refund hər cəhddə uğursuz olur |
| `POST /api/dev/mock-bank/refunds-fail?fails=true\|false` | Bank bütün refund-ları rədd edir |

## Fiskal çeklər (e-kassa)

Fiskallaşdırma **asinxrondur**: ödəniş və refund e-kassanı gözləmir. `PaymentSucceeded` →
satış çeki (`Sale`) və ya balans artırılmasında avans çeki (`TopUp`, yalnız
`Fiscal.TopUpReceiptMode = OnTopUp`); `RefundCompleted` → qaytarma çeki (`Refund`, satış
çekinin fiskal ID-sinə istinadla — satış çeki hələ verilməyibsə gözləyir). Hər biri bir dəfə:
unikal `DedupKey` (`sale:{paymentId}`, `topup:{paymentId}`, `refund:{refundId}`), provayderə
çekin öz id-si ilə müraciət olunur (təkrar sorğu eyni sənədi qaytarır).

| Qayda | |
|---|---|
| Məbləğ | Pulla ödənilən hissə (kart / bank + balans). **Bonus səhifələr 0 AZN, çekə düşmür**; yalnız bonusla ödənişə çek yoxdur |
| Ödəniş növü (`paidWith`) | `BankQr` / `Card`; balans hissəsi `Advance` (`OnTopUp` rejimində) və ya `Wallet` (`OnService`) |
| Terminal | Kiosk satışı → kioskun `FiscalTerminalId`-si; tətbiq satışı və top-up → `Fiscal.OnlineTerminalId`. Kioskun terminalı yoxdursa çek **gözləyir** (`fiscal.noTerminal`), başqa terminal götürülmür. Qaytarma satışın terminalından keçir |
| Uğursuzluq | E-kassa cavab vermir → 1, 2, 4… (ən çox 30) dəqiqədən sonra təkrar; rədd edir → `Failed` + incident `FiscalFailed` (High). `Fiscal.MaxPendingMinutes` keçən gözləyən çek → incident (High, bir dəfə). Çek veriləndə incident-lər avtomatik bağlanır |
| `Fiscal.Enabled = false` | Çeklər yaranır, amma göndərilmir (`fiscal.disabled`); yandırılan kimi verilir, heç nə itmir; bu müddətdə gecikmə incident-i açılmır |

### `GET /api/payments/{id}/fiscal` (anonim)

Kiosk qəbz ekranı və tətbiq üçün: `{ receiptId, status (Pending/Issued/Failed), fiscalDocumentNumber?, fiscalId?, verificationUrl?, issuedAt? }`.
Çek hələ yoxdursa `404 notFound.fiscalReceipt`. Şəxsi məlumat yoxdur.

### Admin

| Endpoint | İcazə | |
|---|---|---|
| `GET /api/admin/fiscal-receipts?status=&type=&paymentId=&page=&pageSize=` | `fiscal.view` | Ən yenilər əvvəl; sətirlər, ödəniş növləri, terminal, cəhdlər, növbəti cəhd, son xəta (oxuyanın dilində) |
| `GET /api/admin/fiscal-receipts/{id}` | `fiscal.view` | Detal |
| `POST /api/admin/fiscal-receipts/{id}/retry` (`Idempotency-Key`) | `fiscal.manage` | `Failed` və ya gözləyən çek dərhal, yeni cəhd sayı ilə; verilmiş çek `409 fiscal.alreadyIssued`; audit `fiscal.receipts.retry` |
| `GET` · `PUT /api/admin/fiscal/settings` | `fiscal.manage` | Yalnız `Fiscal.*` tənzimləmələri (`{ values: { "Fiscal.OnlineTerminalId": "..." } }`); başqa açar `400 fiscal.settingNotFiscal`; tip yoxlaması və audit ümumi tənzimləmələrdəki kimi |
| `GET /api/admin/incidents/{id}` | `incidents.view` | Detal (plan 9.6 A.6): `{ incident, affected[] }`. `affected` — incident-in toxunduğu sifarişlər: `{ jobId, jobCode, status, registered, reason, paymentId, paid, currency, paymentStatus, refunds: [{ id, status, amount, destination, reason, createdAt }] }`. Kiosk incident-i üçün: hazırda `Interrupted` / `Suspected` olanlar, incident açıq ikən növbədə gözləyənlər və incident müddətində ləğv olunmuş ödənişli sifarişlər; bir sifarişə aid incident üçün — həmin sifariş. Əhatədən kənar kioskun incident-i → `404` |
| `POST /api/admin/incidents/{id}/acknowledge` | `incidents.acknowledge` | "Gördüm, məşğulam": `Open → Acknowledged`. Təkrar basılsa heç nə dəyişmir. Audit `incidents.acknowledge` (IP ilə) |
| `POST /api/admin/incidents/{id}/resolve` | `incidents.resolve` | `{ "note" }` — **məcburi** (plan 8A.1; boş → `400 incidents.noteRequired`, 500 simvoldan uzun → `400 incidents.noteTooLong`). `→ Resolved`; audit `incidents.resolve`, `Reason` = qeyd. Printer nasazlığının incident-ini əl ilə bağlamaq kiosku işə salmır — o, printerin hazır olduğunu deyən heartbeat-i gözləyir |
| `GET /api/admin/incidents?status=&type=&kioskId=&page=&pageSize=` | `incidents.view` | **Kiosk əhatəsi (T-209):** əhatəsi məhdud hesab yalnız öz kiosklarının incident-lərini görür — heç bir kioska aid olmayan (refund, fiskal çek) incident ona göstərilmir; `kioskId` bir kioskun incident-ləri üçün. Sətirdə həm də `kioskCode`, `acknowledgedAt`, `acknowledgedBy`, `resolvedBy`. |
| `GET /api/admin/incidents?status=&type=&page=&pageSize=` | `incidents.view` | Incident siyahısı (T-129): kritik əvvəl, sonra ən yeni. `status` = `Open`/`Acknowledged`/`Resolved`, `type` = `FiscalFailed`, `RefundFailed`, `JobSuspected`, … (səhv dəyər `400 incidents.filterInvalid`). Sətir: `id, type, severity, status, details` (oxuyanın dilində), `entityType` + `entityId` (məs. `FiscalReceipt` + çekin id-si), `kioskId, createdAt, resolvedAt, resolution`. "Fiskal çeklər" səhifəsi açıq fiskal incident-ləri buradan götürür. Acknowledge / resolve və ayrıca "Incident-lər" səhifəsi Addım 7-dədir |

### Development

| Endpoint | Nə edir |
|---|---|
| `POST /api/dev/mock-fiscal/mode?mode=Ok\|Down\|Reject` | Mock e-kassa: işləyir / cavab vermir (timeout) / hər çeki rədd edir |
| `POST /api/dev/fiscal/{receiptId}/simulate-fail?fails=true\|false` | Bu çek hər cəhddə timeout olur |

Provayder `NEOPRINT_FISCAL_PROVIDER` ilə seçilir (default `mock`); başqa ad hələ yoxdur və API-nin başlamasını dayandırır.

## Promokodlar

Bir sifarişdə bir kod. Hesablama ardıcıllığı: profil qiyməti → həcm endirimi → **bonus
səhifələr** → promokod (qalan məbləğə). Faiz və ya sabit məbləğ, qalan məbləğdən çox
olmur. Endirim **ödəniş anında** hesablanır, çünki bonus yalnız tətbiqdə ödəyəndə seçilir;
sifarişin qiymət snapshot-u dəyişmir (ödənişdə `gross` = snapshot, `discount`, `amount` =
`gross − discount`).

| Harada | Nə olur |
|---|---|
| Kiosk sifarişi (`POST /api/print-jobs` + `promoCode`) | Kod yoxlanır (anonim: istifadəçi limiti yoxdur); uyğun deyilsə `400` (`errors.promoCode`, səbəb oxuyanın dilində). Cavabda `price.promoCode`, `price.promoDiscount` (bütün qiymətə), `price.amountDue` |
| Bank QR intent-i | Yer tutulur (şərti artım — limit iki paralel ödənişdə də keçilmir), bank endirimli məbləği görür. Kod artıq tətbiq olunmursa (son yer getdi, müddət bitdi) tam qiymət və `promoRefusal` — müştəri ödəmədən öncə görür. Endirim hamısını örtürsə ödəniş dərhal `Succeeded`, QR yoxdur |
| Tətbiqlə ödəniş (`pay-with-app`) | Bonusdan sonra qalan məbləğə; istifadəçi limiti yoxlanır. Kioskda kod verilməyibsə istifadəçi onu tətbiqdə yaza bilər (`promoCode`; önizləmə `POST promos/validate` + `kioskId` + bonusdan sonrakı məbləğ ilə). `GET /api/payments/{id}/app`: `promoCode`, `promoDiscount` (bonussuz), `promoDiscountWithBonus`, `promoRefusal`. İstəyə görə `expectedAmount` — tətbiqin göstərdiyi pul hissəsi; fərqlidirsə `409 payments.priceChanged`, heç nə tutulmur |
| Ödəniş baş tutmadı (vaxt bitdi, rədd, metod dəyişdi, kart rədd edildi) | Yer geri verilir (`Released`) |
| Tam refund | İstifadə ləğv olunur (`Cancelled`), yer boşalır; **endirim pul kimi qaytarılmır** — refund ödənilən məbləğdəndir |
| Gec gələn ödəniş (vaxtı bitmiş intent sonradan ödənildi) | İstifadə yenidən tutulur (limitdən asılı olmayaraq — pul endirimli alınıb) |

Feature flag `promo_codes` söndürüləndə heç bir kod qəbul olunmur (`promos.disabled`).

| Endpoint | Kim | |
|---|---|---|
| `POST /api/promos/validate` | istənilən giriş etmiş | `{ code, kioskId?, amount }` → `{ code, valid, discount, amountDue, reasonCode?, reason? }`; heç nə tutulmur |
| `POST /api/pricing/quote` + `promoCode` | istənilən giriş etmiş | Əlavə sahələr: `promoCode`, `promoDiscount`, `amountDue`, `promoRefusal` |
| `GET /api/admin/promos?code=&active=` · `GET /api/admin/promos/{id}` | `promos.manage` | Siyahı; `usedCount` (tutulan yerlər), `confirmedCount`, `totalDiscount` |
| `POST /api/admin/promos` (`Idempotency-Key`) · `PUT /api/admin/promos/{id}` | `promos.manage` | `{ code, kind: Percent\|Fixed, value, startsAt?, endsAt?, totalLimit?, perUserLimit?, minAmount, kioskIds?, profileIds?, description? }`; kod dəyişmir; tutulmuş kod `409 promos.codeTaken`; audit |
| `POST /api/admin/promos/{id}/activate` · `.../deactivate` | `promos.manage` | Silmə yoxdur — istifadə olunmuş kod ödənişlərin tarixçəsindədir |

## Qəbzlər (NeoPrint-in məlumat qəbzi)

Hər uğurlu ödənişin (çap və balans artırılması) **bir** qəbzi var: qəbzin id-si ödənişin
id-sidir, ona görə təkrar hadisə ikinci qəbz yarada bilməz və kiosk qəbzi ödəniş id-si ilə
tanıyır. Nömrə `NP-{il}-{000001}` — il üzrə ardıcıl, boşluqsuz (sayğac qəbzlə eyni
tranzaksiyadadır). PDF QuestPDF ilə hazırlanır (`docs/DESIGN_SYSTEM.md` §5.5), storage-da
şifrəli saxlanılır; PDF yalnız görünüşdür — oxuna bilməsə ödəniş və fiskal məlumatdan yenidən
qurulur. Fiskal çek hələ yoxdursa PDF-də "Fiskal çek hazırlanır" yazılır; çek veriləndə
(`FiscalReceiptIssued`) qəbz yenidən qurulur və göndərildiyi bütün ünvanlara təkrar gedir
(itən hadisə üçün 5 dəqiqəlik ehtiyat işi). Qəbzin dili: hesabın dili, anonimdə kioskun standart dili.

| Endpoint | Kim | |
|---|---|---|
| `GET /api/receipts` | `User` | Öz qəbzləri (ən yeni əvvəl): `id` (= ödəniş), `number`, `amount`, `purpose`, `fiscalStatus`, `fiscalShown`, `emailedCount`, `createdAt` |
| `GET /api/receipts/{id}/pdf` | `User` | Yalnız öz qəbzi (`404`) |
| `POST /api/receipts/{id}/email` (`Idempotency-Key`) | `User` | `{ email? }` — verilməsə hesabın təsdiqlənmiş ünvanına |
| `POST /api/kiosks/me/receipts/{paymentId}/email` (`Idempotency-Key`) | `Kiosk` | `{ email }` — yalnız həmin kioskun ödənişi və ödənişdən sonra 30 dəqiqə ərzində (`404`); kiosk tokeni poçt göndərən kimi istifadə oluna bilməz |
| `GET /api/admin/receipts?number=&paymentId=&page=&pageSize=` · `GET /api/admin/receipts/{id}/pdf` | `receipts.view` | Siyahı və PDF |
| `POST /api/admin/receipts/{id}/resend` (`Idempotency-Key`) | `receipts.view` | Yalnız əvvəl göndərildiyi ünvanlara (admin yeni ünvan əlavə edə bilməz); audit ünvanları yox, sayı yazır |

Email: PDF əlavə kimi; səhv ünvan `400 receipts.emailInvalid`; bir qəbz ən çox 5 ünvana
(`409 receipts.tooManyEmails`). Ünvanlar şəxsi məlumatdır — loqa maskalanmış yazılır.

## Nəticəsi naməlum sifarişlər (`Suspected`, B ssenarisi)

`StuckJobWatchdogJob` (hər dəqiqə): `Queued` job-un növbəyə düşmə, `Printing` job-un çapa
başlama vaxtı **və** kioskun son heartbeat-i `Job.SuspectedAfterMinutes`-dən (default 15)
köhnədirsə job `Suspected` olur. Avtomatik ləğv və refund **yoxdur**, ödəniş `Succeeded`
qalır; incident `JobSuspected` (High, `suspected:{jobId}` — bir dəfə). Uzun növbəsi olan,
amma heartbeat göndərən kiosk toxunulmur. `Job.SuspectedAutoResolveHours` (default 72)
keçəndə **bir dəfə** xatırlatma incident-i (`suspected-reminder:{jobId}`); başqa heç nə.

| Kiosk nə bildirir (`POST /api/print-jobs/{id}/status`) | Nəticə |
|---|---|
| `Suspected` job üçün `Printing` | Heç nə dəyişmir (cəhd `print_attempts`-ə yazılır) — nəticə gözlənilir |
| `Suspected` job üçün `Completed` | `Completed`, refund yoxdur; incident-lər avtomatik bağlanır |
| `Suspected` job üçün `Interrupted` | `Interrupted` → A ssenarisi (anonim bank ödənişi avtomatik karta qaytarılır); incident-lər bağlanır |
| Admin qərarından **sonra** gələn ziddiyyətli bildiriş | `200`, heç nə dəyişmir; cəhd saxlanılır, incident `suspected-late:{jobId}` (Medium) |

### Admin

| Endpoint | İcazə | |
|---|---|---|
| `GET /api/admin/print-jobs/suspected` | `jobs.view` | Ən köhnə əvvəl: `jobId`, `jobCode`, `kioskCode`, `suspectedAt`, `kioskLastHeartbeatAt`, `amount`, `paymentMethod`, `hasAccount`, `openClaims`, `overdue` (`SuspectedAutoResolveHours` keçib) |
| `GET /api/admin/print-jobs/{id}/investigation` | `jobs.view` | Araşdırma kartı: `detail` (job + tarixçə + `attempts` sayğac əvvəl/sonra), `payment` (metod, status, provider istinadı, qaytarıla bilən, kart hissəsinin istiqamətləri), kioskun statusu və son heartbeat-i, müştəri müraciətləri, həmin kioskda ±2 saat ərzində incident-lər və digər sifarişlər |
| `POST /api/admin/print-jobs/{id}/resolve` (`Idempotency-Key`) | `payments.refund` | `{ decision, amount?, destination?, reason, note }` — `reason` və `note` məcburi (`400`). `FullRefund` → `Cancelled` + bütün məbləğ (istiqamət matrisi və ya seçilən `destination`); `PartialRefund` (`amount` məcburi) → `Completed` + həmin məbləğ; `NoRefund` → `Completed`; `Reprint` → yenidən `Queued`, əlavə ödəniş yoxdur. Artıq həll olunubsa `409 printJobs.suspected.alreadyResolved`; ödənişsiz sifarişdə qaytarma qərarı `409 printJobs.suspected.nothingPaid`. Audit `printJobs.suspected.resolve`; incident-lər bağlanır |

Admin qərarı kağız sayğacını dəyişmir — sayğac yalnız printerin bildirişinə tabedir.

## Müştəri müraciətləri

| Endpoint | Kim | |
|---|---|---|
| `POST /api/support/claims` (`Idempotency-Key`) | anonim, IP üzrə saatda 10 (`RateLimits:SupportClaimPerHour`) | `{ jobCode, kioskCode, text, contact? }` — hər iki kod uyğun gəlməlidir, əks halda `404` (hansının səhv olduğu deyilmir). Cavab: `{ id, status, createdAt }` |
| `POST /api/me/claims` (`Idempotency-Key`) | `User` | `{ jobId, text }` — yalnız öz sifarişi (`404`). "Problem barədə bildir" |
| `GET /api/me/claims` | `User` | Öz müraciətləri və cavablar (`contact` qaytarılmır) |
| `POST /api/me/claims/{id}/photos` (`Idempotency-Key`, multipart `image`) | `User` | Öz müraciətinə şəkil (T-438): JPEG / PNG / WebP — tip baytlardan, ≤ 5 MB (tətbiq 1600 px-ə kiçildib göndərir), bir müraciətə ≤ 3 (`support.photoLimit`), bağlanmış müraciətə yox (`409 support.claimClosed`), başqasının müraciəti `404`. Şifrəli saxlanılır (`claim-photos/{claim}/`). Cavab müraciətdir (`photoCount`) |
| `GET /api/admin/support/claims/{id}/photos/{index}` | `jobs.view`, kiosk scope | Müraciətin şəkli (0-dan), saxlanıldığı tiplə, `nosniff`; yoxdursa / scope-dan kənardadırsa `404` |
| `POST /api/me/claims/{id}/reopen` (`Idempotency-Key`) | `User` | "Müraciəti davam etdir" (T-385): yalnız `Answered` müraciət yenidən `Open` olur və adminə təzə `CustomerClaim` incident-i açılır; `Open` — dəyişmir; `Closed` — `409 support.notAnswered`; başqasının — `404` |
| `GET /api/admin/support/claims?status=&jobId=&page=&pageSize=` | `jobs.view` | Siyahı; `contact` yalnız adminə görünür |
| `POST /api/admin/support/claims/{id}/answer` · `.../close` (`Idempotency-Key`) | `payments.refund` | Cavab (1–1000 simvol) / bağlama; bağlı müraciətə cavab `409 support.closed`; audit — müraciətin incident-i bağlanır, qeydiyyatlı istifadəçiyə `ClaimAnswered` bildirişi gedir (`SupportClaimAnswered` hadisəsi, T-385) |

Mətn 1–1000 simvol (`400 support.textLength`); bir sifarişdə ən çox 5 açıq müraciət
(`409 support.tooManyOpen`). Hər müraciət `audit_logs`-a düşür; mətn və əlaqə məlumatı
audit-ə və loqa yazılmır.

## Balans (`/api/wallet`, `User` token)

| Endpoint | Nə edir |
|---|---|
| `GET /api/wallet` | `{ "balance": 5.00, "bonusPages": 0, "currency": "AZN" }` |
| `GET /api/wallet/transactions?page=&pageSize=&from=&to=` | Ledger, ən yenisi əvvəl; `from` (daxil) və `to` (daxil deyil) — ISO 8601 vaxt, ikisi də istəyə görə (T-397, "Bütün əməliyyatlar"ın tarix filtri): `type` (`TopUp`, `Payment`, `Refund`, `Bonus`, `VoucherRedeem`, `AdminAdjust`), `amount` (işarəli), `bonusPages`, `balanceAfter`, `createdAt`, `note` (refund səbəbi sorğunun `Accept-Language` dilində; admin düzəlişinin qeydi yazıldığı kimi) |
| `POST /api/wallet/top-up` (`Idempotency-Key`) | `{ "amount": 5 }` (1–500 ₼, 2 onluq) → kartla artırma; cavab `{ paymentId, status, wallet }`. Kart rədd etsə `409 payments.declined`, heç nə yazılmır |

**Balansı karta çıxarmaq, nağdlaşdırmaq və ya qaytarmaq üçün heç bir endpoint yoxdur** (plan 2.14) — test marşrutların tam siyahısını yoxlayır.

Həqiqət mənbəyi `wallet_transactions` ledger-idir; `wallets.Balance` onun cəmidir və
yalnız ledger sətri ilə eyni tranzaksiyada dəyişir. Hər sətrin unikal `DedupKey`-i var
(`topup:{paymentId}`, `payment:{id}:{n}`, `release:{id}:{n}`, `refund:{refundId}`, `adjust:{açar}`) — eyni hərəkət ikinci dəfə yazıla bilmir.

### Admin (`/api/admin/wallets`)

| Endpoint | İcazə | Nə edir |
|---|---|---|
| `GET /api/admin/wallets/{userId}`, `GET …/transactions` | `users.view` | Balans və ledger |
| `POST /api/admin/wallets/{userId}/adjust` (`Idempotency-Key`) | `wallets.adjust` | `{ "amount": 2.00, "bonusPages": 0, "reason": "…" }` — səbəb məcburidir (`400`), audit-ə düşür; balansı sıfırdan aşağı sala bilmir (`409 wallet.insufficient`), ona görə pulu heç yerə çıxara bilmir |

### Development (`/api/dev`, başqa mühitlərdə `404`)

| Endpoint | Nə edir |
|---|---|
| `POST /api/dev/payments/{id}/simulate-success?delaySeconds=&duplicate=&dropCallback=` | Müştəri bank tətbiqində ödəyir; callback gecikir / iki dəfə eyni anda gəlir / itir |
| `POST /api/dev/payments/{id}/simulate-fail` | Bank rədd edir (`payment.failed` callback) |
| `POST /api/dev/mock-bank/create-fails?fails=true\|false` | Bank "düşür": QR yaratmaq timeout verir |
| `POST /api/dev/mock-card/outcome?value=Success\|Decline\|Timeout` | Mock kartın növbəti çıxışları: uğur / rədd / pul tutulur, amma cavab itir |

Vaxtı keçmiş (bankda bağlanmış) QR-ı ödəmək `409 { "outcome": "QrNoLongerValid" }` qaytarır — bank tətbiqi də onu rədd edir.

## Admin: ödənişlər, gəlir, müştərilər (Addım 4, M10)

Hamısı admin tokeni ilə; siyahılar adminin **kiosk əhatəsinə** daraldılır (əhatədən kənar ödəniş `404`). Balans artırılması (kiosksuz ödəniş) yalnız bütün kiosklara baxan adminə görünür.

| Endpoint | İcazə | Nə edir |
|---|---|---|
| `GET /api/admin/payments?status=&method=&channel=&purpose=&kioskId=&from=&to=&hadError=&refund=pending\|failed&search=&page=&pageSize=&sort=` | `payments.view` | Ən yenisi əvvəl; `sort` (T-424): `createdAt`, `amount` (`-` ilə azalan; tanınmayan → `400 common.sortInvalid`). `status`/`method` təkrarlana bilər. `search` — ödəniş ID-si, 6 rəqəmli sifariş kodu və ya provayder istinadı. `refund=pending` — yolda olan refund-u olanlar, `failed` — `RefundFailed`. `hadError=true` — xəta səbəbi olan və ya `Failed`/`RefundFailed`. Sətir: `{ id, status, method, channel, purpose, amount (pul hissəsi), refunded, currency, kioskId, kioskCode, jobId, jobCode, userId, failureReason, createdAt, paidAt }` |
| `GET /api/admin/payments/{id}` | `payments.view` | Ödəniş detalı: `payment` (yuxarıdakı sətir), `split` (`gross`, `volumeDiscount`, `promoDiscount`, `promoCode`, `external`, `wallet`, `bonusPages`, `bonusValue`), `refundable`, `provider`, `providerRef`, `expiresAt`, `kioskName`, `job`, `user` (`publicId`, `email`), `receiptNumber`, `fiscal[]` (növ, status, fiskal ID, terminal, xəta), `refunds[]` (məbləğ, istiqamət `OriginalMethod`/`Wallet`/`Voucher`, status, səbəb, kim başladıb, cəhdlər, xəta, voucher kodu, qeyd), `timeline[]`. Əməliyyatlar mövcud endpoint-lərlədir: `GET …/refund-options`, `POST …/refund`, `POST /api/admin/refunds/{id}/retry` |
| `GET /api/admin/vouchers?page=&pageSize=` | `vouchers.view` | `{ code, amount, status (Active\|Redeemed\|Expired), paymentId, refundId, createdAt, expiresAt, redeemedBy, redeemedAt }` |
| `GET /api/admin/reports/revenue?from=yyyy-MM-dd&to=yyyy-MM-dd&kioskId=` | `reports.view` | Bakı günləri, hər ikisi daxil, ən çox 366 gün (`400 reports.periodInvalid`). `totals` — `sales` (çap ödənişlərinin pul hissəsi: kart/bank + balans), `payments`, `refunds` (dövrdə tamamlanan qaytarmalar), `net`, `discounts` (promokod), `topUps` (balans artırılması — gəlir deyil, müştərinin pulu); `days[]`, `methods[]`, `kiosks[]`. Bonus səhifələr pul deyil, sayılmır |
| `GET /api/admin/dashboard/payments` | `payments.view` | Dashboard-un pul kartı: `today`, `lastSevenDays[]` (7 gün), `failedRefunds`, `failedFiscal`, `openMoneyIncidents` (uğursuz refund, fiskal çek, `Suspected`) |
| `GET /api/admin/users?search=&status=Active\|Blocked&page=&pageSize=` | `users.view` | Tətbiq müştəriləri (adminlər `api/admin/admins`-dir). `search` — email-in bir hissəsi və ya dəqiq `NP-XXXXXX`; silinmiş hesablar yoxdur |
| `GET /api/admin/users/{id}` | `users.view` | `profile`, `language`, `wallet`, `recentJobs[]` (son 20), `fileCount`, `fileBytes`, `referred`, `consents[]`; Addım 6: `files[]` (son 50, yalnız metadata — `{ id, maskedName, extension, sizeBytes, source, isSensitive, status, pageCount, createdAt }`; **ad serverdə maskalanır**: ilk iki hərf + `•••` + uzantı, həssas faylın adı tam gizli; məzmun və tam ad heç vaxt qaytarılmır) və `referrals` — `{ invitedBy?: { id, publicId }, totals: { registered, rewarded, waiting, bonusPagesEarned }, items[] }` (onun son 20 dəvəti, aşağıdakı `ReferralRow`) |
| `GET /api/admin/referrals?status=Waiting|Rewarded|Held&page=&pageSize=` | `referrals.view` | Referral proqramı: `totals` `{ registered, rewarded, waiting, held, bonusPagesGiven }` (bütün proqram üzrə; `held` — ilk ödənişli çap oldu, bonus yazılmadı; `bonusPagesGiven` — dəvət edən + dəvət olunan), `top[]` (ən çox mükafatı olan 10 dəvət edən: `{ inviter, invited, rewarded, bonusPages }`), `items[]` — tarixçə, ən yenisi əvvəl: `ReferralRow` = `{ id, inviter: { id, publicId }, invitee: { id, publicId }, status: Registered|Rewarded, hold: None|SameDevice|MonthlyLimit|InviterInactive, createdAt, qualifiedAt?, inviterBonusPages, inviteeBonusPages }`, `total`, `page`, `pageSize` (≤ 100). İstifadəçilər PublicId ilə verilir, email yoxdur (silinmiş hesabın `publicId`-si boşdur). Yanlış `status` → `400 referrals.statusInvalid` |
| `POST /api/admin/users/{id}/test-account` (`Idempotency-Key`) | `users.test.mark` | **Test hesabı (T-300).** `{ isTest, reason }`; `reason` məcburi (`400 users.reasonRequired`), audit `users.testAccount.set / clear`. İşarəli hesabın sifarişləri, ödənişləri, refund-ları, çap cəhdləri, ləğvləri və faylları pilot hesabatından və gəlir hesabatından çıxarılır (kağız sərfi və incident-lər qalır; ledger və uzlaşdırmalar dəyişmir); saxlanan pilot günləri yenidən hesablanır. Cavab — `CustomerRow` (`isTestAccount`). Təkrar eyni dəyər heç nə dəyişmir. İcazə Admin şablonunda yoxdur — SuperAdmin-də avtomatik, başqasına əl ilə |
| `POST /api/admin/users/{id}/block` · `.../unblock` (`Idempotency-Key`) | `users.block` | `{ reason }` məcburi (1–500, `400 users.reasonRequired`), audit-ə düşür. Blok: bütün refresh token-lər ləğv olunur və istifadəçi Redis blocklist-ə düşür — əlindəki access token **dərhal** `403` alır (Redis cavab vermirsə yoxlama MongoDB-dəki statusa keçir). Balansa toxunulmur. Təkrar blok / aktiv hesabı blokdan çıxarmaq heç nə dəyişmir |

## Hesabın dili (`User` token, Addım 5, T-152)

### `PUT /api/users/me`

`{ "language": "az" | "en" | "ru" }` → `204`. Plandakı `PUT users/me`; bu addımda yalnız dil (ad dəyişmir).
Hesabın dilidir: email-lər, push-lar (hesabın **bütün** push cihazlarının dili eyni atomik yeniləmədə dəyişir) və
növbəti girişdə `user.language` bu dildə olur — tətbiq başqa telefonda da onu götürür. Başqa dəyər, boş və ya böyük
hərf (`EN`) → `400 common.languageInvalid`. Eyni dili təkrar göndərmək heç nə dəyişmir.

Hüquqi sənədlər üçün yeni endpoint yoxdur: tətbiq `GET /api/legal/{Privacy|Terms}?lang=` (anonim) ilə cari versiyanı
oxuyur; tərcümə yoxdursa cavabın `language`-i `az` olur və ekran bunu deyir. Qeydiyyat bu versiyaları göndərir.

## Şəxsi QR və "Kiosk üçün hazırla" (mobil tətbiq + kiosk, Addım 5)

Plan 9.4; layihə sahibinin qərarı `DECISIONS.md` (T-144). Qiymət həmişə kioskun **cari** profili ilə hesablanır.

### Profil şəkli (`User`, T-396)

- `PUT /api/users/me/photo` — multipart, bir sahə `photo`: JPEG / PNG / WebP (növ baytlardan oxunur), ən çox 25 MB → `{ version, contentType, updatedAt }`; `400 users.photoEmpty | users.photoTooLarge | users.photoNotImage`. Yeni şəkil köhnəsini əvəz edir, `version` dəyişir.
- `GET /api/users/me/photo` — yalnız öz şəkli (`Cache-Control: private, no-store`, `nosniff`, `ETag` = version); yoxdursa `404`.
- `DELETE /api/users/me/photo` — `204`, təkrar zərərsizdir.

### `GET /api/users/me/qr` · `GET /api/users/me/qr.png` (`User`)

`{ code, expiresAt, rotationSeconds }` — `code` = `NPU:{userId:N}:{unixSeconds}:{hmac}` (HMAC-SHA256, açar `NEOPRINT_QR_HMAC_KEY`, base64url),
`UserQr.RotationSeconds` (60) müddətində keçərli; tətbiq vaxtı bitməzdən əvvəl yenisini alır. `qr.png` eyni kodu PNG kimi qaytarır,
bitmə vaxtı `X-Qr-Expires-At` başlığındadır. Hər iki cavab `Cache-Control: no-store`.

### `/api/prepared-prints` (`User`)

- `GET` → `{ items: [{ kind, id, fileId, fileName, pages, preset?, options?, state, kioskId?, kioskCode?, kioskName?, amount?, currency?, jobCode?, createdAt, collectBy? }] }`.
  `kind`: `Prepared` (ödənişsiz, istənilən kiosk) və ya `Paid` (əvvəlcədən ödənilmiş, bir kiosk). `state`: `Ready`, `Printing`, `Printed`, `FileUnavailable`, `Paid`.
- `POST` (`Idempotency-Key`) `{ fileId, options?: { copies?, color?, duplex?, paper?, pagesPerSheet?, pageRange? } }` — ödənişsiz hazırlıq; `null` sahə kioskda seçilir. Səhv seçim → `400`.
- `DELETE /{id}` → `204` (siyahıdan çıxarır).
- `POST /paid` (`Idempotency-Key`) `{ kiosk, fileId, options, expectedAmount }` → `{ jobId, jobCode, paymentId, amount, currency, expiresAt, pages, sheets }`.
  Kioskda `Source=UserQr`, `HeldForUser` sifariş; `pay-with-app` ilə ödənilir və **növbəyə düşmür** (`Paid` qalır, kağız ayrılmır).
  `expectedAmount` kioskun cari qiymətindən fərqlidirsə → `409 printJobs.priceChanged` (`{amount}` — yeni qiymət), heç nə yaradılmır.
  Kiosk seçimi dəstəkləmirsə → `400 printJobs.colorUnavailable` / `a3Unavailable` / `duplexUnavailable`. `GET /api/payments/{id}/app` cavabında `collectAtKiosk: true`.
- `POST /paid/{jobId}/cancel` → `204`, pul balansa (`RefundReason.UserCancel`); artıq götürülüb və ya ödənilməyibsə `409 printJobs.notHeld`.
- Götürülməyən ödənişli hazırlıq `PreparedPrint.AutoCancelDays` (7) gündən sonra saatlıq `uncollected-print-jobs` işi ilə ləğv olunur, pul balansa (`RefundReason.NotCollected`).

### Kiosk: `/api/print-jobs/pending-for-user` (`Kiosk`)

- `POST /api/print-jobs/pending-for-user` `{ code }` → `{ grant, expiresAt, items: [{ kind, id, fileName, pages, preset?, options?, amount?, currency?, here, kioskCode?, createdAt }] }`.
  QR-ın HMAC-ı və yaşı yoxlanır: tanınmayan / dəyişdirilmiş / bloklanmış hesab → `409 userQr.invalid` (hesabın olub-olmadığı deyilmir), köhnə → `409 userQr.expired`.
  `grant` — yalnız **bu kiosk** və bu istifadəçi üçün 5 dəqiqəlik icazə (Redis `userqr:{grant}`), hər istifadədə uzanır. Kod URL-ə düşməsin deyə `POST`.
  `here: false` — başqa kiosk üçün ödənilmiş sifariş (göstərilir, burada çap olunmur).

  **"Çap kodu" (T-345) T-461 ilə yığışdırılıb:** kiosk faylları yalnız şəxsi QR ilə açır, 6 rəqəmli kod artıq qəbul olunmur.
  - Kod log-a yazılmır.

- `GET /api/print-jobs/pending-for-user` (`X-User-Qr-Grant` başlığı) — eyni siyahı; icazə bitib və ya başqa kioskundur → `409 userQr.grantExpired`.
- `POST /api/print-jobs/pending-for-user/prepared/{id}` (`X-User-Qr-Grant`, `Idempotency-Key`) `{ options, promoCode? }` → `PrintJobResponse`
  (`Source=UserQr`, `PendingPayment`, istifadəçiyə bağlı). Kioskun sifariş qaydaları və ödəniş ekranları (9.1 / 9.2) ilə eynidir.
- `POST /api/print-jobs/pending-for-user/paid/{jobId}/release` (`X-User-Qr-Grant`) → `PrintJobResponse` (`Queued`). Printer imkanı və kağız indi yoxlanır.
  Başqa kiosk üçün ödənilib → `409 printJobs.paidAtAnotherKiosk` (`{kiosk}`). Təkrar çağırış dəyişiklik etmir.
- `GET /api/print-jobs/{id}/file` götürülməmiş ödənişli hazırlıq üçün `409 printJobs.fileNotPrintable`.

## Planlanmış çap (`/api/schedules`, `User` token, Addım 5)

Plan 9.5; qərarlar `DECISIONS.md` (T-145). Sifarişin özü planlama anında yaradılan `Source=Scheduled` job-dur
(ödənilir, `Paid` qalır, kağız ayırmır, kioskun QR siyahısında görünmür). Qiymət kioskun cari profilindən snapshot olunur.

- `POST` (`Idempotency-Key`) `{ kiosk, fileId, options, scheduledAt, expectedAmount }` →
  `{ scheduleId, jobId, jobCode, paymentId, amount, currency, paymentExpiresAt, scheduledAt }`; ödəniş `payments/{paymentId}/pay-with-app` ilə.
  Ödənişdən sonra `GET /api/payments/{id}/app` cavabında `scheduledAt` (və `collectAtKiosk: false`) olur.
  `scheduledAt` UTC: ən azı 15 dəqiqə sonra (`400 schedules.tooSoon`), ən çox `Schedule.MaxDaysAhead` (30) gün sonra (`400 schedules.tooFar`).
  Qiymət dəyişibsə `409 printJobs.priceChanged` (`{amount}`), kiosk seçimi dəstəkləmirsə `400` — `/api/prepared-prints/paid` ilə eyni.
- `GET` → `{ items: [{ id, jobId, jobCode, fileId, fileName, pages, options, kioskId, kioskCode?, kioskName?, amount, currency, scheduledAt,
  status, jobStatus, paymentId?, autoCancelAt?, createdAt }] }`, ən yenisi əvvəl. `status`: `PendingPayment`, `Scheduled`, `AwaitingUser`,
  `Sent`, `Cancelled`, `Expired`; ödənilmədən ləğv olunanlar siyahıda yoxdur. `autoCancelAt` — `AwaitingUser` üçün avtomatik ləğv vaxtı.
- `PUT /{id}/time` `{ scheduledAt }` → `ScheduleView` (`Scheduled`); eyni vaxt qaydaları. Gözləmədə deyilsə `409 schedules.notActive`.
- `POST /{id}/print-now` (`Idempotency-Key`) → `ScheduleView` (`Sent`, job `Queued`). Vaxtından əvvəl də işləyir. Kiosk `Online` deyilsə
  `409 schedules.kioskUnavailable` (`{kiosk}`, `{status}`); printer/kağız çatmırsa kiosk sifariş qaydalarının `409`-u. Təkrar çağırış dəyişiklik etmir.
- `DELETE /{id}` → `204`; job ləğv olunur, ödənilmişsə pul balansa (`RefundReason.ScheduleCancel`, qaytarma fiskal çeki ilə). Çapa verilibsə `409 schedules.notActive`.
- Arxa plan: `scheduled-print-due` (hər dəqiqə) — vaxtı çatan `AwaitingUser` olur, istifadəçiyə `/hubs/user` üzərindən `ScheduleDue`
  `{ scheduleId, jobId, scheduledAt, status }` (bir dəfə; `Schedule.ReminderLeadMinutes` > 0 olanda vaxtdan o qədər əvvəl);
  `scheduled-print-auto-cancel` (10 dəq) — `Schedule.AutoCancelHours` (24) cavabsız qalan `Expired`, pul balansa.
- Aktiv planlanmış çapı olan fayl silinmir: `DELETE /api/files/{id}` → `409 files.inUseBySchedule`.
- Vaxt çatanda və avtomatik ləğvdə bildiriş + push da gedir (`ScheduleDue`, `ScheduleAutoCancelled` — aşağıda "Bildirişlər").

---

## Fayl paylaşımı (`/api/shares`, `User` token, Addım 6)

Plan 6, 8.2; qərarlar `DECISIONS.md` (2026-10-05, paylaşımın icazə və texniki modeli). Alıcıya heç nə öz razılığı olmadan
düşmür: paylaşım göndərənin faylına, **göndərilən andakı PDF-ə** istinad edir; alıcının faylı yalnız "Fayllarıma saxla"
ilə yaranır. Kolleksiya `file_shares`.

- `POST` `{ fileId, toPublicId, message?, confirmSensitive }` → `ShareView`. Feature flag `file_sharing` söndürülübsə
  `404 features.unavailable` (siyahılar və saxlama açıq qalır). `toPublicId` — `NP-XXXXXX` (böyük-kiçik hərf fərqi yoxdur);
  formatı səhvdirsə `400 shares.publicIdInvalid`, belə istifadəçi yoxdursa, bloklanıb və ya silinibsə `404 notFound.shareRecipient`
  (bloklanma göndərənə bildirilmir), özünə `400 shares.toSelf`. Fayl göndərənin deyilsə `404`, hazır deyilsə `409 files.notReadyNamed`.
  Həssas fayl `confirmSensitive: true` olmadan `400 shares.sensitiveNeedsConfirmation` (tətbiq xəbərdarlığı göstərib təsdiqlə
  yenidən göndərir). `message` — ən çox 200 simvol, bir sətir (idarəetmə və bidi simvolları boşluğa çevrilir), artığı
  `400 shares.messageTooLong`. Eyni faylın eyni PDF-i eyni alıcıya, o saxlamadan, yenidən göndərilirsə — **eyni paylaşım**
  qaytarılır (ikinci bildiriş getmir). Alıcıya `FileShared` bildirişi + push.
- `GET /sent`, `GET /received` → `{ items: [ShareView] }`, ən yenisi əvvəl (parametrsiz — 100; `?page=&pageSize=` — T-413). `ShareView` =
  `{ id, fileName, pageCount, isSensitive, message?, otherPublicId, createdAt, availability, savedFileId?, savedAt? }`;
  `otherPublicId` — göndərilənlərdə alıcının, alınanlarda göndərənin id-si. `availability`: `Available`, `Saved`
  (alıcının nüsxəsi var), `Gone` (göndərən faylı və ya hesabı silib / bloklanıb — "Fayl artıq yoxdur"), `Changed`
  (göndərən faylı göndərdikdən sonra redaktə edib — alıcı göndəriləndən başqa şey almır).
- `GET /{id}/pages/{n}.png?width=` — yalnız alıcı, saxlamadan əvvəl önizləmə (`GET /api/files/{id}/pages/{n}.png` ilə eyni
  qaydalar). Başqasının paylaşımı `404`; `Gone` / `Changed` → `409 shares.fileGone` / `shares.fileChanged`.
- `POST /{id}/save` → `UserFileResult` (`source: "Shared"`, `Ready`): alıcının kvotasında müstəqil şifrəli nüsxə (cari
  məzmun və PDF yenidən şifrələnib kopyalanır; tərtibatın JSON-u və şəkilləri keçmir — nüsxə PDF-dir). Həssaslıq, skan
  kilidi və real ölçü kağızı keçir; avtomatik silinmə alıcının default qaydası ilə (həssas → `AfterPrint`). Yenidən
  çağırış nüsxə varsa **eyni nüsxəni** qaytarır; yarıda qalmış saxlama eyni id ilə davam edir. Kvota dolubsa
  `400 files.quotaFull`; `Gone` / `Changed` → `409`. Göndərənin sonradan silməsi saxlanmış nüsxəyə təsir etmir.
- `POST /recipient-by-qr` `{ code }` → `{ publicId }` (T-461) — istifadəçinin yeganə QR-ı (şəxsi QR, `NPU:...`, kioskdakı ilə eyni) alıcını göstərir. QR-ın yaşı burada nəzərə alınmır (yalnız istifadəçini adlandırır, `NP-` ID gizli deyil). Kod URL-də deyil, sorğunun gövdəsində göndərilir ki, loqa düşməsin.
  Tanınmayan və ya saxta QR: `409 shares.qrInvalid`; öz QR-ı: `409 shares.toSelf`. Əvvəlki `GET /qr.png` (`neoprint://share/NP-...`) silinib; tətbiq köhnə çap olunmuş `neoprint://share/` QR-larını hələ də oxuyur.
- Hesab silinəndə (`AccountDeletionJob`) istifadəçinin hər iki istiqamətdəki paylaşımları silinir.

---

## Referral (`/api/referrals`, `User` token, Addım 6)

Plan 2.6, 6; qərarlar `DECISIONS.md` (2026-10-05, referral qaydaları və texniki model).

- Qeydiyyat: `POST /api/auth/register` `referralCode` (böyük-kiçik hərf fərqi yoxdur). Naməlum kod qeydiyyatı dayandırmır, sadəcə
  dəvət yaranmır; `referral` flag-i söndürülübsə kod nəzərə alınmır. Uyğun kodla `referrals`-da `Registered` qeyd yaranır.
- Mükafat: `PrintJobCompleted` → `ReferralRewardConsumer`. Dəvət olunanın pulla ödənmiş (balans / kart / bank, `Parts.Money > 0`)
  ilk `Completed` job-u dəvəti bir dəfə həll edir: dəvət edənə `Referral.BonusPages`, dəvət olunana `Referral.InviteeBonusPages`
  (ledger `Bonus`, dedup `referral:{id}:inviter|invitee`). Yalnız bonus səhifə / 100% promokodla ödənən job sayılmır. Mane olan
  hallar (bonus yazılmır, qeyd `Registered` qalır): eyni cihaz (dəvət edənin cihazı və ya artıq mükafatlanmış başqa dəvət olunanın
  cihazı), `Referral.MaxRewardsPerMonth` (20; 0 = limitsiz, təqvim ayı UTC), dəvət edən bloklanıb / silinib. Sonra
  `ReferralQualified` hadisəsi → `ReferralRewarded` bildirişi (dəvət edənə `neoprint://referral`, bonus aldısa dəvət olunana
  `neoprint://wallet`).
- `GET /me` → `{ code, link, invited, rewarded, waiting, bonusPagesEarned, bonusPagesPerInvite, inviteeBonusPages }`;
  `link` = `https://neoprint.az/r/{code}`; `waiting` — ilk ödənişli çapı hələ olmayanlar.
- `GET /me/qr.png` — linkin QR-ı (backend QRCoder).

---

## Bildirişlər və push (`User` token, Addım 5)

Plan 6, 8.2, 8.4; qərarlar `DECISIONS.md` (T-146). Başlıq və mətn serverdə mesaj açarı + arqumentlər kimi saxlanır,
oxuyanın dilində yazılır: siyahı `Accept-Language` ilə, push cihazın qeydiyyatdakı dili ilə.

- `GET /api/notifications?take=20&before={next}` → `{ items: [{ id, type, title, body, link?, createdAt, readAt? }], unread, next? }`,
  ən yenisi əvvəl. `take` 1–50. `unread` — istifadəçinin bütün oxunmamışları (zəngin sayğacı). `next` sonuncu səhifədə yoxdur.
- `POST /api/notifications/{id}/read` → bildiriş (`readAt` ilə). Təkrar çağırış ilk vaxtı saxlayır. Başqasınınkı → `404 notFound.notification`.
- `POST /api/users/me/fcm-token` `{ token, language, platform }` → `204`. `language` az/en/ru (başqası → az), `platform` android/ios/web
  (başqası → `unknown`). Eyni token başqa hesabdadırsa oradan silinir (telefonda başqası daxil oldu). Hesabda ən çox 10 cihaz, ən köhnəsi düşür.
  Boş və ya boşluqlu token → `400 notifications.tokenInvalid`.
- `DELETE /api/users/me/fcm-token` `{ token }` → `204`. Yalnız öz hesabındakı token silinir. Mobil tətbiq çıxışda bunu yox, `POST auth/logout`-un `fcmToken` sahəsini işlədir (T-268).
- `/hubs/user` → `Notification` `{ notificationId, type }`: yeni bildiriş saxlandı (siyahı və banner üçün).
- Push (FCM HTTP v1, `notification` + `data`): `data` = `{ notificationId, type, link? }`. FCM açarı OpenBao-da yoxdursa
  `LoggingPushSender` yalnız loqa yazır. FCM tokeni tanımırsa (`UNREGISTERED` və s.) token hesabdan silinir; müvəqqəti xətada
  yalnız çatmayan cihaza təkrar göndərilir.

| `type` (plan 8.4) | Nə vaxt | `link` |
|---|---|---|
| `JobCompleted` | Qeydiyyatlı istifadəçinin sifarişi çap olundu | `neoprint://jobs/{jobId}` |
| `ScheduleDue` | Planlanmış çapın vaxtı çatdı (və ya xatırlatma) | `neoprint://schedules/{id}` |
| `ScheduleAutoCancelled` | Cavab verilmədi, ləğv olundu, pul balansa | `neoprint://schedules/{id}` |
| `RefundCompleted` | Pul qaytarıldı (planlanmış çapın ləğvi istisna) | `neoprint://wallet` |
| `JobInterruptedRefundOffer`, `KioskOutOfServiceRefundOffer` | Addım 7 (kiosk dayananda) | — |
| `FileShared` | Başqa istifadəçi fayl göndərdi (`{from}` — onun `NP-` id-si, `{name}`) | `neoprint://shares` |
| `ReferralRewarded` | Dəvət mükafatlandı: dəvət edənə (`{pages}`), bonus aldısa dəvət olunana | `neoprint://referral` / `neoprint://wallet` |
| `ExportReady`, `FileAutoDeleted` | Addım 5 / M6 (T-147) | — |

---

## Məxfilik (`User` token, Addım 5)

Plan 2.13; qərarlar `DECISIONS.md` (T-147).

- `POST /api/users/me/export` → `{ id, status, requestedAt, readyAt?, expiresAt?, sizeBytes, includesFiles, downloadUrl?, failureReason? }`.
  Arxiv arxa planda hazırlanır (`status`: `Preparing` → `Ready` / `Failed`, 24 saatdan sonra `Expired`); hazırlanan və ya hələ
  keçərli olan varsa yenisi yaranmır, o qayıdır. Hazır olanda `ExportReady` bildirişi (`neoprint://privacy/export`).
  ZIP: `README.txt`, `profile.json`, `payments.json`, `refunds.json`, `balance.json`, `orders.json`, `receipts/*.pdf`, `files.json`,
  `files/` (orijinal + versiyalar; ümumi ölçü `Privacy.ExportMaxMegabytes`-dan böyükdürsə yalnız `files.json`, `includesFiles: false`).
  Şifrə hash-i, token-lər, push token-ləri, provayder istinadları yoxdur.
- `GET /api/users/me/export` → sonuncu arxiv, yoxdursa `204`. `downloadUrl` yalnız `Ready` ikən: `api/exports/download?token=…`.
- `GET /api/exports/download?token=…` (**anonim**, sistem brauzeri üçün) → `application/zip`. Token HMAC-dır (açar
  `NEOPRINT_DATA_PROTECTION_KEY`-dən HKDF ilə), arxivin vaxtı bitənə qədər keçərlidir; saxta / vaxtı keçmiş → `404 privacy.exportLinkInvalid`.
- `GET /api/users/me/delete` → `{ blockers: { activePrints, scheduledPrints, uncollectedOrders, pendingRefunds, any }, balance, currency, bonusPages }`
  — silməyə nə mane olur və nə itəcək.
- `POST /api/users/me/delete` (`Idempotency-Key`) `{ password, confirmation }` → `204`. `confirmation` — `privacy.deleteWord`
  (az `SİL`, en `DELETE`, ru `УДАЛИТЬ`; böyük-kiçik hərf və İ/I fərq etmir). Mane varsa `409 privacy.deleteBlocked`, yanlış şifrə
  `400 privacy.deletePassword`, yanlış söz `400 privacy.deleteConfirmation`. Hesab dərhal bağlanır: email hash olur (həmin
  ünvanla dərhal yeni qeydiyyat mümkündür), ad, şifrə, push cihazları silinir, sessiyalar ləğv olunur, access token blok
  siyahısına düşür. `AccountDeletionJob` (10 dəq) `Privacy.AccountDeletionGraceHours` (24) keçəndən sonra faylları bütün
  provayderlərdən, arxivləri, bildirişləri silir; qəbzlərdən email, razılıqlardan IP / cihaz, müraciətlərdən mətn silinir.
  Ödəniş, refund, fiskal çek, qəbz və balans hərəkətləri anonim hesaba bağlı qalır.

---

## Sərf, servis tapşırıqları və anbar (Addım 7A, M6 — plan 2.15, 9.9)

Hamısı `Admin` token ilə; admin və operator panelləri eyni endpoint-ləri işlədir, fərq icazədədir. Kiosk əhatəsi
məhdud hesab yalnız öz kiosklarının alert və tapşırıqlarını görür — başqasınınkı üçün `404`.

### Xəbərdarlıq qaydaları və alert-lər

| Endpoint | İcazə | Qeyd |
|---|---|---|
| `GET /api/admin/supply-rules` | `supplies.view` | Hesabın görə bildiyi qaydalar — bütün kiosklarınkı və əhatəsindəki kioskun adı olanlar; əhatəsi məhdud hesaba `kioskIds`-də yalnız öz kioskları göstərilir (T-295): `{ id, name, isGlobal, kioskIds[], resource, resourceVariant, unit, warningThreshold, criticalThreshold, channels[], createServiceTask, taskPriority, isActive }` |
| `POST /api/admin/supply-rules` | `supply.rules.manage` | `Idempotency-Key`. `resource`: `PaperA4` / `PaperA3` / `Toner` / `Drum` / `WasteToner` / `Other`; `unit`: `Sheets` (yalnız kağız) / `Percent`; `kioskIds` boşdursa qlobal; `resourceVariant` — tonerin rəngi / adı (boşdursa hamısı); `channels`: `AdminPanel`, `OperatorPanel`, `Email`, `Telegram`. Yanlış qayda `400` (`supplyRules.thresholdsOrder`, `…unitPercentOnly`, `…percentTooHigh`, `…channelRequired` və s.); olmayan kiosk `404` |
| `PUT /api/admin/supply-rules/{id}` · `DELETE …/{id}` | `supply.rules.manage` | Dəyişiklikdən sonra bütün kiosklar dərhal yenidən qiymətləndirilir; audit `supplyRules.create / update / delete`. **Kiosk əhatəsi (T-295):** əhatəsi məhdud hesab yalnız bütün kioskları öz əhatəsində olan qaydanı yaradır / dəyişir / silir — qlobal qayda və ya əhatədən kənar kiosku da əhatə edən qayda `403 supplyRules.outsideScope`; heç bir kioskunu görmədiyi qayda `404`, əhatədən kənar kiosk `404` |
| `GET /api/admin/supply-alerts?active=true&kioskId=&page=&pageSize=` | `supplies.view` | Aktiv alert-lər (`active=false` — bağlananlar): `{ id, kioskId, kioskCode, resource, variant, unit, level: Warning \| Critical, value, active, raisedAt, levelSince, clearedAt, serviceTaskId, ruleId }`; əvvəl `Critical` |

**Qaydanın seçilməsi:** kiosk üçün qayda varsa qlobal qaydanı əvəz edir; rəng göstərən qayda göstərməyəndən üstündür.
**Səviyyə:** dəyər kritik həddən **kiçikdirsə** `Critical`, xəbərdarlıq həddindən kiçikdirsə `Warning` (200 vərəq "200-dən
aşağı" deyil). Kağız üçün dəyər kioskun sayğacıdır (`Percent` qaydasında — sayğac / tutum), toner və digərləri üçün
seçilmiş printerin son telemetriyası (24 saatdan köhnə oxunuş nəzərə alınmır və alert-i bağlamır).

`GET /api/admin/kiosks/{id}/supplies` cavabına əlavə olundu: `levels[]` (`{ resource, variant, name, percent, readAt }`),
`forecasts[]` (`{ resource, variant, unit, current, perDay, runsOutAt }` — son 14 günün çəkili ortası; `runsOutAt` sərf yoxdursa
və ya bir ildən uzaqdırsa `null`), `alerts[]` (aktiv alert-lər). `events[]`-də yeni növ: `Replaced` (`resource` = `Toner:<ad>`).

**İstismardan çıxan kiosk (T-263).** Cihazı ayrılan və ya söndürülən kioskun aktiv alert-ləri növbəti süpürgədə (5 dəqiqə)
bağlanır, qaydanın və ya proqnozun açdığı, hələ başlanmamış tapşırıqları `serviceTasks.reason.kioskOutOfService` səbəbi ilə
ləğv olunur; operatorun başladığı tapşırıq onun özünə qalır.

**Təyin edilməmiş sayğac (T-258).** Kiosk tutumla və 0 sayla yaranır; bu 0-ı heç kim saymayıb. İlk doldurma / sayma qeyd
olunana qədər `paper.{ölçü}.counted = false` (kiosk siyahısında `paperA4Counted = false`): belə lotok üçün alert və tapşırıq
açılmır, proqnoz verilmir, panel "Sayğac təyin edin" göstərir. İstənilən rejimdə (`Add` / `Full` / `Exact`, `Exact 0` daxil) bir
doldurma sayğacı həmişəlik təyin edir. Sifariş qaydası dəyişməyib: `Paper.BlockWhenInsufficient` açıqdırsa 0 vərəqli lotok
üçün sifariş `409 printJobs.notEnoughPaper` alır.

### Servis tapşırıqları

| Endpoint | İcazə | Qeyd |
|---|---|---|
| `GET /api/admin/service-tasks?status=&kioskId=&mine=&unassigned=&page=&pageSize=` | `service.tasks.view` | Əvvəl görüləcəklər, ən təcililər yuxarıda. `mine=true` — yalnız çağıranın tapşırıqları; `unassigned=true` — yalnız hovuzdakılar (heç kimə verilməyən, T-213). `{ id, kioskId, kioskCode, kioskName, type, priority, status, source, resource, variant, assignedTo, assignedToName, dueAt, notes, createdAt, assignedAt, startedAt, completedAt, escalatedAt, cancelReason, completion }` |
| `GET /api/admin/service-tasks/{id}` | `service.tasks.view` | |
| `POST /api/admin/service-tasks` | `service.tasks.manage` | `Idempotency-Key`. `{ kioskId, type, priority?, notes?, dueAt?, assignTo? }` — `assignTo` verilməsə sistem operator seçir |
| `PUT /api/admin/service-tasks/{id}` | `service.tasks.manage` | `{ priority, notes?, dueAt? }` — yalnız bitməmiş tapşırıq (`409 serviceTasks.notEditable`) |
| `POST /api/admin/service-tasks/{id}/assign` | `service.tasks.manage` | `{ assignTo }`; `null` — hovuza qaytarır. Hesab kioskun əhatəsində olmalı və `service.tasks.complete` icazəsi olmalıdır (`409 serviceTasks.assigneeCannot`); başlanmış tapşırıq üçün `409 serviceTasks.notAssignable` |
| `POST /api/admin/service-tasks/{id}/accept` | `service.tasks.complete` | "Qəbul et" (operator paneli): hovuzdakı tapşırıq çağıranın olur, hələ başlanmır (`Open → Assigned`). Öz tapşırığı üçün təkrar çağırış heç nə dəyişmir; başqasınınkı üçün `409 serviceTasks.notYours`; audit `serviceTasks.accept` |
| `POST /api/admin/service-tasks/{id}/start` | `service.tasks.complete` | "Başla". Hovuzdakı tapşırıq çağıranın olur; başqasının tapşırığı üçün `409 serviceTasks.notYours` |
| `POST /api/admin/service-tasks/{id}/complete` | `service.tasks.complete` | `Idempotency-Key`. `{ paper?, refillMode?: Add \| Full \| Exact, sheets?, inventoryItemId?, quantity?, note? }`. `RefillPaper` — kioskun sayğacı doldurulur (default `Full`, kağız ölçüsü tapşırıqdan); `ReplaceToner` / `ReplaceDrum` — `supply_events`-ə `Replaced` yazılır; `inventoryItemId` verilibsə anbardan `UsedAtKiosk` hərəkəti ilə çıxılır (çatmırsa `409 inventory.notEnough` və heç nə dəyişmir); `RefillPaper`-də `quantity` verilməyibsə vərəq artımından hesablanır, artım 0 olanda heç nə çıxılmır və `completion.quantity` boş qalır (T-520). Yalnız başlayan operator tamamlayır |
| `POST /api/admin/service-tasks/{id}/cancel` | `service.tasks.manage` | `{ reason }` — məcburi (`400`); tamamlanmış tapşırıq üçün `409`. Tapşırıq silinmir |
| `GET /api/admin/service-tasks/assignees?kioskId=` | `service.tasks.manage` | Tapşırığın kimə verilə biləcəyi (T-213): aktiv, kiosk əhatəsində, `service.tasks.complete` icazəsi olan hesablar — `{ id, fullName, operator, activeTasks }`; `operator = true` — tapşırığı icra edən, paylamayan hesab (sistemin özü yalnız bunlardan seçir), əvvəl onlar, sonra ən az məşğul olan. Əhatədən kənar kiosk `404` |
| `GET /api/admin/service-tasks/summary` | `service.tasks.view` | SLA göstəriciləri (T-213), hesabın kiosk əhatəsində: `{ open, overdue, unassigned, completedLastWeek, averageMinutes }` — görüləcək, müddəti keçən, hovuzda, son 7 gündə bitən və onların yaradılmadan bitənə qədər orta müddəti (dəqiqə; bitən yoxdursa sahə yoxdur) |

**Avtomatik tapşırıq:** qayda `createServiceTask = true` isə alert ilə birlikdə açılır (`source = AlertRule`); alert `Critical`
olanda prioritet `Critical`-a qalxır; proqnoz `Service.ForecastLeadHours` (24) içində bitmə göstərirsə hədd keçilməsə də
açılır (`source = Forecast`). Kiosk və material üzrə bitməmiş avtomatik tapşırıq **bir dənədir**. **Təyinat:** kioskun
əhatəsindəki, `service.tasks.complete` icazəsi olan və `service.tasks.manage` icazəsi **olmayan** aktiv hesablardan ən az
aktiv tapşırığı olan; yoxdursa hovuz — və sistemin açdığı belə tapşırıq üçün `service.tasks.manage` icazəsi olan, kioskun
əhatəsindəki hesablara (SuperAdmin daxil) bir dəfə "tapşırıq təyin edilməyib" emaili gedir (T-260). **Eskalasiya:** `Critical` tapşırıq `Service.TaskOverdueEscalationMinutes` (60) ərzində
başlanmasa `High` incident (`service-task-overdue:{id}`), başlananda / bitəndə / ləğv olunanda özü bağlanır. Səviyyə
tapşırıqsız bərpa olunsa (məs. admin paneldən doldurma) başlanmamış avtomatik tapşırıq ləğv olunur.

### Anbar

| Endpoint | İcazə | Qeyd |
|---|---|---|
| `GET /api/admin/inventory/items?includeInactive=&type=&printerModel=` | `inventory.view` | Azalanlar yuxarıda. `printerModel` — yalnız həmin printerə uyğun olanlar ("Toner dəyişdirildi" üçün). `{ id, sku, name, type, compatiblePrinterModels[], unit, sheetsPerUnit, minStock, stock, location, isActive, isLow, lowSince }` |
| `POST /api/admin/inventory/items` · `PUT …/items/{id}` | `inventory.manage` | `type`: `PaperA4Ream` / `PaperA3Ream` / `Toner` / `Drum` / `Other`; `sku` unikaldır (`409 inventory.skuTaken`). Material silinmir — `isActive = false`. **`unit` (T-323):** `ream` / `piece` / `box` / `pack` / `roll` kodu və ya anbarın öz sözü; rəqəmli vahid `400 inventory.unitInvalid`; köhnə sözlər ("bağlama", "ədəd", "пачка" …) kod kimi saxlanır və qaytarılır. **`initialStock`** (yalnız `POST`, ≥ 0): "Alış" hərəkəti kimi yazılır (qeyd `inventory.initialStock`, audit `inventory.movements.create`), minimumdan azdırsa incident dərhal açılır |
| `GET /api/admin/inventory/movements?itemId=&kioskId=&page=&pageSize=` | `inventory.view` | Yenilər yuxarıda; əhatəsi məhdud hesab kioskusuz hərəkətləri və öz kiosklarınınkını görür, əhatədən kənar `kioskId` — `404` (T-295): `{ id, itemId, itemName, type, quantity (işarəli), stockAfter, kioskId, taskId, by, at, note }` |
| `POST /api/admin/inventory/movements` | `inventory.manage` | `Idempotency-Key`. `{ itemId, type: Purchase \| IssueToOperator \| UsedAtKiosk \| Adjustment \| WriteOff, quantity, kioskId?, note? }`. `quantity` müsbətdir, yalnız `Adjustment`-də işarəlidir. Qalıq sıfırdan aşağı düşmür (`409 inventory.notEnough`); əhatədən kənar `kioskId` — `404` (T-295) |

| `POST /api/admin/inventory/items/{id}/take` | `operator.panel` | `Idempotency-Key`. `{ quantity, note? }` — "Özümə götürürəm": `IssueToOperator` hərəkəti **çağıranın öz adına** yazılır, qalıqdan çox götürmək olmur (`409 inventory.notEnough`). Anbardarın icazəsini (`inventory.manage`) tələb etmir, çünki yalnız çağıranın öz götürdüyünü qeyd edir |

`stock < minStock` olanda `High` incident açılır (`inventory-low:{id}`, kioska aid deyil — panel + email), qalıq qayıdanda özü
bağlanır; hərəkətdən dərhal sonra və saatda bir yoxlanılır.

### Operator paneli (Addım 7A, M7 — plan 8B)

Panelin öz iki sorğusu var — hər biri bütöv ekran üçün bir cavabdır (operator kioskun yanında, telefonla, zəif şəbəkədə
dayanır); qalan hər şey admin panelin endpoint-ləridir, eyni icazələrlə.

| Endpoint | İcazə | Qeyd |
|---|---|---|
| `GET /api/admin/operator/kiosks` | `operator.panel` | Hesabın əhatəsindəki hər kiosk üçün sağlamlıq kartı, diqqət tələb edənlər yuxarıda (`attention` azalan sıra ilə; sonra istismarda olanlar, sonra kod). `{ id, code, name, address, status, safeModeSince, lastHeartbeatAt, printer: { name, online, state, reasons[], lastError, readAt, stale }, paper: { A4: { capacity, current, lastRefillAt, counted } }, levels[], forecasts[], alerts[], queueLength, openIncidents, worstIncident, openTasks, attention }` |
| `GET /api/admin/operator/kiosks/{id}` | `operator.panel` | `{ kiosk: <kart>, telemetry: <GET …/telemetry cavabı>, incidents[] (açıq), tasks[] (bitməmiş) }`; əhatədən kənar kiosk üçün `404` |
| `POST /api/admin/kiosks/{id}/paper/refill` | `paper.refill` | Əvvəlki gövdəyə əlavə: `inventoryItemId?`, `quantity?` — anbardan çıxılan məhsul; `quantity` verilməyibsə **lotokun artdığı vərəqdən hesablanır** (T-520): `ceil(artım / sheetsPerUnit)` — açılmış bağlama tam sayılır, artım 0 olanda anbardan heç nə çıxılmır; məhsulda `sheetsPerUnit` yoxdursa 1. Məhsul minimumdan aşağı düşən kimi "Az qalıb" incident-i dərhal açılır (saatlıq işi gözləmir); doldurma ilə **eyni tranzaksiyada** `UsedAtKiosk` hərəkəti yazılır, qalıq çatmırsa heç biri baş vermir (`409`) |
| `POST /api/admin/kiosks/{id}/supplies/replaced` | `paper.refill` | `Idempotency-Key`. "Toner dəyişdirildi" (tapşırıqsız): `{ resource: Toner \| Drum \| WasteToner \| Other, variant?, inventoryItemId?, quantity?, note? }` — `supply_events`-ə `Replaced` (`Toner:<ad>`), anbardan `UsedAtKiosk`; kağız üçün `400 kiosks.supplyNotReplaceable`; audit `supplies.replaced`. Səviyyəni printer özü bildirir — alert o zaman bağlanır |

**Kartın hissələri icazəyə görədir:** hesabın oxuya bilmədiyi hissə rədd olunmur, boş gəlir — `supplies.view` yoxdursa
`paper`, `levels`, `forecasts`, `alerts` boşdur; `incidents.view` yoxdursa `openIncidents = 0`; `jobs.view` — `queueLength = 0`;
`service.tasks.view` — `openTasks = 0`; `printers.view` — `printer = null`.

**`attention`** (yalnız sıralama üçün): 100 — oflayn və ya təhlükəsiz rejim; 90 — `Critical` incident; 80 — `Critical`
alert; 70 — printer cavab vermir / səbəb bildirir; 60 — printer seçilməyib; 50 — `High` incident və ya `Warning` alert;
40 — sayğac təyin edilməyib; 30 — servisdə / dayandırılıb; 20 — `Medium` incident; 10 — açıq tapşırıq; 0 — heç nə.
İstismarda olmayan (`NotActivated`, `Disabled`) kiosk həmişə 0-dır.

### `/hubs/admin` hadisələri

`SupplyAlertRaised` (yeni alert və ya səviyyə dəyişdi) və `SupplyAlertCleared` — gövdə alert-in özü; `ServiceTaskAssigned`
(təyin olunan operatorun öz qrupuna da) və `ServiceTaskUpdated` — gövdə tapşırığın özü. Hamısı kioskun əhatəsinə görə gedir.

### Arxa plan işləri

| İş | Nə vaxt | Nə edir |
|---|---|---|
| `SupplyEvaluatorConsumer` | `SupplyLevelChanged` (hər kağız hərəkəti: çap, test çap, doldurma, sayma, tamamlanan tapşırıq) | Həmin kioskun sərfini qaydalarla qiymətləndirir |
| `supply-evaluator` | 5 dəqiqə | Bütün kiosklar (toner telemetriyası və dəyişən qaydalar üçün) |
| `supply-forecast` | saatda bir | Proqnoz tapşırıqları |
| `service-task-escalation` | 5 dəqiqə | Başlanmayan `Critical` tapşırıqlar |
| `inventory-low-stock` | saatda bir | Anbar minimumu |

## Arxa plan işləri və Hangfire paneli (Addım 7A, M11 — T-215)

### `GET /api/admin/monitoring`

`monitoring.view` (yalnız bütün kioskları görən hesab; T-477). Admin panelinin "Monitorinq" səhifəsi: API metrikaları
göndərirmi, Grafana harada açılır, "Əməliyyatlar" göstəriciləri son dəfə nə vaxt sayılıb. Parol və ya metrika qaytarmır
(Grafana-nın öz girişi var, `docs/MONITORING.md`).

```json
{ "metricsEnabled": true, "grafanaUrl": "https://grafana.<host>", "countedAt": "2026-11-27T13:21:00Z",
  "errorTrackingEnabled": true, "glitchTipUrl": "https://errors.<host>" }
```

`grafanaUrl` — `Monitoring__GrafanaUrl`; http(s) ünvanı deyilsə və ya qurulmayıbsa `null`. `metricsEnabled` —
`Monitoring__OtlpEndpoint` qurulub. `countedAt` — metrikalar sönülüdürsə və ya hələ sayılmayıbsa `null`. `errorTrackingEnabled` — API xətalarını GlitchTip-ə
göndərir (T-478). `glitchTipUrl` — `Monitoring__GlitchTipUrl`.

### `POST /api/admin/monitoring/test-error`

`monitoring.view` (T-478). API GlitchTip-ə bir sınaq xətası göndərir (`MonitoringTestException`) və onun id-sini qaytarır:
`{ "eventId": "0e0e73ec…" }`. Xəta izləmə sönülüdürsə: `409`, `monitoring.errorTrackingOff`.

### `GET /api/error-tracking/{client}`

Anonim (T-478). `client`: `admin`, `mobile`, `kiosk` (başqası → `404`; API-nin öz DSN-i verilmir). Klient
işlənməmiş xətalarını hara göndərəcəyini buradan öyrənir:
`{ "dsn": "https://<açar>@errors.<host>/3", "environment": "Development" }`. Xəta izləmə sönülüdürsə və ya DSN
düzgün ünvan deyilsə, `dsn` olmur. DSN gizli məlumat deyil: klientə yalnız öz GlitchTip layihəsinə xəta göndərməyə
imkan verir. 5 dəqiqə keşlənir.

### `GET /api/admin/system/jobs`

`system.jobs.view` + bütün kioskları görən hesab (əhatəsi məhdud hesab → `403`). Hər yoxlamanın son qaçışı
(`runs`, açar: `dead-letters`, `file-cleanup`, `wallet-ledger`, `payment-consistency`; heç işləməyən yoxdur)
və atılan kiosk analitika hadisələri.

```json
{
  "runs": {
    "dead-letters": { "startedAt": "…", "finishedAt": "…", "dryRun": false, "succeeded": true,
                      "counts": { "queues": 31, "messages": 1 }, "findings": [],
                      "queues": [ { "name": "receipt-consumer_error", "messages": 1, "oldestAt": "…" } ] },
    "file-cleanup": { "dryRun": true, "counts": { "examined": 40, "deleted": 2, "deletedBytes": 2048, "protected": 3, "recent": 1, "failed": 0 },
                      "findings": [ { "kind": "wouldDelete", "ref": "files/…/print-v1.pdf", "amount": 1024 } ] },
    "wallet-ledger": { "counts": { "checked": 12, "mismatches": 1 },
                       "findings": [ { "kind": "walletMismatch", "ref": "<userId>", "amount": 5.00, "other": 0.00, "label": "NP-ABC123" } ] },
    "payment-consistency": { "counts": { "payments": 9, "paidNotPrinted": 1, "refundWithoutLedger": 0, "walletPaymentWithoutLedger": 0, "paidWithoutFiscal": 0 } }
  },
  "analytics": { "today": 4, "week": 9, "kiosks": [ { "kioskId": "…", "kioskCode": "KSK-9002", "today": 4, "week": 9, "lastUnknownName": "brand_new_thing" } ] }
}
```

Yoxlamalar (Hangfire; hamısı tapır, heç nəyi düzəltmir; incident hər səbəb üçün açıq qaldıqca bir dəfə, audit — açılanda):

| İş | Nə vaxt | Tapıntı → incident |
|---|---|---|
| `dead-letter-monitor` | 5 dəq | `*_error` / `*_skipped` növbəsində mesaj → `High` (`dead-letter:{növbə}`), növbə boşalanda sistem bağlayır. Ən köhnə mesajın yaşı `MT-Fault-Timestamp`-dən (mesaj yerinə qaytarılır, məzmunu oxunmur) |
| `file-cleanup` | saatlıq `:41` | incident yoxdur; `docs/DATA_RETENTION.md` — qaydalar |
| `wallet-ledger-reconciliation` | gündəlik 04:00 | ledger cəmi ≠ `Balance` / bonus → `Critical` (`wallet-mismatch:{user}`), audit `reconciliation.walletMismatch` |
| `payment-consistency` | saatlıq `:51`, son 30 gün | `paidNotPrinted` (uğurlu ödəniş, sifariş Cancelled / Expired, refund yoxdur, 1 saatdan çox) — `Critical`; `refundWithoutLedger` (balansa / bonusa refund `Succeeded`, ledger sətri yoxdur) — `Critical`; `walletPaymentWithoutLedger` (balansdan / bonusla ödəniş, ledger-də çıxılma yoxdur) — `Critical`; `paidWithoutFiscal` (pul hissəsi olan çap ödənişi və ya `OnTopUp` rejimində balans artırılması, `Fiscal.MaxPendingMinutes`-dən sonra çeki yoxdur; `Fiscal.Enabled = false` olanda yoxlanmır) — `High`. Audit `reconciliation.{növ}` |

### `POST /api/admin/hangfire-session` → Hangfire paneli `/api/admin/hangfire`

`system.jobs.view` + **SuperAdmin** rolu (başqası → `403`). Cavab `204` və cookie `neoprint_hangfire`: ASP.NET
data protection ilə qorunan hesab id-si, 30 dəqiqə, `Path=/api/admin/hangfire`, `HttpOnly`, `SameSite=Strict`,
Development-dən başqa yerdə `Secure`. Audit: `hangfire.opened` (kim, IP). Panel hər sorğuda hesabın aktiv və
SuperAdmin olduğunu yenidən yoxlayır (rol alınsa və ya hesab söndürülsə panel dərhal bağlanır). Production-da da tam
idarə (işə sal, yenidən növbəyə qoy, sil); hər vəziyyət dəyişən əməliyyat audit-dədir: `hangfire.action` — obyekt id-si
işin adı / id-si, "sonra" — panelin əməliyyat yolu (`/recurring/trigger`). Panelin formaları antiforgery ilə qorunur.

## Pilot hesabatı (`/api/admin/analytics`, Addım 7A, M10 — T-214)

Plan 2.17. Hər iki endpoint `analytics.view` tələb edir; əhatəsi məhdud hesab yalnız öz
kiosklarının rəqəmlərini görür.

### `GET /api/admin/analytics/pilot?from=&to=&kioskId=`

Bakı günləri (`yyyy-MM-dd`, ikisi də daxil, ən çox 366 gün; gələcək gün → `400 analytics.periodInFuture`).
`kioskId` hesabın görmədiyi kioskdursa `404 notFound.kiosk`. Keçmiş günlər `analytics_days`-dən
(saatlıq `AnalyticsRollupJob`), bu gün isə sorğu anında eyni qaydalarla hesablanır.

```json
{
  "from": "2026-10-04", "to": "2026-10-17", "kioskId": "…", "currency": "AZN",
  "computedAt": "2026-10-17T14:10:45Z",
  "totals": { "visits": 7, "orders": 5, "printsSucceeded": 2, "printsFailed": 1, "cancelled": 3,
              "refunds": 2, "refunded": 0.40, "sales": 0.60, "net": 0.20, "averagePrintSeconds": 60,
              "paperSheets": 4, "testSheets": 0, "tonerReplaced": 0,
              "paymentsStarted": 4, "paymentsSucceeded": 3, "incidents": 1 },
  "funnel": [ { "step": "selected", "count": 6 }, { "step": "previewed", "count": 5, "loss": 16.7 }, … ],
  "formats": [ { "format": "pdf", "selected": 3, "failed": 0, "share": 50 } ],
  "appFormats": [ … ],
  "paymentFailures": [ { "key": "payments.declined", "text": "Bank ödənişi rədd etdi.", "count": 1 } ],
  "methods": [ { "method": "BankQr", "started": 4, "succeeded": 3 } ],
  "abandoned": [ { "key": "Browse", "count": 2 } ],
  "conversionErrors": [ { "key": "pdf.damaged", "text": "…", "count": 1 } ],
  "printErrors": [ { "key": "printer.paperJam", "text": "…", "count": 1 } ],
  "refundReasons": [ { "key": "SystemError", "count": 1 } ],
  "paper": [ { "key": "A4", "count": 4 } ],
  "toner": [ { "key": "Black Toner", "count": 3 } ],
  "incidents": [ { "key": "Critical", "count": 1 } ],
  "days": [ { "day": "2026-10-17", "live": true, "visits": 7, "orders": 5, "printsSucceeded": 2,
              "printsFailed": 1, "net": 0.20, "paperSheets": 4, "incidents": 1 } ]
}
```

- **Funnel** (`step`: `selected`, `previewed`, `options`, `paymentScreen`, `paid`, `printing`, `printed`):
  fləşkadan başlayan ziyarətlər, sessiyası ilə; ziyarət başladığı gündə sayılır; hər addım əvvəlkindən
  keçməyi tələb edir. İlk üç addım kiosk hadisələrindən (`file_selected` / `conversion_failed`,
  `screen_view Options`, `order_placed`), sonrakılar sifarişin özündən (`PaidAt` / `PaymentSkipped`,
  `StartedAt`, `Completed`). `loss` — əvvəlki addımdan düşənlərin faizi.
- **Pul, refund, çap, ləğv, sərf, incident** analitika hadisələrindən deyil, mənbə qeydlərindən:
  `payments` (gəlir gəlir hesabatı ilə eyni qayda — çap ödənişinin pul hissəsi `PaidAt` günündə;
  ödəniş cəhdi və xətası `CreatedAt` günündə, səbəb `FailureReason` açarı, vaxtı bitən —
  `analytics.paymentExpired`), `refunds` (`Succeeded`, `CompletedAt`), `print_attempts`
  (`Completed` / `Interrupted` + `ErrorCode`; müddət `FinishedAt − StartedAt`), `state_transitions`
  (sifariş → `Cancelled`), `supply_events` (`JobPrinted`, `TestPrint`, kağızdan başqa `Replaced`),
  seçilmiş printerin səviyyələri (`printer_telemetry`, düşmələrin cəmi, faiz bəndi), `incidents`.
- `text` — serverin mətninin ilk cümləsi (oxucunun dilində); açarın mətni yoxdursa sahə yoxdur.
- `appFormats` — tətbiqdən yüklənən fayllar (`files`, kioskdan asılı deyil): yalnız bütün kioskları
  görən hesaba və kiosk seçilməyəndə.

### `POST /api/admin/analytics/pilot/rebuild`

`{ "from": "2026-10-01", "to": "2026-10-16" }` → `200 { "from", "to", "days" }`. Hesabın görə bildiyi
kioskların günlərini mənbədən yenidən hesablayır və `analytics_days`-ə üstündən yazır — təkrar
işlətmək rəqəmi dəyişmir. `Analytics.RetentionDays`-dən köhnə gün → `400 analytics.rebuildTooOld`.
Audit: `analytics.rebuilt`.

`AnalyticsRollupJob` (Hangfire, hər saat `:23`, API başlayanda bir dəfə də): son 8 günü (kiosk
hadisəsi 7 gün gecikə bilər) və hadisələri hələ saxlanılan, sənədi olmayan köhnə günləri (bir qaçışda
ən çox 31 gün) hesablayır.

## Audit jurnalı (`/api/admin/audit-logs`, Addım 7A, M9 — T-213)

`GET /api/admin/audit-logs?action=&entityType=&entityId=&adminUserId=&actorType=&from=&to=&correlationId=&page=&pageSize=` — `audit.view`.
Ən yenilər əvvəl: `{ items: [ { id, at, adminUserId, adminName, actorType, action, entityType, entityId, before, after, ip, reason, correlationId } ], total, page, pageSize }`.
`action` prefiksdir (`kiosks.` — bütün kiosk əməliyyatları); `actorType`: `Admin` / `Kiosk` / `System` / `User`; `from` > `to` → `400 audit.rangeInvalid`; `pageSize` ən çox 200.
Kiosk əhatəsi məhdud hesab yalnız öz kiosklarına aid sətirləri görür (`entityType = Kiosk`, `entityId` əhatədə) — hesablar, qiymətlər, tənzimləmələr haqqında sətirlər ona göstərilmir. `before` / `after` yazıldığı kimi qaytarılır (JSON və ya sadə dəyər); panel JSON-u sahə-sahə müqayisə edir.

## Buraxılışlar və yayımlar (Addım 7B, M16 — T-317, plan 7.12)

Hamısı **qlobal** resursdur: `releases.view` / `releases.manage` `Permissions.GlobalOnly`-dədir — kiosk əhatəsi məhdud hesab rolundan asılı olmayaraq `403` alır (T-311). Server yalnız öz açar dəstinin paketini qəbul edir: `Releases__KeySet` = `production` (standart) və ya `staging` (dev stack, test serveri); başqa dəyər API-ni başlatmır (`docs/RELEASE_SIGNING.md` §0).

| Endpoint | İcazə | Nə edir |
|---|---|---|
| `GET /api/admin/releases` | `releases.view` | `{ keySet, trustedKeys, releases[], rollouts[] }` — serverin dəsti və açar sayı, buraxılışlar (komponent, platforma, dəst, versiya, kanal, ölçü, SHA-256, `keyId`, commit, geri çəkilmə, neçə kioskda quraşdırılıb), yayımlar (hədəf, status, əhatə) |
| `POST /api/admin/releases` | `releases.manage` | `multipart/form-data`: `package`, `manifest` (`manifest.json`), `signature` (`.sig`), `channel` (`Pilot` standart / `Stable`). İmza kioskun yoxladığı kimi yoxlanılır (açar → imza → manifest → dəst); paket storage-a yazılarkən hash-lənir, ölçü / SHA-256 manifestə uyğun deyilsə silinir. Rədd: `400` — `errors.signature` (`releases.refused.unknownKey` / `badSignature` / `wrongTarget` / `malformedSignature`), `errors.manifest` (`malformedManifest`), `errors.package` (`packageMismatch`, `fileNameMismatch`). Eyni paket təkrar — eyni buraxılış; eyni versiya, başqa paket — `409 releases.versionTaken`. Limit 250 MB (`Releases__MaxPackageMb`). Forma action-un içində oxunur ki, icazə content-type-dan əvvəl yoxlansın |
| `POST /api/admin/releases/{id}/promote` | `releases.manage` | `Pilot → Stable` (təkrar — dəyişiklik yoxdur) |
| `POST /api/admin/releases/{id}/withdraw` | `releases.manage` | `{ reason }` (3–500): heç bir kioska təklif olunmur, yayımları `RolledBack`, bütün kiosklara `UpdateAvailable` |
| `POST /api/admin/rollouts` | `releases.manage` | `{ releaseId, target: All\|Kiosks\|Percent\|Channel, kioskIds?, percent?, channel?, urgent? }` — `urgent` (T-321): təcili / təhlükəsizlik, kiosk yeniləmə pəncərəsini gözləmir (boş anı yenə gözləyir). Pilot buraxılışı yalnız `Kiosks` və ya `Channel=Pilot` — əks halda `409 rollouts.pilotOnly`. `Percent`: kiosk + yayım id-sinin SHA-256-sından 0–99 yer — eyni kiosk həmişə eyni yerdədir. Çatdığı kiosklara `UpdateAvailable` |
| `POST /api/admin/rollouts/{id}/pause\|resume\|complete\|rollback` | `releases.manage` | `STATE_MACHINES.md` "Release rollout"; təkrar basış — dəyişiklik yoxdur; geri çəkilmiş buraxılışın yayımı davam etmir (`409`) |
| `GET /api/admin/kiosks/versions` | `releases.view` | Hər kiosk: platforma (`win-x64` / `linux-x64`), kanal, UI / Agent / provisioning versiyası, hər komponentin son yeniləmə vəziyyəti (mesajı ilə), təklif olunanlar, son siqnal; `supported` — kiosk tətbiqi backend-in dəstəklədiyi ən köhnə versiyadan (`minSupportedVersion`) köhnədirsə `false`, versiya bilinmirsə yoxdur (T-492) |
| `PUT /api/admin/kiosks/{id}/update-channel` | `releases.manage` | `{ channel: Pilot\|Stable }` |
| `GET /api/admin/kiosks/{id}/update` | `kiosks.view` | Kiosk detalının "Yeniləmə" tabı (T-326) — **kiosk əhatəsinə tabedir** (əhatəsi məhdud hesab öz kioskunu görür, başqası `404`): `{ kioskId, platform, channel, hasDevice, lastHeartbeatAt, maxIdleWaitMinutes, components[{ component, running, target, state }], history[] (son 50, yenidən köhnəyə), skipped[{ component, version, at }] }` |
| `POST /api/admin/kiosks/{id}/update-now` · `rollback-version` · `reapply-provisioning` | `kiosks.commands.update` | Agent əmrləri (`UpdateNow`, `RollbackVersion`, `ReapplyProvisioning`); gövdə `{ reason }` **məcburidir** (3–500, T-326) — yoxdursa `400 kioskCommands.reasonRequired` (kiosk əhatəsi yoxlanandan sonra); kiosk əhatəsinə tabedir (başqa kiosk — `404`); açıq eyni əmr varsa o qaytarılır; səbəb əmrdə (`reason`, yalnız paneldə — kioska getmir) və audit-də |
| `POST /api/admin/kiosks/{id}/restart-agent` | `kiosks.commands.restart` | `RestartAgent`, eyni qayda (səbəb məcburi) |
| `POST /api/admin/kiosks/{id}/upload-logs` | `kiosks.logs.download` | `UploadLogs`, eyni qayda (səbəb məcburi) |
| `GET /api/admin/kiosks/{id}/logs` | `kiosks.logs.download` | Kioskun yüklədiyi loglar, yenidən köhnəyə (50): `{ id, commandId, size, lines, redacted, createdAt, expiresAt }`; kiosk əhatəsinə tabe (T-321) |
| `GET /api/admin/kiosks/{id}/logs/{logId}` | `kiosks.logs.download` | Log faylı (`application/gzip`, `{kod}-{vaxt}.log.gz`); endirmə audit-ə yazılır |

**Kiosk (Kiosk token):**

| Endpoint | Nə edir |
|---|---|
| `GET /api/kiosks/me/update` | `{ platform, keySet, offers[], withdrawn[] }` (təklifdə `urgent`, T-321) — hər komponent üçün kioskun aktiv yayımla çatdığı ən yeni, geri çəkilməmiş, serverin dəstindən buraxılış: `manifest` və `signature` **imzalanmış baytların özü** (UTF-8 mətn), `size`, `download` (`api/releases/{id}/download`); `withdrawn` — platformanın geri çəkilmiş paketlərinin SHA-256-ları |
| `GET /api/kiosks/me/branding/image` | Ana ekranın şəkli (T-387): kioskun özününkü, yoxdursa default-unku; heç biri yoxdursa `404`, `nosniff`. Konfiqurasiyada (`GET kiosks/me/config`) `branding: { texts: { açar: { az, en, ru } }, imageVersion }` — mətn kioskun özününkü, yoxdursa default-unku; açar yoxdursa kiosk öz mətnini göstərir; `imageVersion` dəyişəndə kiosk şəkli yenidən yükləyir |
| `POST /api/kiosks/me/operator-logins` | Kioskun admin küncü (T-392): bir dəfəlik QR → `{ id, qr: "neoprint://kiosk-login/{kod}", expiresAt }` (2 dəqiqə). Kioskda heç bir operator secret-i saxlanmır |
| `GET /api/kiosks/me/operator-logins/{id}` | `{ id, status: Pending / Approved / Ended / Expired, operatorName, expiresAt, canSelectPrinter, canChangeQueue, canPause }` — icazələr operatorun **indiki** hesabından (`printers.select`, `kiosks.limits.manage`, `kiosks.commands.pause`) və kiosk əhatəsindən; başqa kioskun girişi — `404` |
| `POST /api/kiosks/me/operator-logins/{id}/actions` | `{ action: SelectPrinter / SetQueueLimit / Pause / Resume, printer?, limit? }` → `204`. Panelin öz əmrləri operatorun adından işləyir (eyni yoxlama, eyni audit: `kiosks.queue-limit`, printer seçimi, pauza). Təsdiqlənməyib / vaxtı keçib / bağlanıb — `409 operatorLogin.expired`; icazə yoxdur — `409 operatorLogin.notAllowed`; növbə sayı 3 və ya 5 deyil — `400` |
| `POST /api/kiosks/me/operator-logins/{id}/end` | Menyu bağlandı → `204`; bundan sonra operatorun adından heç nə edilmir |
| `POST /api/admin/operator/kiosk-logins/approve` | `operator.panel`. `{ code }` (QR-ın mətni və ya kod) → `{ kioskId, kioskCode, kioskName }`; menyu 15 dəqiqə operatorun adından açılır. Audit: `kiosks.operator-login`. Kiosk operatorun əhatəsində deyil və ya kod yoxdur — `404 notFound.operatorLogin`; QR artıq oxunub / vaxtı keçib — `409 operatorLogin.expired` |
| `GET /api/releases/{id}/download` | Paket — yalnız bu kioska indi təklif olunursa; əks halda `404 notFound.release`. `Range: bytes=N-` (T-321) — yarımçıq endirmə davam edir: `206` + `Content-Range`; başqa forma və ya ölçüdən böyük `N` — `416` |
| `POST /api/kiosks/me/update-status` | `{ component, version, status, messageKey? }` — `STATE_MACHINES.md` "Update" (M17-də `WaitingForIdle`, `Draining` əlavə olundu); versiya SemVer deyilsə `400`; kataloqda olmayan `messageKey` saxlanmır; `204`. `Failed` / `RolledBack` → High incident `UpdateFailed` (kiosk + komponent + versiya + status ilə bir dəfə; `messageKey = updates.rolledBackByAdmin` istisna). `RolledBack` versiya həmin kioska bir daha təklif olunmur — admin "İndi yenilə" (`update-now`) siyahını təmizləyir. **Paket yoxlamadan keçməyibsə** (`Failed` + `updates.signatureRefused` / `packageMismatch` / `refused.wrongTarget` / `refused.malformedManifest`, T-326) — `UpdateFailed` deyil, High **`UpdatePackageRejected`**: kiosk + buraxılış (bu serverdə belə buraxılış yoxdursa — bir "naməlum") + səbəb üzrə bir açıq incident, təkrar hesabat sayğacı (`occurrences`, `lastSeenAt`) artırır; bir kiosk üçün saatda birdən çox email getmir (sonrakılar `quiet` — yalnız panel); buraxılış həmin kioska bir daha təklif olunmur ("İndi yenilə"yə qədər) |
| `POST /api/kiosks/me/logs?commandId=` | Gövdə: gzip sıxılmış mətn sətirləri, ən çox `Logs.MaxUploadMb` (standart 10, sıxılmış) — artığı `413 kioskLogs.tooLarge`, gzip deyilsə `400 kioskLogs.notGzip`, açılmış ölçü 20 qatdan çox — `413`. Backend hər sətri yenidən təmizləyir (`LogRedactor`: token, şifrə, açar, şəxsi QR, telefon, e-poçt, uzun kodlanmış bloklar), şifrəli storage-da `Logs.RetentionDays` (standart 30) saxlayır, sonra gündəlik `kiosk-logs-purge` işi silir (T-321) |
| `POST /api/kiosks/heartbeat` | əlavə `provisioningVersion` sahəsi; T-448: `sleepingUntil` (gecə yuxusu, yuxarıda) |
| `GET /api/kiosks/me/config` | əlavə `update { window, checkIntervalMinutes, healthTimeoutMinutes, keepVersions, maxIdleWaitMinutes, maxLogUploadMb }` (T-321); T-448: `sleep { enabled, window, afterIdleMinutes }` |
| `GET /api/admin/kiosks`, `GET /api/admin/kiosks/{id}` | T-448: əlavə `sleepingUntil` — kiosk gecə yuxusundadır, bu vaxt oyanır; oyaqdırsa `null` |

**`/hubs/kiosk`:** `UpdateAvailable { kioskId }` (hamıya — `Guid.Empty`). **`/hubs/admin`** (`releases.view` olanlara): `ReleasesChanged`, `KioskUpdateReported` (kiosk versiyası görünüşü); kioskun özünü görənlərə (kiosk əhatəsi, T-326): `KioskUpdateChanged { kioskId }`. `GET /api/admin/releases`-də hər yayımda `progress { installed, ready, updating, rolledBack, failed, notes }` — yayımın çatdığı kiosklar bu versiyaya görə; `notes` (T-361) — hələ quraşdırmamış və səbəb bildirmiş kiosklar, ən çox 10: `{ kioskId, kioskCode, status, message }` (məs. `WaitingForIdle` + "Printerdə çap olunan iş var…"). Incident görünüşündə `occurrences`, `lastSeenAt`.

## Hələ mövcud olmayan endpoint-lər

Planın Bölmə 6-dakı siyahısından bunlar sonrakı addımlardadır: skan və paylaşım (Addım 6), telemetriya, incident səhifəsi və operator paneli (Addım 7). Addım 4-ün ödəniş,
refund, wallet, fiskal çek, qəbz, promokod, istifadəçi hub-ı və admin pul səhifələri yuxarıdakı bölmələrdədir.

Addım 2-nin bütün endpoint-ləri (fayllar, redaktə və versiyalar, səhifə
şəkilləri, formatlar, storage provayderləri və sinxronizasiya, kiosk idarəsi,
qiymət profilləri və `pricing/quote`) yuxarıdakı bölmələrdədir.

## Kiosk kamerası — fayl serveri (T-485)

| Endpoint | Nə edir |
|---|---|
| `POST /api/kiosks/me/camera/segments?start={UTC}&seconds={1–120}` | Kiosk token-i. Gövdə — kioskun şifrələdiyi dəqiqə (`application/octet-stream`, ≤ 64 MB). Backend başlığı yoxlayır (`NPCAM1`, özünün kamera açarı), faylı olduğu kimi seçilmiş provayderin Files bucket-inə yazır (`camera/{kioskId}/{yyyy}/{MM}/{dd}/…npcam`), `camera_segments`-ə qeyd edir. → `200` `{ id, start, end, bytes, expiresAt, alreadyStored }`; eyni dəqiqə (kiosk + `start`) təkrar göndəriləndə heç nə yazılmır, `alreadyStored: true`. `409`: `camera.archiveOff` (bu kiosk serverə yazmır), `camera.segmentInvalid` (vaxt son 32 gündən kənar və ya gələcəkdə, forma / açar tanınmır), `camera.segmentTooLarge` |
| `PUT /api/admin/kiosks/{id}/camera-archive` | `storage.manage`. `{ "target": null \| "off" \| "<provayder id>" }` — `null` ümumi ayarı (`Camera.ArchiveProvider`) izləyir, `off` — yalnız kioskun diski. Audit: `kiosks.camera-archive`. Kiosk detalında `cameraArchive` |

Ayarlar: `Camera.ArchiveProvider` (boş və ya provayder id-si), `Camera.ArchiveRetentionDays` (30, 1–365). Vaxtı keçənləri saatlıq Hangfire işi (`camera-archive-purge`) silir. Telemetriyada `camera.unsent`, `camera.lastSentAt`.

## Kiosk kamerası — paneldən baxış (T-483)

Hamısı `camera.view` icazəsi ilə və yalnız hesabın gördüyü kiosk üçün (görmədiyi kiosk — `404 notFound.kiosk`). Kameranı `kiosk_camera` funksiya açarı açır; söndürülübsə canlı baxış və kioskdan istəmək `409 camera.off`. Hər baxış audit-ə yazılır: `camera.live.view`, `camera.footage.request`, `camera.footage.view` (dəqiqənin başlanğıcı ilə).

| Endpoint | Nə edir |
|---|---|
| `GET /api/admin/kiosks/{id}/camera/footage?from={UTC}&to={UTC}` | Aralığın (ən çox 1 gün) serverdəki dəqiqələri, köhnədən yeniyə: `{ cameraOn, minutes: [{ id, start, end, bytes, fetched, expiresAt }], request }`. `fetched: true` — kioskdan istənib, 24 saat qalır; `false` — fayl serverindən (T-485). `request` — bu aralığa toxunan ən son sorğu (`{ id, from, to, status: Pending \| Delivered, delivered, createdAt, deliveredAt }`) və ya `null`. `400 camera.footageSpan` |
| `POST /api/admin/kiosks/{id}/camera/footage/requests` | `{ from, to }` (ən çox 1 saat, son 32 gün). `footage` cavabındakı `request` yalnız aralığı bütöv əhatə edən ən yeni sorğudur (T-509). Kioskdan aralığın dəqiqələrini istəyir: `camera_requests`-ə yazılır, hub-la `CameraFootageRequested`. Eyni aralıq üçün açıq sorğu varsa həmin sorğu qaytarılır. → `CameraRequestView` |
| `GET /api/admin/kiosks/{id}/camera/footage/{minuteId}` | Bir dəqiqə `video/mp4` kimi (Range dəstəklənir). Backend şifrəli faylı açır və müvəqqəti, bağlananda silinən fayla yazır, açıq görüntü saxlanmır. `409 camera.minuteUnreadable`, `404 notFound.cameraMinute` |
| `POST /api/admin/kiosks/{id}/camera/live` | Canlı baxış başlayır: Redis-də "baxılır" işarəsi (20 san), hub-la `CameraLiveRequested`. → `{ live: true }` |
| `GET /api/admin/kiosks/{id}/camera/live/frame` | Son kadr (`image/jpeg`, başlıq `X-Frame-At`). Son 10 saniyədə kadr yoxdursa `204`. `?after=<X-Frame-At>` ilə ondan yeni kadr yoxdursa da `204` (T-501): panel 100 ms-dən bir soruşur, eyni kadrı iki dəfə endirmir. Hər sorğu "baxılır" işarəsini 20 saniyə uzadır: panel bağlananda kiosk özü dayanır |
| `GET /api/admin/kiosks/{id}/camera/live/video?stream=&after=` | Canlı video (T-507), `video/mp4` (fragmentli). `stream` / `after` yoxdursa və ya kiosk yeni axın başladıbsa: başlıq + ən təzə fraqment, `X-Live-Header: 1`. Əks halda `after`-dən sonrakı fraqmentlər, `X-Live-Header: 0`. Başlıqlar: `X-Live-Stream`, `X-Live-Sequence` (son fraqment), `X-Frame-At`. Yeni heç nə yoxdursa `204`. Sorğu "baxılır" işarəsini uzadır |
| `DELETE /api/admin/kiosks/{id}/camera/live` | Baxış dayanır, son kadr və video silinir. `204` |
| `GET /api/kiosks/me/camera/requests` | Kiosk token-i. Kioskun cavab vermədiyi sorğular (24 saat ərzində): `[{ id, from, to, … }]` |
| `POST /api/kiosks/me/camera/requests/{requestId}/minutes?start={UTC}&seconds={1–120}` | Sorğulanan aralığın bir dəqiqəsi, şifrələnmiş halda (`segments` ilə eyni yoxlama). Əsas saxlama provayderinə yazılır, `fetched: true`, 24 saat qalır. Aralıqdan kənar və ya vaxtı keçmiş sorğu — `409 camera.segmentInvalid`. Eyni dəqiqə artıq serverdədirsə `alreadyStored: true` |
| `POST /api/kiosks/me/camera/requests/{requestId}/done` | `{ minutes }` — kiosk aralıqdan nə tapdısa göndərdi. Sorğu `Delivered` olur (təkrar cavab heç nəyi dəyişmir) |
| `POST /api/kiosks/me/camera/live/video?stream={guid}&sequence={n}` | Kiosk token-i (T-507). `sequence` yoxdursa gövdə axının başlığıdır (`ftyp` ilə başlayır, ≤ 64 KB), varsa bir fraqment (`moof` ilə başlayır, ≤ 4 MB). Başqa cür `409 camera.frameInvalid`. Kimsə baxmırsa heç nə saxlanmır. → `{ live, needHeader }`: `needHeader: true` olanda backend-də bu axının başlığı yoxdur və kiosk onu yenidən göndərir |
| `POST /api/kiosks/me/camera/live` | Kiosk token-i (köhnə kiosk versiyaları, T-483). Gövdə — bir JPEG (≤ 1 MB, `FF D8 FF` ilə başlamalıdır, yoxsa `409 camera.frameInvalid`). Kimsə baxırsa Redis-də 10 saniyəlik son kadr olur. → `{ live }`: `false` olanda kiosk göndərməyi dayandırır |
| `POST /api/kiosks/me/phone-uploads` | Kiosk token-i (T-504, `docs/PHONE_UPLOAD.md`). Kioskun QR-ı üçün sessiya açır; bu kioskun əvvəlki açıq sessiyaları bağlanır. → `{ id, token, url, expiresAt, maxFiles, maxBytes }`. `token` yalnız bu cavabdadır, backend onun SHA-256-ını saxlayır. Bayraq `kiosk_phone_upload` bağlıdırsa `404 features.unavailable` |
| `GET /api/kiosks/me/phone-uploads/{id}` | Kiosk token-i. Sessiyanın vəziyyəti (`Open` / `Sent` / `Closed`) və faylları `{ id, name, extension, size }` |
| `GET /api/kiosks/me/phone-uploads/{id}/files/{fileId}` | Kiosk token-i. Göndərilmiş fayl, deşifrə olunmuş. Yalnız `Sent`-də, yoxsa `409 phoneUpload.gone` |
| `DELETE /api/kiosks/me/phone-uploads/{id}` | Kiosk token-i. Kiosk faylları aldı, QR ekranından çıxdı və ya ləğv etdi: link ölür, fayllar silinir. Təkrar çağırış zərərsizdir → `204` |
| `GET /api/phone-uploads/{token}` | **Login-siz** (telefonun səhifəsi), `phone-upload` limiti (IP üzrə 10 dəqiqədə 120). Açıq sessiyanın limitləri və faylları. Bağlı, göndərilmiş, vaxtı bitmiş və ya naməlum açar: `409 phoneUpload.gone`. Kiosk barədə heç nə qaytarmır |
| `POST /api/phone-uploads/{token}/files` | Login-siz. Multipart, bir fayl (`file`). Növ kioskun çevirə bildiklərindəndir (`Files.AllowedFormats`), yoxsa `409 phoneUpload.type`. Ölçü kioskun limitidir, say `PhoneUpload.MaxFiles`-dır (`phoneUpload.tooMany`). Brauzerin əlavə etdiyi yol atılır. Şifrəli Temp bucket-ə yazılır. Kiosk hub-dan `PhoneUploadChanged` alır |
| `DELETE /api/phone-uploads/{token}/files/{fileId}` | Login-siz. Faylı siyahıdan və saxlanmadan silir → `204` |
| `POST /api/phone-uploads/{token}/send` | Login-siz. "Çapa göndər": sessiya `Sent` olur, link artıq işləmir, fayllar kiosk üçün 30 dəqiqə gözləyir. Kiosk hub-dan `PhoneUploadSent` alır. Fayl yoxdursa `409 phoneUpload.empty` |

Arxiv də kioskdan gətirilmiş dəqiqəni göndərəndə arxivin nüsxəsi onu əvəz edir (arxivin saxlama müddəti ilə). Vaxtı keçmiş sorğular və gətirilmiş dəqiqələr `camera-archive-purge` işi ilə silinir.
