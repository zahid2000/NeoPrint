# Üçüncü tərəf asılılıqlar

Bu fayl Bölmə 2.0 (Kitabxana siyasəti) tələbidir: **hər asılılıq** ad, versiya, lisenziya,
mənbə və səbəblə burada qeyd olunur.

**Qaydalar**
- Yalnız Bölmə 2.0-dakı təsdiqlənmiş siyahıdan paket əlavə olunur.
- Versiyalar pinlənir (`Directory.Packages.props`, `package.json`, `pubspec.yaml`).
- **MediatR 12.x, MassTransit 8.x, FluentAssertions 7.x** — bunlar həmin kitabxanaların son
  **pulsuz** major versiyalarıdır. Major versiya **heç vaxt** yüksəldilmir; `tools/license-check`
  bunu bloklayır.
- İcazəli lisenziyalar: MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, MPL-2.0, ISC.
  Adla istisnalar: `tools/license-check/allowlist.json`.

---

## Backend və paylaşılan .NET kitabxanaları (NuGet)

| Paket | Versiya | Lisenziya | Mənbə | Niyə lazımdır |
|---|---|---|---|---|
| `Microsoft.AspNetCore.*` (JwtBearer, SignalR, DataProtection, HealthChecks, Identity.Core, Caching.StackExchangeRedis) | 10.0.15 | MIT | Microsoft | Platforma: auth, real-time, keş, sağlamlıq, şifrə hash-i |
| `Microsoft.Extensions.Hosting(.WindowsServices/.Systemd/.Http)` | 10.0.15 | MIT | Microsoft | Host, Agent servisi, `HttpClient` fabriki |
| `Microsoft.AspNetCore.SignalR.StackExchangeRedis` | 10.0.15 | MIT | Microsoft | SignalR backplane (çoxlu API instansiyası) |
| `System.IdentityModel.Tokens.Jwt` | 8.19.2 | MIT | Microsoft | JwtBearer 10.0.15-in tələb etdiyi versiyaya pin (T-443) |
| `System.Security.Cryptography.Pkcs` (tranzitiv pin) | 10.0.15 | MIT | Microsoft | PDFsharp və MimeKit-in gətirdiyi köhnə versiya zəiflik səbəbindən yuxarı pin (T-443) |
| `Newtonsoft.Json` (tranzitiv pin) | 13.0.4 | MIT | James Newton-King | Hangfire.Core-un gətirdiyi 11.0.1 zəiflik səbəbindən yuxarı pin (T-443) |
| `MongoDB.Driver` | 3.12.0 | Apache-2.0 | MongoDB Inc. (rəsmi) | Verilənlər bazası drayveri; MIT alternativi yoxdur |
| `StackExchange.Redis` | 2.13.17 | MIT | StackExchange | Keş, lock, sessiya, SignalR backplane |
| `AWSSDK.S3` | 4.0.103.3 | Apache-2.0 | Amazon (rəsmi) | S3 SigV4 imzalama (istənilən S3-uyğun provayder) |
| `MailKit` | 4.18.0 | MIT | Jeffrey Stedfast | SMTP; daxili `SmtpClient` köhnəlmiş hesab olunur |
| `MediatR` | **12.5.0** | Apache-2.0 | Jimmy Bogard | CQRS / mediator. **v13+ kommersiyadır — yüksəldilmir** |
| `MassTransit`, `MassTransit.RabbitMQ`, `MassTransit.MongoDb` | **8.5.10** | Apache-2.0 | MassTransit | Mesajlaşma, transactional outbox / inbox. **v9+ kommersiyadır — yüksəldilmir** |
| `Hangfire.Core`, `Hangfire.AspNetCore`, `Hangfire.NetCore` | 1.8.25 | **LGPL-3.0** | Hangfire OÜ | Background / planlanmış işlər, dashboard. Hangfire **çoxlisenziyalıdır**: LGPL-3.0 (pulsuz) və ya pullu kommersiya lisenziyası. Biz pulsuz LGPL-3.0 variantını seçirik və paketləri **dəyişdirmədən**, şəxsi fork olmadan istifadə edirik — bu halda abunə tələb olunmur. Hangfire Pro paketləri istifadə edilmir. `allowlist.json`-da adla istisna |
| `Hangfire.Mongo` | 1.16.3 | MIT | sergeyzwezdin | Hangfire üçün Mongo storage. Paketin nuspec-ində lisenziya elan olunmur; MIT layihə deposundakı `LICENSE` faylı ilə təsdiqləndi və `allowlist.json` → `packageLicenses`-ə yazıldı |
| `QuestPDF` | 2026.9.0 | **Community** | QuestPDF | Qəbz və hesabat PDF-ləri. **Şərt:** illik gəliri 1M USD-dən az olan şirkətlər üçün pulsuzdur. Bu şərt pozulduqda kommersiya lisenziyası alınmalıdır — `allowlist.json`-da adla istisna |
| `PDFsharp` | 6.2.4 | MIT | empira (rəsmi) | PDF səhifə əməliyyatları, tərtibat PDF-i (`NeoPrint.Layout` — backend və kiosk eyni renderer, Addım 6) |
| `SkiaSharp`, `SkiaSharp.NativeAssets.Linux` | 3.119.4 | MIT | Microsoft | Şəkil emalı, şəkil → PDF, preview; `NeoPrint.Layout`-da şəkillərin 300 DPI-a endirilməsi və EXIF oriyentasiyası. Avalonia 11.3 ilə eyni versiya. Backend-də yalnız converter alətində (`NeoPrint.Converter`) işlənir — API prosesində yox (T-051, ADR-0005) |
| `QRCoder` | 1.8.0 | MIT | Raffael Herrmann | QR generasiya |
| `OpenTelemetry.Extensions.Hosting` | 1.21.0 | Apache-2.0 | OpenTelemetry (CNCF) | API metrikalarının OpenTelemetry Collector-a göndərilməsi (plan Addım 8 "Monitorinq", T-477; plan paketi adı ilə göstərir: "OpenTelemetry (.NET SDK — Apache-2.0, CNCF)"). Yalnız `Monitoring__OtlpEndpoint` qurulanda qoşulur |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol` | 1.21.0 | Apache-2.0 | OpenTelemetry (CNCF) | Yuxarıdakının OTLP/HTTP ixracatçısı (T-477) |
| `OpenTelemetry.Instrumentation.AspNetCore` | 1.21.0 | Apache-2.0 | OpenTelemetry (CNCF) | Gələn sorğuların span-ları (T-479). Xarici HTTP, MongoDB və MassTransit span-ları .NET-in və kitabxanaların öz `ActivitySource`-larındandır, əlavə paket lazım deyil |
| `Sentry.AspNetCore` (+ `Sentry`, `Sentry.Extensions.Logging`) | 6.13.0 | MIT | Sentry | API-nin işlənməmiş xətaları self-hosted GlitchTip-ə (plan Addım 8 "Monitorinq": "Sentry SDK-ları (MIT)", T-478). Yalnız `ErrorTracking__ApiDsn` qurulanda qoşulur. PII, sorğu gövdəsi və breadcrumb-lar göndərilmir. 7.x xətti noyabrda çıxıb və hələ yenidir, ona görə 6.x seçildi |
| `Swashbuckle.AspNetCore` | 7.3.2 | MIT | domaindrivendev | Swagger UI — **yalnız Development mühitində** qeydiyyatdan keçir |
| `System.Management` | 10.0.15 | MIT | Microsoft | Windows WMI (kiosk telemetriyası) |

## Kiosk (Avalonia)

| Paket | Versiya | Lisenziya | Mənbə | Niyə lazımdır |
|---|---|---|---|---|
| `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`, `Avalonia.Fonts.Inter` | 12.1.6 | MIT | AvaloniaUI | Kiosk UI (Windows + Linux eyni kod bazası) |
| `Sentry` | 6.13.0 | MIT | Sentry | Kioskun işlənməmiş xətaları GlitchTip-ə (T-478). DSN API-dən gəlir (universal build-də heç nə yoxdur). Maşın adı, istifadəçi və breadcrumb göndərilmir |
| `CommunityToolkit.Mvvm` | 8.4.2 | MIT | Microsoft | MVVM |
| `Microsoft.AspNetCore.SignalR.Client` | 10.0.15 | MIT | Microsoft | Real-time |
| `Lextm.SharpSnmpLib` | 12.5.7 | MIT | Lex Li | Şəbəkə printerlərinin SNMP telemetriyası |

## Test

| Paket | Versiya | Lisenziya | Mənbə | Niyə lazımdır |
|---|---|---|---|---|
| `xunit` | 2.9.3 | Apache-2.0 | .NET Foundation | Test framework (backend) |
| `xunit.v3` | 3.2.2 | Apache-2.0 | .NET Foundation | Kiosk testləri — `Avalonia.Headless.XUnit` 12 xUnit v3 üzərindədir (2026-11-17 təsdiqləndi, T-445) |
| `xunit.runner.visualstudio` | 3.1.5 | MIT | .NET Foundation | Test runner |
| `Microsoft.NET.Test.Sdk` | 17.14.1 | MIT | Microsoft | Test host |
| `FluentAssertions` | **7.2.2** | Apache-2.0 | Dennis Doomen | Assertion-lar. **v8+ kommersiyadır — yüksəldilmir** |
| `coverlet.collector` | 6.0.4 | MIT | coverlet | Coverage (Domain üçün ≥ 80% tələbi) |
| `Testcontainers(.Redis/.RabbitMq)` | 4.15.0 | MIT | Testcontainers | Integration testlər. Obyekt saxlaması üçün modul yoxdur: RustFS ümumi `ContainerBuilder` ilə qaldırılır. `Testcontainers.Minio` istinadı çıxarılıb (image-lər anonim çəkilmir). **`Testcontainers.MongoDb` 2026-10-24-də silindi (T-307):** onun replica set init mərhələsi arabir "Address already in use" ilə düşürdü (T-299); MongoDB indi ümumi `ContainerBuilder` ilə, init-siz qaldırılır |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | Microsoft | API integration testləri |
| `Avalonia.Headless.XUnit` | 12.1.6 | MIT | AvaloniaUI | Kiosk ViewModel / UI testləri |

> **Mock kitabxanası yoxdur** (Bölmə 11) — bütün test ikiliyi əl ilə yazılmış fake-lərdir.

## Mobile (pub)

Birbaşa asılılıqlar (`mobile/pubspec.yaml`), hamısı plan 2.0-dakı siyahıdan və pinlidir. Tranzitiv
asılılıqları `tools/license-check` yoxlayır. Qeyd: `file_picker`-in Linux implementasiyası `dbus`
(Canonical, **MPL-2.0**) gətirir — plan 2.0-da icazəlidir; alətin onu AGPL kimi təsnif etməsi baq idi və
düzəldildi (`DECISIONS.md`).

| Paket | Versiya | Lisenziya | İstifadə |
|---|---|---|---|
| `flutter_riverpod` | 2.6.1 | MIT | State management |
| `sentry_flutter` | 10.4.0 | MIT | Mobil tətbiqin işlənməmiş xətaları GlitchTip-ə (plan Addım 8, T-478). DSN API-dən gəlir və tətbiq açılandan sonra başlayır. İstifadəçi, ekran şəkli, view tree və breadcrumb göndərilmir |
| `go_router` | 14.6.2 | BSD-3-Clause (Flutter komandası) | Naviqasiya, deep link-lər |
| `dio` | 5.7.0 | MIT | HTTP, token yeniləmə, yükləmə proqresi |
| `web_socket_channel` | 3.0.1 | BSD-3-Clause (Dart komandası) | Öz SignalR klientimizin nəqliyyatı |
| `intl` | 0.20.3 | BSD-3-Clause (Dart komandası) | Lokalizasiya |
| `material_ui` | 1.11.1 | BSD-3-Clause (Flutter komandası, flutter.dev) | Material vidjetləri — Flutter 3.50-də SDK-dan ayrıca paketə çıxarıldı (`package:flutter/material.dart` köhnəlib; T-444) |
| `cupertino_ui` | 1.1.7 | BSD-3-Clause (Flutter komandası, flutter.dev) | Cupertino lokalizasiyası — `material_ui` vidjetləri onu axtarır (2026-11-17 təsdiqləndi, T-444) |
| `file_picker` | 13.1.0 | MIT | Fayllarım: yüklənəcək faylın seçimi (Addım 2) |
| `camera` | 0.12.1 | BSD-3-Clause (Flutter komandası) | Fayllarım: şəkil çəkib yükləmə (Addım 2); kioskun ödəniş QR-ını oxumaq üçün kamera axını (Addım 4) |
| `google_mlkit_barcode_scanning` | 0.16.1 (+ `google_mlkit_commons` 0.13.0) | MIT | Kioskun ödəniş QR-ını telefonun özündə oxumaq — Google ML Kit, şəbəkəsiz (Addım 4, plan Bölmə 2.0). Yalnız Android və iOS; web-də ödəniş `neoprint://pay/{id}` linki ilə açılır |
| `image` | 4.10.1 (+ tranzitiv `archive`, `crypto`, `posix` — MIT / BSD-3) | MIT | Skanın səhifələri skanerdən sonra: kəsmə, fırlatma, filtr, parlaqlıq və real ölçü üçün 300 DPI JPEG (Addım 6, plan Bölmə 2.0, 2.11). Saf Dart, fon isolate-də |
| `com.google.android.gms:play-services-mlkit-document-scanner` (Android, Gradle) | 16.0.0 | Google ML Kit / Google APIs şərtləri (pulsuz, rəsmi vendor, bağlı binary) | Sənəd skanı — kənar aşkarlama, perspektiv düzəlişi, çoxsəhifəli skan; Google Play xidmətlərinin daxilində, şəbəkəyə heç nə göndərmir (Addım 6, plan Bölmə 2.0 "Öz platform channel-larımız: Android ML Kit Document Scanner"). `tools/license-check` Gradle-i skan etmir — burada əl ilə qeyd olunur. iOS-da sistem çərçivəsi VisionKit (əlavə asılılıq yoxdur) |
| `maplibre_gl` | 0.27.1 (+ `maplibre_gl_platform_interface`, `maplibre_gl_web` 0.27.1) | BSD-3-Clause | Kiosklar xəritəsi — OpenFreeMap vektor tile-ları, MapLibre Native ilə (T-217; 2026-10-18 təsdiqlənib, T-286). Stil və atribusiya serverin ayarından (`GET /api/map/config`). Web build-də istifadə olunmur (plugin orada JS-i CDN-dən yükləyərdi). `flutter_map` və `latlong2` silindi. Android-də **JDK 21** tələb edir |
| Android (Gradle) — `maplibre_gl`-in gətirdikləri | `org.maplibre.gl:android-sdk-opengl` 13.5.0, `maplibre-android-gestures` 0.0.4 — BSD-2-Clause; `android-sdk-geojson` / `android-sdk-turf` 6.0.1, `com.squareup.okhttp3:okhttp` 5.4.0, `com.squareup.okio:okio` 3.17.0, `com.google.code.gson:gson` 2.10.1, `com.jakewharton.timber:timber` 5.0.1, `kotlinx-coroutines` 1.10.2, `org.jspecify:jspecify` 1.0.0, `androidx.*` — Apache-2.0 | yuxarıda | MapLibre Native-in özü və onun HTTP / JSON / log kitabxanaları. `com.google.android.gms:play-services-base` / `-location` (Google Android SDK şərtləri, bağlı binary) **yeni deyil** — `geolocator` onları artıq gətirirdi (`location` 21.2.0 → 21.4.0). `tools/license-check` Gradle-i skan etmir — siyahı `./gradlew :maplibre_gl:dependencies --configuration releaseRuntimeClasspath` ilə çıxarılıb (2026-10-18) |
| `geolocator` | 14.1.1 | MIT | "Yaxınımda" — istifadəçinin yeri (Addım 5); Android / iOS / web implementasiyaları Baseflow-un öz paketləridir |
| `firebase_core` | 4.15.0 | BSD-3-Clause (Google, FlutterFire) | Push üçün Firebase-in işə salınması (Addım 5, T-146, plan 2.0). Konfiqurasiya `lib/firebase_options.dart`-dadır (public identifikatorlar); Gradle `google-services` plagini istifadə olunmur |
| `firebase_messaging` | 16.7.0 | BSD-3-Clause (Google, FlutterFire) | Push qəbulu: FCM token, ön planda gələn mesaj, toxunulan push (Addım 5, T-146). Göndərmə backend-in öz FCM HTTP v1 klientindədir — FirebaseAdmin yoxdur |
| `webview_flutter` | 4.14.1 | BSD-3-Clause (Flutter team) | Office redaktoru — Collabora Online səhifəsi (plan 2.2, Addım 9, T-459; plan paketi adı ilə göstərir). Yalnız Android / iOS; web versiyasında redaktor yoxdur. Token səhifəyə POST ilə göndərilir |
| `flutter_lints` | 5.0.0 | BSD-3-Clause | Lint qaydaları (dev) |

