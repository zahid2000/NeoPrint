import type { PageTranslations } from './page-translations';

/**
 * What each setting on the "Tənzimləmələr" page does (plan section 2.4), in
 * the panel's language. The backend keeps an Azerbaijani description with the
 * seed; the page shows it only for a setting this build has no text for.
 */
export const settingsTranslations: PageTranslations = {
  az: {
    'settings.description.Queue.DisplayLimit':
      'Kiosk ekranında növbədə göstərilən sifarişlərin sayı (3 və ya 5).',
    'settings.description.Payment.TimeoutMinutes':
      'Ödənilməmiş ödəniş sorğusu bu müddətdən sonra ləğv olunur.',
    'settings.description.KioskSession.TtlMinutes':
      'Telefonla kiosk arasındakı sessiya bu qədər fəaliyyətsizlikdən sonra bağlanır.',
    'settings.description.Kiosk.IdleResetSeconds':
      'Ekrana toxunulmasa kiosk bu müddətdən sonra ana ekrana qayıdır.',
    'settings.description.UserQr.RotationSeconds': 'Şəxsi QR kodu bu intervalla yenilənir.',
    'settings.description.PreparedPrint.AutoCancelDays':
      'Tətbiqdə ödənilib kioskda götürülməyən sifariş bu qədər gündən sonra ləğv olunur (pul balansa qayıdır).',
    'settings.description.Schedule.MaxDaysAhead': 'Çapı ən çox neçə gün sonraya planlamaq olar.',
    'settings.description.Schedule.ReminderLeadMinutes':
      'Planlanmış çapdan neçə dəqiqə əvvəl xatırlatma gəlir (0 — vaxtında).',
    'settings.description.Schedule.AutoCancelHours':
      'Vaxtı çatan planlanmış çapa neçə saat ərzində cavab verilməsə, avtomatik ləğv olunur (pul balansa qayıdır).',
    'settings.description.Referral.BonusPages':
      'Dəvət edən istifadəçiyə verilən bonus səhifə sayı.',
    'settings.description.Referral.InviteeBonusPages':
      'Dəvət olunan istifadəçiyə verilən bonus səhifə sayı.',
    'settings.description.Referral.MaxBonusPagesPerJob':
      'Bir çap sifarişində istifadə oluna bilən ən çox bonus səhifə.',
    'settings.description.Referral.MaxRewardsPerMonth':
      'Bir dəvət edənin bir təqvim ayında ala biləcəyi referral mükafatlarının sayı; 0 — limitsiz.',
    'settings.description.Refund.VoucherValidDays':
      'Anonim geri qaytarma vauçerinin etibarlılıq müddəti.',
    'settings.description.Refund.ProviderMaxAttempts':
      'Karta geri qaytarma uğursuz olanda neçə dəfə təkrarlanır.',
    'settings.description.Job.SuspectedAfterMinutes':
      'Kiosk bu qədər susanda çapdakı sifariş "Şübhəli" olur; avtomatik qaytarma yoxdur, admin qərar verir.',
    'settings.description.Job.SuspectedAutoResolveHours':
      'Bu qədər saat ərzində qərar verilməyən şübhəli sifariş üçün adminə təkrar xatırlatma gəlir.',
    'settings.description.Public.SiteUrl':
      'Kiosk ekranındakı refund status QR-ının apardığı ünvan (məs. https://neoprint.az).',
    'settings.description.Kiosk.HeartbeatSeconds':
      'Kiosk serverə bu intervalla "sağam" siqnalı göndərir.',
    'settings.description.Kiosk.OfflineAfterSeconds':
      'Bu müddət ərzində siqnal gəlməsə kiosk əlaqəsiz sayılır.',
    'settings.description.Kiosk.TelemetrySeconds':
      'Kiosk vəziyyət məlumatlarını bu intervalla göndərir.',
    'settings.description.Kiosk.PrinterFaultAfterSeconds':
      'Printer bu qədər saniyə hazır olmasa kiosk dayandırılır: yeni sifariş almır, qonaqların gözləyən ödənişləri qaytarılır.',
    'settings.description.PrintJob.MaxAutoRetries':
      'Printerin dayandırdığı sifariş cəmi neçə dəfə çapa göndərilir (1–10). Bu qədər cəhddən sonra sifariş özü davam etmir: incident açılır, sahibi isə onu ləğv edib məbləği geri ala bilər.',
    'settings.description.Notification.MinSeverity':
      'Incident bu səviyyədən başlayaraq kioska baxan hesablara email ilə bildirilir. Dəyər: Critical (Kritik), High (Yüksək) və ya Medium (Orta). Daha aşağı səviyyəlilər yalnız paneldə görünür.',
    'settings.description.Notification.TelegramEnabled':
      'Incident bildirişlərinin Telegram kanalı. Söndürülüdür: kanal pilotdan sonra açılacaq, bunun üçün botun açarı da lazımdır.',
    'settings.description.Kiosk.TelemetryRetentionDays':
      'Kiosk vəziyyət tarixçəsi bu qədər gün saxlanılır.',
    'settings.description.Kiosk.PrinterEventRetentionDays':
      'Printer hadisələri (toner dəyişdi, kağız dolduruldu, sıxılma) neçə gün saxlanılır.',
    'settings.description.Kiosk.ConfigCacheTtlHours':
      'Kioskun yadda saxladığı konfiqurasiya bu qədər etibarlıdır; köhnələndə kiosk məhdud rejimə keçir.',
    'settings.description.Payment.ReconcileAfterMinutes':
      'Statusu bilinməyən ödənişlər bu müddətdən sonra bankla yoxlanılır.',
    'settings.description.Retention.StateTransitionDays':
      'Vəziyyət dəyişikliyi tarixçəsi bu qədər gün saxlanılır.',
    'settings.description.Retention.ProviderEventDays':
      'Ödəniş provayderindən gələn bildirişlərin qeydləri bu qədər gün saxlanılır.',
    'settings.description.Files.DefaultMaxSizeMb':
      'Öz limiti olmayan kiosk və mobil yükləmə üçün ən böyük fayl ölçüsü (MB).',
    'settings.description.Files.DefaultMaxPages':
      'Öz limiti olmayan kiosk və mobil yükləmə üçün ən çox səhifə sayı.',
    'settings.description.Files.UserQuotaGb':
      'Hər istifadəçinin saxlaya biləcəyi faylların ümumi həcmi (GB).',
    'settings.description.Files.AllowedFormats': 'Qəbul olunan fayl formatları.',
    'settings.description.Files.VersionsToKeep':
      'Hər faylın saxlanılan redaktə versiyalarının sayı.',
    'settings.description.Files.CleanupDryRun':
      'Açıqdırsa fayl təmizləmə heç nə silmir, yalnız nəyi siləcəyini "Arxa plan işləri" səhifəsində göstərir.',
    'settings.description.Files.CleanupGraceHours':
      'İstifadə olunmayan obyekt bu qədər saatdan təzədirsə silinmir (yazılması hələ bitməmiş ola bilər).',
    'settings.description.Map.StyleUrl':
      'Xəritənin stil ünvanı (https). Standart — OpenFreeMap. Öz tile serverinə keçəndə dəyişdirilir; panelin CSP-sindəki NEOPRINT_MAP_ORIGIN də yenilənməlidir.',
    'settings.description.Map.Attribution':
      'Xəritənin altındakı atribusiya: "mətn|https-ünvan" hissələri, ";" ilə ayrılır. Hər hissə keçid kimi göstərilir; OpenStreetMap keçidi silinə bilməz.',
    'settings.description.Storage.SyncParallelism':
      'Saxlama sinxronizasiyasında eyni anda köçürülən obyekt sayı.',
    'settings.description.Storage.SourceRetentionDays':
      'Migrasiyadan sonra köhnə provayderdəki fayllar bu qədər gün saxlanılır.',
    'settings.description.Storage.ReconciliationCron':
      'Güzgü rejimində iki provayderin gecəlik tutuşdurulma vaxtı (cron).',
    'settings.description.Layout.DefaultMarginMm':
      'Səhifə tərtibatında standart kənar boşluq (mm).',
    'settings.description.Privacy.SensitiveAutoDeleteDefault':
      'Həssas skanlar üçün standart avtomatik silinmə qaydası.',
    'settings.description.Privacy.AccountDeletionGraceHours':
      'Hesab silindikdən sonra fayllar bu müddətdən sonra birdəfəlik silinir.',
    'settings.description.Privacy.ExportMaxMegabytes':
      '"Məlumatlarımı yüklə" arxivinə faylların məzmunu bu ölçüyə qədər daxil edilir (MB); çox olanda yalnız siyahısı yazılır.',
    'settings.description.Fiscal.Enabled': 'Satışlar üçün fiskal çek vurulur.',
    'settings.description.Fiscal.TopUpReceiptMode':
      'Balans artırılanda (OnTopUp) və ya xidmət göstəriləndə (OnService) fiskal çek.',
    'settings.description.Fiscal.MaxPendingMinutes':
      'Fiskal çeki bu müddətdə vurulmayan satış üçün insident açılır.',
    'settings.description.Paper.BlockWhenInsufficient':
      'Kağız çatmayanda kiosk sifarişi qəbul etmir.',
    'settings.description.Service.ForecastLeadHours':
      'Kağızın bitməsinə bu qədər saat qalanda servis tapşırığı avtomatik yaranır.',
    'settings.description.Service.TaskOverdueEscalationMinutes':
      'Kritik tapşırıq bu müddətdə görülməsə yuxarı ötürülür.',
    'settings.description.Analytics.RetentionDays': 'Analitika hadisələri bu qədər gün saxlanılır.',
    'settings.description.Fiscal.OnlineTerminalId':
      'Mobil (onlayn) satışlar üçün fiskal terminalın identifikatoru.',
    'settings.description.Kiosk.UpdateWindow':
      'Kioskların avtomatik yenilənməsinə icazə verilən saat aralığı.',
    'settings.description.Kiosk.SleepEnabled':
      'Kiosk gecə uzun müddət boş qalanda yuxu rejiminə keçir və aralığın sonunda özü oyanır. İşləyərkən heç vaxt yatmır.',
    'settings.description.Kiosk.SleepWindow':
      'Gecə yuxusunun saat aralığı (kioskun yerli saatı), məs. 23:00-06:00: kiosk yalnız bu aralıqda yatır və aralığın sonunda oyanır.',
    'settings.description.Kiosk.SleepAfterIdleMinutes':
      'Gecə aralığında kiosk bu qədər dəqiqə müştərisiz və çapsız qalandan sonra yatır (5–240).',
    'settings.description.Camera.Mode':
      'Kioskun kamerası nə vaxt yazır: Activity — yalnız kioskda kimsə olanda və ya çap gedəndə (bir dəqiqə əvvəl və sonra ilə), Continuous — fasiləsiz. Kamera hər kiosk üçün ayrıca "Funksiya açarları" bölməsində açılır (kiosk_camera).',
    'settings.description.Camera.RetentionDays':
      'Kamera görüntüsü kioskun diskində bu qədər gün saxlanılır, sonra silinir (1–31).',
    'settings.description.Camera.MaxDiskGb':
      'Görüntünün kioskda tuta biləcəyi ən çox yer (GB, 1–500). Dolanda ən köhnəsi silinir; çap üçün həmişə ən az 3 GB boş qalır.',
    'settings.description.Camera.Resolution':
      'Görüntünün ölçüsü: 640x480, 1280x720 və ya 1920x1080. Böyük ölçü diskdə çox yer tutur.',
    'settings.description.Camera.Fps':
      'Saniyədə kadr sayı (2–30). 10 kadr adətən kifayətdir; çox kadr diskdə çox yer tutur.',
    'settings.description.Camera.Quality':
      'Kamera görüntüsünün keyfiyyəti. Aşağı — ən az yer (orta keyfiyyətin təxminən yarısı), üzlər uzaqdan seçilməyə bilər; Orta — adi istifadə; Yüksək — ən aydın, ən çox yer. Tərpənməz kadrlar hər halda saxlanmır, boş kiosk demək olar yer tutmur.',
    'settings.choice.Camera.Mode.Activity': 'Yalnız kioskda kimsə olanda',
    'settings.choice.Camera.Mode.Continuous': 'Fasiləsiz',
    'settings.choice.Camera.Resolution.640x480': '640 × 480 (az yer)',
    'settings.choice.Camera.Resolution.1280x720': '1280 × 720 (HD, orta yer)',
    'settings.choice.Camera.Resolution.1920x1080': '1920 × 1080 (Full HD, çox yer)',
    'settings.choice.Camera.Quality.Low': 'Aşağı — ən az yer',
    'settings.choice.Camera.Quality.Medium': 'Orta',
    'settings.choice.Camera.Quality.High': 'Yüksək — ən aydın',
    'settings.choice.Notification.MinSeverity.Critical': 'Yalnız kritik',
    'settings.choice.Notification.MinSeverity.High': 'Yüksək və kritik',
    'settings.choice.Notification.MinSeverity.Medium': 'Orta, yüksək və kritik',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.Never': 'Silinmir',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterPrint': 'Çapdan dərhal sonra',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterOneDay': '1 gün sonra',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterSevenDays': '7 gün sonra',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterThirtyDays': '30 gün sonra',
    'settings.choice.Fiscal.TopUpReceiptMode.OnTopUp': 'Balans artırılanda',
    'settings.choice.Fiscal.TopUpReceiptMode.OnService': 'Xidmət göstəriləndə (balansdan ödəniş)',
    'settings.archive.none': 'Yoxdur — yalnız kioskun diski',
    'settings.description.Camera.ArchiveProvider': 'Kamera görüntüsü kioskun diskindən əlavə bu fayl serverinə də yazılır (Saxlama bölməsindəki provayderlərdən biri). Kiosk şifrəli faylı backend-ə göndərir, backend serverə yazır — kioskda heç bir parol saxlanmır. Kiosk səhifəsində hər kiosk üçün ayrıca seçmək olar.',
    'settings.description.Camera.ArchiveRetentionDays': 'Kamera görüntüsü fayl serverində bu qədər gün saxlanılır, sonra silinir (1–365).',
    'settings.description.PhoneUpload.MaxFiles': 'Kioskun QR-ı ilə telefondan bir dəfədə göndərilə bilən ən çox fayl (1–20). Kioskda hər fayl ayrıca ödənilib çap olunur.',
    'settings.description.Mobile.MinVersion': 'Mobil tətbiqin işləyə biləcəyi ən köhnə versiya, məs. 1.2.0. Köhnə tətbiq "Tətbiqi yeniləyin" ekranını görür. Boş qalsa, yalnız backend-in özünün tələb etdiyi versiya yoxlanılır; ondan aşağı qoymaq olmur.',
    'settings.description.Update.CheckIntervalMinutes':
      'Kiosk yeni versiyanı bu intervalla yoxlayır.',
    'settings.description.Update.HealthTimeoutMinutes':
      'Yeniləmədən sonra kioskun sağlam işləməsi bu qədər gözlənilir; olmasa geri qaytarılır.',
    'settings.description.Update.KeepVersions': 'Kioskda saxlanılan əvvəlki versiyaların sayı.',
    'settings.description.Update.MaxIdleWaitMinutes':
      'Boş an (müştərisiz kiosk) bu qədər dəqiqə gözlənilir; sonra yeni müştəri qəbul edilmir, cari müştəri işini bitirir.',
    'settings.description.Logs.MaxUploadMb': 'Kiosk logunun bir yükləmədə ən böyük ölçüsü (sıxılmış, MB).',
    'settings.description.Logs.RetentionDays': 'Kioskdan yüklənmiş loglar bu qədər gün saxlanılır, sonra silinir.',
    'settings.description.Enrollment.TokenTtlHours':
      'Yeni kioskun qoşulma tokeni bu qədər saat etibarlıdır.',
    'settings.description.Kiosk.CrashLoopThreshold':
      'Kiosk tətbiqi 10 dəqiqədə bu qədər dəfə çökərsə təhlükəsiz rejimə keçir.',
  },
  en: {
    'settings.description.Queue.DisplayLimit':
      'How many orders the kiosk screen shows in its queue (3 or 5).',
    'settings.description.Payment.TimeoutMinutes':
      'An unpaid payment request is cancelled after this long.',
    'settings.description.KioskSession.TtlMinutes':
      'A phone-to-kiosk session closes after this much inactivity.',
    'settings.description.Kiosk.IdleResetSeconds':
      'Left untouched, the kiosk returns to its home screen after this long.',
    'settings.description.UserQr.RotationSeconds': 'How often the personal QR code is renewed.',
    'settings.description.PreparedPrint.AutoCancelDays':
      'An order paid in the app and not collected at the kiosk is cancelled after this many days (the money goes back to the balance).',
    'settings.description.Schedule.MaxDaysAhead':
      'How many days ahead a print can be scheduled at most.',
    'settings.description.Schedule.ReminderLeadMinutes':
      'How many minutes before a scheduled print the reminder comes (0 means on time).',
    'settings.description.Schedule.AutoCancelHours':
      'How many hours a due scheduled print waits for an answer before it is cancelled (the money goes back to the balance).',
    'settings.description.Referral.BonusPages': 'Bonus pages given to the user who invites.',
    'settings.description.Referral.InviteeBonusPages': 'Bonus pages given to the invited user.',
    'settings.description.Referral.MaxBonusPagesPerJob':
      'The most bonus pages one print order can use.',
    'settings.description.Referral.MaxRewardsPerMonth':
      'How many referral rewards one inviter can get in a calendar month; 0 means no limit.',
    'settings.description.Refund.VoucherValidDays':
      'How long an anonymous refund voucher stays valid.',
    'settings.description.Refund.ProviderMaxAttempts':
      'How many times a failed refund to a card is retried.',
    'settings.description.Job.SuspectedAfterMinutes':
      'When the kiosk is silent this long, its printing order becomes "Suspected"; no automatic refund, an admin decides.',
    'settings.description.Job.SuspectedAutoResolveHours':
      'A suspected order with no decision after this many hours reminds the admins again.',
    'settings.description.Public.SiteUrl':
      'The address the refund status QR on the kiosk screen opens (e.g. https://neoprint.az).',
    'settings.description.Kiosk.HeartbeatSeconds':
      'How often the kiosk tells the server it is alive.',
    'settings.description.Kiosk.OfflineAfterSeconds':
      'A kiosk silent for this long counts as offline.',
    'settings.description.Kiosk.TelemetrySeconds': 'How often the kiosk sends its status readings.',
    'settings.description.Kiosk.PrinterFaultAfterSeconds':
      "A printer not ready for this many seconds pauses the kiosk: no new orders, and guests' waiting payments are refunded.",
    'settings.description.PrintJob.MaxAutoRetries':
      'How many times in all an order the printer stopped is sent to the printer (1–10). After that it no longer resumes by itself: an incident is opened, and its owner can cancel it and take the money back.',
    'settings.description.Notification.MinSeverity':
      'From this severity up an incident is e-mailed to the accounts that look after the kiosk: Critical, High or Medium. Anything below is shown in the panel only.',
    'settings.description.Notification.TelegramEnabled':
      'The Telegram channel for incident notifications. Off: the channel opens after the pilot and also needs a bot token.',
    'settings.description.Kiosk.TelemetryRetentionDays':
      'How many days of kiosk status history are kept.',
    'settings.description.Kiosk.PrinterEventRetentionDays':
      'How many days printer events (supply replaced, paper refilled, a jam) are kept.',
    'settings.description.Kiosk.ConfigCacheTtlHours':
      'How long the configuration the kiosk remembers stays valid; once stale, the kiosk runs in a limited mode.',
    'settings.description.Payment.ReconcileAfterMinutes':
      'Payments with an unknown status are checked with the bank after this long.',
    'settings.description.Retention.StateTransitionDays':
      'How many days the history of status changes is kept.',
    'settings.description.Retention.ProviderEventDays':
      'How many days the records of payment provider notifications are kept.',
    'settings.description.Files.DefaultMaxSizeMb':
      'The largest file (MB) for mobile uploads and kiosks without a limit of their own.',
    'settings.description.Files.DefaultMaxPages':
      'The most pages for mobile uploads and kiosks without a limit of their own.',
    'settings.description.Files.UserQuotaGb': 'The total size of files each user can keep (GB).',
    'settings.description.Files.AllowedFormats': 'The file formats that are accepted.',
    'settings.description.Files.VersionsToKeep': 'How many edited versions of each file are kept.',
    'settings.description.Files.CleanupDryRun':
      'When on, the file cleanup deletes nothing and only lists what it would delete on the Background jobs page.',
    'settings.description.Files.CleanupGraceHours':
      'An unused object younger than this many hours is not deleted (its write may not have finished).',
    'settings.description.Map.StyleUrl':
      "The map style address (https). Default: OpenFreeMap. Changed when moving to an own tile server; NEOPRINT_MAP_ORIGIN in the panel's CSP must follow.",
    'settings.description.Map.Attribution':
      'The attribution under the map: "text|https-address" parts separated by ";". Each part is shown as a link; the OpenStreetMap link cannot be removed.',
    'settings.description.Storage.SyncParallelism':
      'How many objects a storage synchronisation copies at once.',
    'settings.description.Storage.SourceRetentionDays':
      'How many days files stay on the old provider after a migration.',
    'settings.description.Storage.ReconciliationCron':
      'When the two providers are compared each night in mirror mode (cron).',
    'settings.description.Layout.DefaultMarginMm': 'The default margin in the page layout (mm).',
    'settings.description.Privacy.SensitiveAutoDeleteDefault':
      'The default automatic deletion rule for sensitive scans.',
    'settings.description.Privacy.AccountDeletionGraceHours':
      'After an account is deleted, its files are removed for good after this long.',
    'settings.description.Privacy.ExportMaxMegabytes':
      'Up to this size (MB) the files go into a "Download my data" archive; above it they are only listed.',
    'settings.description.Fiscal.Enabled': 'Sales get a fiscal receipt.',
    'settings.description.Fiscal.TopUpReceiptMode':
      'Fiscal receipt when the balance is topped up (OnTopUp) or when the service is given (OnService).',
    'settings.description.Fiscal.MaxPendingMinutes':
      'A sale without a fiscal receipt after this long opens an incident.',
    'settings.description.Paper.BlockWhenInsufficient':
      'The kiosk refuses an order it does not have enough paper for.',
    'settings.description.Service.ForecastLeadHours':
      'A service task is created when the paper is forecast to run out within this many hours.',
    'settings.description.Service.TaskOverdueEscalationMinutes':
      'A critical task not done within this long is escalated.',
    'settings.description.Analytics.RetentionDays': 'How many days analytics events are kept.',
    'settings.description.Fiscal.OnlineTerminalId':
      'The fiscal terminal identifier for mobile (online) sales.',
    'settings.description.Kiosk.UpdateWindow': 'The hours in which kiosks may update themselves.',
    'settings.description.Kiosk.SleepEnabled':
      'At night a kiosk that stays idle goes to sleep and wakes itself at the end of the window. It never sleeps while it works.',
    'settings.description.Kiosk.SleepWindow':
      'The night window (the kiosk\'s local time), e.g. 23:00-06:00: the kiosk sleeps only within it and wakes at its end.',
    'settings.description.Kiosk.SleepAfterIdleMinutes':
      'In the night window the kiosk sleeps after this many minutes with no customer and nothing printing (5–240).',
    'settings.description.Camera.Mode':
      'When the kiosk camera records: Activity - only while somebody is at the kiosk or it prints (with a minute before and after), Continuous - all the time. The camera is turned on kiosk by kiosk with a feature flag (kiosk_camera).',
    'settings.description.Camera.RetentionDays':
      'Camera footage stays on the kiosk disk for this many days, then is deleted (1–31).',
    'settings.description.Camera.MaxDiskGb':
      'The most space the footage may take on the kiosk (GB, 1–500). When full, the oldest goes first; at least 3 GB always stays free for printing.',
    'settings.description.Camera.Resolution':
      'The picture size: 640x480, 1280x720 or 1920x1080. A larger size takes more disk.',
    'settings.description.Camera.Fps':
      'Frames per second (2–30). 10 is usually enough; more frames take more disk.',
    'settings.description.Camera.Quality':
      'The camera footage quality. Low - least space (about half of Medium), faces may not be clear from afar; Medium - everyday use; High - sharpest, most space. Still frames are never stored, so an empty kiosk takes almost no space.',
    'settings.choice.Camera.Mode.Activity': 'Only while somebody is at the kiosk',
    'settings.choice.Camera.Mode.Continuous': 'Continuous',
    'settings.choice.Camera.Resolution.640x480': '640 × 480 (little space)',
    'settings.choice.Camera.Resolution.1280x720': '1280 × 720 (HD, medium space)',
    'settings.choice.Camera.Resolution.1920x1080': '1920 × 1080 (Full HD, much space)',
    'settings.choice.Camera.Quality.Low': 'Low - least space',
    'settings.choice.Camera.Quality.Medium': 'Medium',
    'settings.choice.Camera.Quality.High': 'High - sharpest',
    'settings.choice.Notification.MinSeverity.Critical': 'Critical only',
    'settings.choice.Notification.MinSeverity.High': 'High and critical',
    'settings.choice.Notification.MinSeverity.Medium': 'Medium, high and critical',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.Never': 'Not deleted',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterPrint': 'Right after printing',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterOneDay': 'After 1 day',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterSevenDays': 'After 7 days',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterThirtyDays': 'After 30 days',
    'settings.choice.Fiscal.TopUpReceiptMode.OnTopUp': 'When the balance is topped up',
    'settings.choice.Fiscal.TopUpReceiptMode.OnService': 'When a service is given (paid from the balance)',
    'settings.archive.none': 'None - the kiosk disk only',
    'settings.description.Camera.ArchiveProvider': 'Camera footage is also written to this file server besides the kiosk disk (one of the providers on the Storage page). The kiosk sends the encrypted file to the backend and the backend writes it - no password is kept on the kiosk. Each kiosk can have its own on the kiosk page.',
    'settings.description.Camera.ArchiveRetentionDays': 'Camera footage stays on the file server for this many days, then is deleted (1–365).',
    'settings.description.PhoneUpload.MaxFiles': 'The most files a phone may send at once through the kiosk QR (1–20). Each is paid and printed on its own at the kiosk.',
    'settings.description.Mobile.MinVersion': 'The oldest mobile app version that may be used, e.g. 1.2.0. An older app shows the "Update the app" screen. Left empty, only the version the backend itself needs is checked; it cannot be set lower than that.',
    'settings.description.Update.CheckIntervalMinutes':
      'How often the kiosk checks for a new version.',
    'settings.description.Update.HealthTimeoutMinutes':
      'How long a kiosk has to run healthily after an update before it is rolled back.',
    'settings.description.Update.KeepVersions': 'How many earlier versions the kiosk keeps.',
    'settings.description.Update.MaxIdleWaitMinutes':
      'How long an idle moment (no customer) is waited for; after that no new customer is taken and the one there finishes.',
    'settings.description.Logs.MaxUploadMb': 'The largest kiosk log upload (compressed, MB).',
    'settings.description.Logs.RetentionDays': 'Kiosk logs are kept this many days, then deleted.',
    'settings.description.Enrollment.TokenTtlHours':
      'How many hours an enrollment token for a new kiosk stays valid.',
    'settings.description.Kiosk.CrashLoopThreshold':
      'If the kiosk app crashes this many times in 10 minutes it switches to safe mode.',
  },
  ru: {
    'settings.description.Queue.DisplayLimit':
      'Сколько заказов показывает очередь на экране киоска (3 или 5).',
    'settings.description.Payment.TimeoutMinutes':
      'Неоплаченный запрос на оплату отменяется через это время.',
    'settings.description.KioskSession.TtlMinutes':
      'Сессия телефона с киоском закрывается после такого бездействия.',
    'settings.description.Kiosk.IdleResetSeconds':
      'Без касаний киоск возвращается на главный экран через это время.',
    'settings.description.UserQr.RotationSeconds': 'Как часто обновляется личный QR-код.',
    'settings.description.PreparedPrint.AutoCancelDays':
      'Заказ, оплаченный в приложении и не забранный в киоске, отменяется через столько дней (деньги возвращаются на баланс).',
    'settings.description.Schedule.MaxDaysAhead':
      'На сколько дней вперёд максимум можно запланировать печать.',
    'settings.description.Schedule.ReminderLeadMinutes':
      'За сколько минут до печати по расписанию приходит напоминание (0 — в назначенное время).',
    'settings.description.Schedule.AutoCancelHours':
      'Через сколько часов без ответа наступившая печать по расписанию отменяется (деньги возвращаются на баланс).',
    'settings.description.Referral.BonusPages': 'Бонусные страницы пригласившему пользователю.',
    'settings.description.Referral.InviteeBonusPages':
      'Бонусные страницы приглашённому пользователю.',
    'settings.description.Referral.MaxBonusPagesPerJob':
      'Максимум бонусных страниц в одном заказе печати.',
    'settings.description.Referral.MaxRewardsPerMonth':
      'Сколько реферальных наград может получить один пригласивший за календарный месяц; 0 — без ограничения.',
    'settings.description.Refund.VoucherValidDays': 'Срок действия анонимного ваучера на возврат.',
    'settings.description.Refund.ProviderMaxAttempts':
      'Сколько раз повторяется неудачный возврат на карту.',
    'settings.description.Job.SuspectedAfterMinutes':
      'Если киоск молчит столько минут, печатающийся заказ становится «Подозрительным»; автоматического возврата нет, решает администратор.',
    'settings.description.Job.SuspectedAutoResolveHours':
      'Подозрительный заказ без решения через столько часов снова напоминает администраторам.',
    'settings.description.Public.SiteUrl':
      'Адрес, который открывает QR статуса возврата на экране киоска (например, https://neoprint.az).',
    'settings.description.Kiosk.HeartbeatSeconds':
      'Как часто киоск сообщает серверу, что он работает.',
    'settings.description.Kiosk.OfflineAfterSeconds':
      'Киоск без связи дольше этого времени считается недоступным.',
    'settings.description.Kiosk.TelemetrySeconds':
      'Как часто киоск отправляет данные о своём состоянии.',
    'settings.description.Kiosk.PrinterFaultAfterSeconds':
      'Если принтер не готов столько секунд, киоск останавливается: новые заказы не принимаются, ожидающие платежи гостей возвращаются.',
    'settings.description.PrintJob.MaxAutoRetries':
      'Сколько всего раз заказ, остановленный принтером, отправляется на печать (1–10). После этого он сам не продолжается: открывается инцидент, а владелец может отменить заказ и вернуть деньги.',
    'settings.description.Notification.MinSeverity':
      'Начиная с этого уровня инцидент отправляется по email учётным записям, которые следят за киоском. Значение: Critical (Критический), High (Высокий) или Medium (Средний). Менее серьёзные видны только в панели.',
    'settings.description.Notification.TelegramEnabled':
      'Канал Telegram для уведомлений об инцидентах. Выключен: канал откроется после пилота, для него нужен ещё и токен бота.',
    'settings.description.Kiosk.TelemetryRetentionDays':
      'Сколько дней хранится история состояния киосков.',
    'settings.description.Kiosk.PrinterEventRetentionDays':
      'Сколько дней хранятся события принтера (замена картриджа, загрузка бумаги, замятие).',
    'settings.description.Kiosk.ConfigCacheTtlHours':
      'Сколько действует конфигурация, сохранённая в киоске; устаревшая переводит киоск в ограниченный режим.',
    'settings.description.Payment.ReconcileAfterMinutes':
      'Платежи с неизвестным статусом сверяются с банком через это время.',
    'settings.description.Retention.StateTransitionDays':
      'Сколько дней хранится история смены состояний.',
    'settings.description.Retention.ProviderEventDays':
      'Сколько дней хранятся записи уведомлений платёжного провайдера.',
    'settings.description.Files.DefaultMaxSizeMb':
      'Наибольший размер файла (МБ) для мобильной загрузки и киосков без своего лимита.',
    'settings.description.Files.DefaultMaxPages':
      'Наибольшее число страниц для мобильной загрузки и киосков без своего лимита.',
    'settings.description.Files.UserQuotaGb':
      'Общий объём файлов, который может хранить пользователь (ГБ).',
    'settings.description.Files.AllowedFormats': 'Принимаемые форматы файлов.',
    'settings.description.Files.VersionsToKeep':
      'Сколько отредактированных версий каждого файла хранится.',
    'settings.description.Files.CleanupDryRun':
      'Если включено, очистка файлов ничего не удаляет, а только показывает на странице «Фоновые задачи», что удалила бы.',
    'settings.description.Files.CleanupGraceHours':
      'Неиспользуемый объект моложе стольких часов не удаляется (его запись может быть не закончена).',
    'settings.description.Map.StyleUrl':
      'Адрес стиля карты (https). По умолчанию — OpenFreeMap. Меняется при переходе на свой сервер тайлов; NEOPRINT_MAP_ORIGIN в CSP панели тоже нужно обновить.',
    'settings.description.Map.Attribution':
      'Атрибуция под картой: части «текст|https-адрес» через «;». Каждая часть показывается ссылкой; ссылку OpenStreetMap удалить нельзя.',
    'settings.description.Storage.SyncParallelism':
      'Сколько объектов копируется одновременно при синхронизации хранилища.',
    'settings.description.Storage.SourceRetentionDays':
      'Сколько дней файлы остаются у старого поставщика после миграции.',
    'settings.description.Storage.ReconciliationCron':
      'Когда в зеркальном режиме каждую ночь сверяются два поставщика (cron).',
    'settings.description.Layout.DefaultMarginMm': 'Поле по умолчанию в макете страницы (мм).',
    'settings.description.Privacy.SensitiveAutoDeleteDefault':
      'Правило автоматического удаления для конфиденциальных сканов по умолчанию.',
    'settings.description.Privacy.AccountDeletionGraceHours':
      'После удаления учётной записи её файлы окончательно удаляются через это время.',
    'settings.description.Privacy.ExportMaxMegabytes':
      'До этого размера (МБ) файлы входят в архив «Скачать мои данные»; если больше — только их список.',
    'settings.description.Fiscal.Enabled': 'Для продаж выбивается фискальный чек.',
    'settings.description.Fiscal.TopUpReceiptMode':
      'Фискальный чек при пополнении баланса (OnTopUp) или при оказании услуги (OnService).',
    'settings.description.Fiscal.MaxPendingMinutes':
      'Если чек по продаже не выбит за это время, открывается инцидент.',
    'settings.description.Paper.BlockWhenInsufficient':
      'Киоск не принимает заказ, если бумаги не хватает.',
    'settings.description.Service.ForecastLeadHours':
      'Сервисная задача создаётся, когда бумага по прогнозу закончится в течение стольких часов.',
    'settings.description.Service.TaskOverdueEscalationMinutes':
      'Критическая задача, не выполненная за это время, передаётся выше.',
    'settings.description.Analytics.RetentionDays': 'Сколько дней хранятся события аналитики.',
    'settings.description.Fiscal.OnlineTerminalId':
      'Идентификатор фискального терминала для мобильных (онлайн) продаж.',
    'settings.description.Kiosk.UpdateWindow':
      'Часы, в которые киоскам разрешено обновляться автоматически.',
    'settings.description.Kiosk.SleepEnabled':
      'Ночью простаивающий киоск переходит в спящий режим и сам просыпается в конце интервала. Во время работы он не засыпает.',
    'settings.description.Kiosk.SleepWindow':
      'Ночной интервал (местное время киоска), например 23:00-06:00: киоск засыпает только в нём и просыпается в его конце.',
    'settings.description.Kiosk.SleepAfterIdleMinutes':
      'В ночном интервале киоск засыпает после стольких минут без клиентов и печати (5–240).',
    'settings.description.Camera.Mode':
      'Когда пишет камера киоска: Activity — только когда у киоска кто-то есть или идёт печать (с минутой до и после), Continuous — непрерывно. Камера включается для каждого киоска через feature flag (kiosk_camera).',
    'settings.description.Camera.RetentionDays':
      'Видео хранится на диске киоска столько дней, затем удаляется (1–31).',
    'settings.description.Camera.MaxDiskGb':
      'Сколько места видео может занимать на киоске (ГБ, 1–500). При заполнении удаляется самое старое; для печати всегда остаётся не меньше 3 ГБ.',
    'settings.description.Camera.Resolution':
      'Размер изображения: 640x480, 1280x720 или 1920x1080. Больший размер занимает больше места.',
    'settings.description.Camera.Fps':
      'Кадров в секунду (2–30). Обычно хватает 10; больше кадров — больше места на диске.',
    'settings.description.Camera.Quality':
      'Качество видео камеры. Низкое — меньше всего места (примерно половина среднего), лица издалека могут быть неразличимы; Среднее — обычное использование; Высокое — самое чёткое, больше всего места. Неподвижные кадры не сохраняются, поэтому пустой киоск почти не занимает места.',
    'settings.choice.Camera.Mode.Activity': 'Только когда у киоска кто-то есть',
    'settings.choice.Camera.Mode.Continuous': 'Непрерывно',
    'settings.choice.Camera.Resolution.640x480': '640 × 480 (мало места)',
    'settings.choice.Camera.Resolution.1280x720': '1280 × 720 (HD, среднее место)',
    'settings.choice.Camera.Resolution.1920x1080': '1920 × 1080 (Full HD, много места)',
    'settings.choice.Camera.Quality.Low': 'Низкое — меньше всего места',
    'settings.choice.Camera.Quality.Medium': 'Среднее',
    'settings.choice.Camera.Quality.High': 'Высокое — самое чёткое',
    'settings.choice.Notification.MinSeverity.Critical': 'Только критические',
    'settings.choice.Notification.MinSeverity.High': 'Высокие и критические',
    'settings.choice.Notification.MinSeverity.Medium': 'Средние, высокие и критические',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.Never': 'Не удаляются',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterPrint': 'Сразу после печати',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterOneDay': 'Через 1 день',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterSevenDays': 'Через 7 дней',
    'settings.choice.Privacy.SensitiveAutoDeleteDefault.AfterThirtyDays': 'Через 30 дней',
    'settings.choice.Fiscal.TopUpReceiptMode.OnTopUp': 'При пополнении баланса',
    'settings.choice.Fiscal.TopUpReceiptMode.OnService': 'При оказании услуги (оплата с баланса)',
    'settings.archive.none': 'Нет — только диск киоска',
    'settings.description.Camera.ArchiveProvider': 'Видео камеры кроме диска киоска записывается и на этот файловый сервер (один из поставщиков на странице «Хранилище»). Киоск отправляет зашифрованный файл в backend, backend записывает его на сервер — на киоске не хранится никаких паролей. Для каждого киоска можно выбрать свой на странице киоска.',
    'settings.description.Camera.ArchiveRetentionDays': 'Видео хранится на файловом сервере столько дней, затем удаляется (1–365).',
    'settings.description.PhoneUpload.MaxFiles': 'Сколько файлов можно отправить с телефона за раз через QR киоска (1–20). Каждый оплачивается и печатается на киоске отдельно.',
    'settings.description.Mobile.MinVersion': 'Самая старая версия мобильного приложения, которой можно пользоваться, например 1.2.0. Старое приложение показывает экран «Обновите приложение». Если пусто, проверяется только версия, которую требует сам backend; ниже неё задать нельзя.',
    'settings.description.Update.CheckIntervalMinutes':
      'Как часто киоск проверяет наличие новой версии.',
    'settings.description.Update.HealthTimeoutMinutes':
      'Сколько киоск должен стабильно работать после обновления, иначе оно откатывается.',
    'settings.description.Update.KeepVersions': 'Сколько предыдущих версий хранится в киоске.',
    'settings.description.Update.MaxIdleWaitMinutes':
      'Сколько минут ждать момента без клиентов; после этого новые клиенты не принимаются, текущий завершает работу.',
    'settings.description.Logs.MaxUploadMb': 'Наибольший размер одной выгрузки журнала киоска (в сжатом виде, МБ).',
    'settings.description.Logs.RetentionDays': 'Журналы киоска хранятся столько дней, затем удаляются.',
    'settings.description.Enrollment.TokenTtlHours':
      'Сколько часов действует токен подключения нового киоска.',
    'settings.description.Kiosk.CrashLoopThreshold':
      'Если приложение киоска падает столько раз за 10 минут, оно переходит в безопасный режим.',
  },
};