**Firebase JS SDK 12.19.0** (Apache-2.0, Google) — paket deyil, mobil tətbiqin **web build-i** onu iş vaxtı
`www.gstatic.com/firebasejs/`-dən yükləyir: səhifədə `firebase_core_web` özü, push service worker-ində
(`mobile/web/firebase-messaging-sw.js`) `firebase-app-compat.js` və `firebase-messaging-compat.js`. Versiya
`firebase_core_web`-in dəstəklədiyi ilə eynidir və pinlidir; FlutterFire yeniləndikdə hər ikisi birlikdə dəyişir.

HEIC → JPEG çevrilməsi paket deyil — platformanın öz API-si (Android `ImageDecoder`, iOS `UIImage`), `MainActivity.kt` və `AppDelegate.swift`-də.

## Admin (npm)

Birbaşa asılılıqlar (`admin/package.json`), versiyalar pinli.

| Paket | Versiya | Lisenziya | İstifadə |
|---|---|---|---|
| `@angular/common` | 21.2.23 | MIT | Angular |
| `@sentry/angular` | 10.78.0 | MIT | Panelin işlənməmiş xətaları GlitchTip-ə (plan Addım 8, T-478). DSN API-dən gəlir. Breadcrumbs inteqrasiyası çıxarılıb, istifadəçi / sorğu sahələri təmizlənir. 11.x xətti hələ yenidir |
| `@angular/compiler` | 21.2.23 | MIT | Angular |
| `@angular/core` | 21.2.23 | MIT | Angular |
| `@angular/forms` | 21.2.23 | MIT | Angular |
| `@angular/platform-browser` | 21.2.23 | MIT | Angular |
| `@angular/router` | 21.2.23 | MIT | Angular |
| `@angular/cdk` | 21.2.14 | MIT | Material-in əsası |
| `@angular/material` | 21.2.14 | MIT | UI komponentləri, token-lərə bağlı tema |
| `@angular/service-worker` | 21.2.23 | MIT | Angular |
| `@microsoft/signalr` | 9.0.6 | MIT | `/hubs/admin` klienti |
| `@ngx-translate/core` | 17.0.0 | MIT | az / en / ru |
| `chart.js` | 4.5.0 | MIT | Dashboard qrafikləri |
| `maplibre-gl` | 6.11.2 | BSD-3-Clause | Kiosk xəritəsi — OpenFreeMap vektor tile-ları (T-217; 2026-10-18 təsdiqlənib, T-286). İlk xəritə ilə lazy yüklənir; worker paneldən (`/maplibre/`). 24 tranzitiv asılılıq (`@mapbox/*`, `@maplibre/*`, `pbf`, `earcut`, `gl-matrix`, `kdbush`, …) — ISC / BSD-2 / BSD-3 / MIT / (MIT OR Apache-2.0), `tools/license-check` keçir. `leaflet` silindi |
| `rxjs` | 7.8.2 | Apache-2.0 | Angular asılılığı |
| `tslib` | 2.8.1 | 0BSD | TypeScript runtime köməkçiləri |
| `@angular/build` | 21.2.24 | MIT | Angular |
| `@angular/cli` | 21.2.24 | MIT | Angular |
| `@angular/compiler-cli` | 21.2.23 | MIT | Angular |
| `angular-eslint` | 21.1.0 | MIT | Tərtibat / lint / test |
| `eslint` | 9.39.0 | MIT | Tərtibat / lint / test |
| `jsdom` | 28.0.0 | MIT | Testlərin DOM mühiti |
| `prettier` | 3.8.1 | MIT | Tərtibat / lint / test |
| `typescript` | 5.9.2 | Apache-2.0 | Tərtibat / lint / test |
| `typescript-eslint` | 8.46.0 | MIT | Tərtibat / lint / test |
| `playwright-core` | 1.55.1 | Apache-2.0 | Render testi (`admin/e2e`): hər səhifə real brauzerdə üç dildə — xam açar, başlıq, screenshot. Yalnız kitabxana: öz brauzerini endirmir, maşındakı / CI runner-indəki Chrome-u idarə edir; öz asılılığı yoxdur. Layihə sahibi 2026-10-11 təsdiqləyib (T-228) |
| `vitest` | 4.0.8 | MIT | Unit testlər |

Material Symbols Rounded şrifti self-host edilib və istifadə olunan ikonlara subset edilib (`admin/scripts/icon-subset.mjs`).

## Telefondan yükləmə səhifəsi (brauzerdə, paket deyil)

| Fayl | Versiya | Lisenziya | İstifadə |
|---|---|---|---|
| OpenCV.js (`docs.opencv.org/4.10.0/opencv.js`, rəsmi build) | 4.10.0 | Apache-2.0 | Yükləmə səhifəsində sənəd skanı (T-505, `docs/PHONE_UPLOAD.md` §4): kənar tapma, perspektiv düzəltmə. Repoya qoyulmur: `backend/Dockerfile` endirir və SHA-256 ilə yoxlayır (`OPENCV_JS_SHA256`). API `/u/assets/opencv-4.10.0.js` ünvanında verir. Yalnız telefonun brauzerində, skan açılanda işləyir. Layihə sahibi 2026-11-29-da təsdiqləyib. PDF-i öz kodumuz yazır (`phone-scan.js`) |

---

## Öz kodumuzla yazılanlar (kitabxana əvəzinə)

Bölmə 2.0 qaydası 1-ə görə aşağıdakılar üçün paket **əlavə edilmir**:

| Ehtiyac | Həll |
|---|---|
| Secret idarəsi klienti | `NeoPrint.Infrastructure/SecretStore` — `HttpClient` ilə OpenBao AppRole + KV v2 |
| Health check-lər (Mongo, Redis, RabbitMQ, OpenBao) | Öz `IHealthCheck` implementasiyalarımız |
| Validasiya, mapping | DataAnnotations + öz validator-lar, əl ilə mapping |
| Fayl şifrələmə | BCL `AesGcm` (`NeoPrint.Crypto`) |
| Push (FCM) | FCM HTTP v1 — `HttpClient` + service account JWT (BCL `RSA`) |
| Lisenziya yoxlaması | `tools/license-check` (Node standart kitabxanası) |
| Test mock | Əl ilə yazılmış fake-lər |

---

## Xarici alətlər (ayrıca proses / server, koda qoşulmur)

| Alət | Lisenziya | İstifadə |
|---|---|---|
| MongoDB Community Server 7 | SSPL | Verilənlər bazası (öz serverimizdə pulsuz) |
| Redis 7.2.x | BSD-3 | Keş, lock, SignalR backplane. 7.2 BSD lisenziyalı son xəttdir |
| RabbitMQ 3.13 / 4.x | MPL-2.0 | Mesajlaşma |
| RustFS (`rustfs/rustfs:1.0.0`, digest ilə pinlənib) | Apache-2.0 | **Development, test və pilotun default obyekt saxlaması** + migrasiya / mirror hədəfi (ikinci instansiya). Non-root (UID 10001). Bucket-ləri yaradan `rustfs-init` də eyni image-dir: image-dəki `curl` S3 sorğusunu özü imzalayır (`--aws-sigv4`), ikinci image lazım deyil. Risk: 1.0 GA 16.09.2026 — layihə gəncdir |
| MinIO | AGPL-3.0 / kommersiya | **Yalnız müştərinin öz ödənişli lisenziyası olduqda.** Image-lər 2026-cı ilin sentyabrından anonim çəkilmir (Docker Hub 12 sentyabr, quay.io 24 sentyabr); arxivləşdirilmiş MinIO image-ləri istifadə edilmir |
| Zenko CloudServer | Apache-2.0 | **İstifadə edilmir** (2026-09-27-dən) — image-lər uzun müddətdir yenilənmir, istifadəsi çətindir (`DECISIONS.md`) |
| OpenBao | MPL-2.0 | Secret idarəsi (Linux Foundation) |
| LibreOffice (headless) | MPL-2.0 | Office → PDF |
| Collabora Online CODE (`collabora/code:26.04.6.1.1`, digest ilə pinlənib) | MPL-2.0 | Word / Excel / PowerPoint redaktoru (plan 2.2, Addım 9; T-459). Ayrıca konteyner, compose profili `office` — yalnız lazım olan serverdə işə düşür; WOPI host öz kodumuzdur. `cpus: 1`, `mem_limit: 1g`, boş halda ~425 MB (lokal ölçülüb). Admin paneldə `office_editor` flag-i ilə yandırılır (default söndürülü). Layihə sahibi 2026-11-26-da təsdiqləyib. CODE versiyası development / kiçik quraşdırma üçündür: eyni anda çox sayda sənəd açılanda Collabora xəbərdarlıq göstərir — pilot üçün kifayətdir, genişlənmədə kommersiya lisenziyası (Collabora Online) nəzərdən keçirilməlidir |
| Ghostscript (+ GhostPCL, GhostXPS) | AGPL-3.0 | PS / EPS / PCL / PRN / XPS → PDF (ayrıca proses, dəyişdirilmədən) |
| FFmpeg — Windows: BtbN **LGPL** build-i (`ffmpeg-n8.1-latest-win64-lgpl-8.1.zip`, içində **OpenH264** — BSD-2); Linux: Ubuntu-nun `ffmpeg` paketi | LGPL-2.1+ (Windows build-i); Ubuntu paketi GPL build-idir (`libx264`) — NeoPrint onu paylamır, `apt` quraşdırır | Kiosk kamerası (T-482, `docs/KIOSK_CAMERA.md`): kameradan H.264 yazılış. **Ayrıca proses**, kiosk kodu ona qoşulmur, dəyişdirilmədən. Kodlayıcı sırası: `libopenh264` → `h264_mf` → `libx264`. Layihə sahibi 2026-11-27-də təsdiqləyib (FFmpeg LGPL, OpenH264 BSD) |
| OpenTelemetry Collector Contrib (`otel/opentelemetry-collector-contrib:0.165.0`) | Apache-2.0 | Monitorinq (plan Addım 8, T-477): API-dən OTLP qəbul edir, Prometheus-a açır. Compose profili `monitoring`, `mem_limit: 160m` |
| Prometheus (`prom/prometheus:v3.16.0`) | Apache-2.0 | Metrika bazası (T-477): 30 gün, ən çox 2 GB. Profil `monitoring`, `mem_limit: 256m` |
| GlitchTip (`glitchtip/glitchtip:6.2.6`) + PostgreSQL (`postgres:17.12-alpine`) | MIT / PostgreSQL License | Xəta izləmə (plan Addım 8, T-478): Sentry protokolu ilə xəta qəbul edir. `all_in_one`, Valkey-siz, profil `monitoring`, limitlər 512 MB + 256 MB. Qeydiyyat bağlıdır |
| Grafana Tempo (`grafana/tempo:2.10.10`) | AGPL-3.0 (server kimi, dəyişdirilmədən — plan 2.0) | Trace bazası (T-479): bir proses, lokal disk, 7 gün. Profil `monitoring`, `mem_limit: 384m`, boş halda ~45 MB. Jaeger v2 (Apache-2.0) əvvəl sınandı: 2.22 / 2.23-də Grafana-nın Jaeger plagininin çağırdığı `/api/services` yoxdur (yalnız `/api/v3`). Tempo 3.x yeni arxitekturadır, 2.10 xətti seçildi. Volume-u `tempo-init` (eyni `postgres:17.12-alpine` image-i, `chown`) hazırlayır, çünki Tempo image-ində shell yoxdur |
| Grafana (`grafana/grafana:13.3.1`) | AGPL-3.0 (server kimi, dəyişdirilmədən — plan 2.0) | Dashboard-lar (T-477), repodan provision olunur. Profil `monitoring`, `mem_limit: 384m`. `grafana/grafana-oss` image-i 13.0.2-dən sonra yenilənmir, OSS versiya artıq `grafana/grafana`-dır |
| PDFium native kitabxanası (`bblanchon/pdfium-binaries`, `chromium/8066`; backend Dockerfile-da, CI-də və kiosk build-ində (`NeoPrint.Kiosk.csproj`) pinlənib, hər yükləmə SHA-256 ilə yoxlanılır — T-100) | BSD-3 / Apache-2.0 (Google PDFium) | Səhifə sayı və səhifə şəkilləri. Yalnız hazır binary götürülür; wrapper öz kodumuzdur (`NeoPrint.Pdfium`) |
| CUPS | Apache-2.0 | Linux çap |
| Mailpit | MIT | Development-də email |
| Caddy (`caddy:2.11.7-alpine`, digest ilə pinlənib) | Apache-2.0 | **Yalnız test serverində:** TLS (sertifikatı özü alır və yeniləyir) və yeganə açıq qapı — `deploy/test-server/`, `docs/TEST_SERVER.md`. Layihə sahibi 2026-10-14-də təsdiqləyib (T-272). Lokal mühitdə və koda qoşulmuş halda istifadə olunmur |
| sslip.io (xarici DNS xidməti, proqram deyil) | — | Test serverinin domeni olmayana qədər IP-dən ad düzəldir (`203-0-113-7.sslip.io`); `TEST_DOMAIN` yazılanda istifadə olunmur |

---

## CC-BY ilə lisenziyalı məlumat dəstləri (atribusiya)

Hər ikisi yalnız build / lint zamanı oxunur, brauzer bundle-ına düşmür.

| Paket | Lisenziya | Müəllif / mənbə | İstifadə |
|---|---|---|---|
| `caniuse-lite` | CC-BY-4.0 | "caniuse.com" — Alexis Deveria və töhfə verənlər | `browserslist` üçün brauzer dəstək məlumatı (Angular build) |
| `spdx-exceptions` | CC-BY-3.0 | Linux Foundation (SPDX Workgroup) | SPDX lisenziya istisna identifikatorlarının rəsmi siyahısı (lint alətləri) |

**Xəritə məlumatı (T-217) — paket deyil, iş vaxtı xidmətdən yüklənir:** OpenStreetMap məlumatı (ODbL 1.0, "© OpenStreetMap contributors"), OpenMapTiles sxemi və stili (CC-BY-4.0 / BSD-3, "© OpenMapTiles"), OpenFreeMap xidməti (MIT; pulsuz, SLA yoxdur). Atribusiya hər xəritənin altında keçid kimi göstərilir və ayarda silinə bilmir (`Map.Attribution`).

---

## Şrift faylları (paket deyil, repo-da daşınan asılılıq)

Paket meneceri ilə deyil, birbaşa fayl kimi daşınır: bu, heç bir npm/pub
asılılığı əlavə etmir və runtime-da üçüncü tərəfə sorğu getmir (offline şəbəkədə
də işləyir, istifadəçinin IP-si CDN-ə getmir).

| Fayl | Lisenziya | Müəllif / mənbə | İstifadə |
|---|---|---|---|
| `admin/public/fonts/inter-{latin,latin-ext,cyrillic}.woff2` | SIL OFL 1.1 | The Inter Project Authors (rsms) | Admin və operator panelinin şrifti. Subset: latin (əsas), latin-ext (`ə`, `ğ`, `ş` — Azərbaycan hərfləri), cyrillic (`ru` lokalı). Cəmi 152 KB |
| `admin/public/fonts/material-symbols-rounded.woff2` | Apache-2.0 | Google | Panelin ikonları. Yalnız istifadə olunan 87 ikona subset edilib — 11.6 KB (tam variabel şrift ~3.5 MB-dır) |
| `mobile/assets/fonts/Inter-Variable.ttf` | SIL OFL 1.1 | The Inter Project Authors (rsms) | Mobil tətbiqin şrifti. Variabel fayl, `wght` oxu 400/500/600 üçün. Lisenziya mətni yanındadır: `mobile/assets/fonts/OFL.txt` |
| `backend/src/NeoPrint.Infrastructure/Receipts/Fonts/Inter-Variable.ttf` | SIL OFL 1.1 | The Inter Project Authors (rsms) | Qəbz PDF-inin şrifti (QuestPDF). Mobil tətbiqin eyni faylı (SHA-256 `29160a80…c559031`), assembly-yə resurs kimi daxil edilir; lisenziya mətni yanındadır (`OFL.txt`) və build çıxışına `licenses/Inter-OFL.txt` kimi kopyalanır |

Kiosk Inter-i `Avalonia.Fonts.Inter` paketi ilə alır (yuxarıdakı cədvəldə), ona
görə orada ayrıca fayl yoxdur. Kioskun ikonları isə `StreamGeometry` kimi
`desktop/src/NeoPrint.Kiosk/Styles/Icons.axaml`-dadır (Material Symbols
konturları, Apache-2.0) — kiosk maşınına şrift quraşdırmamaq üçün.
