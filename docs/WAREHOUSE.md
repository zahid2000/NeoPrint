# Anbar — necə işləyir (T-520)

Bu sənəd anbar hissəsinin hər ekranını, hər sahə və düymənin nə iş gördüyünü, nə üçün lazım olduğunu və necə işləməli olduğunu izah edir. Ekran şəkilləri `admin/e2e/warehouse-tour.mjs` ilə real stack-də çəkilib (`docs/screenshots/step-8/t520/`); skript öz kioskunu və məhsullarını yaradır və sonda silir.

## Əsas qayda

Anbar **hərəkətlərlə** sayılır. Məhsulun qalığı (`Stock`) heç vaxt birbaşa yazılmır: hər artım və azalma bir hərəkətdir (alış, operatora vermə, kioskda işlənmə, sayım düzəlişi, silinmə) və "Hərəkətlər" tabında kim, nə vaxt, hansı kiosk üçün, qalıq sonra neçə oldu görünür. Qalıq heç vaxt sıfırdan aşağı düşmür — anbarda olmayanı çıxmaq olmur.

Kağız iki yerdə sayılır və bunlar fərqli şeylərdir:

| Harada | Vahid | Nə deməkdir |
|---|---|---|
| Kioskun lotoku (sayğac) | vərəq | Printerdə indi neçə vərəq var. Hər çap azaldır, doldurma artırır. |
| Anbar | bağlama (və ya seçdiyiniz vahid) | Rəfdə neçə bağlama qalıb. Doldurmada açılan bağlama buradan çıxılır. |

Bu ikisini **"Bir vahiddə vərəq"** (adətən 500) bağlayır: lotoka qoyulan vərəqdən anbardan neçə bağlama çıxdığı hesablanır.

## Admin paneli — "Anbar" səhifəsi

### Məhsullar tabı

![Məhsullar](screenshots/step-8/t520/a01-items.png)

| Sütun / düymə | Nə edir | Nə üçün lazımdır |
|---|---|---|
| **Ad / SKU** | Məhsulun adı və anbar kodu (unikal). | Operator məhsulu adla seçir; SKU mühasibat və təkrarı önləmək üçündür. |
| **Növ** | A4 kağız, A3 kağız, Toner, Drum, Digər. | Operator dialoqları yalnız uyğun növü təklif edir: "Kağız doldur"-da yalnız həmin ölçünün kağızı, "Toner dəyişdirildi"-də toner. |
| **Qalıq** | Rəfdə indi neçə var. Minimumdan azdırsa "Az qalıb" nişanı və səbəbi ("qalıq 2, minimum 3"). | Nə vaxt alış etmək lazım olduğunu göstərir. |
| **Minimal qalıq** | Bu rəqəmdən aşağı düşəndə incident açılır (High, panel + email). | Anbarın vaxtında doldurulması üçün xəbərdarlıq. |
| **Uyğun printerlər** | Toner / drum hansı printer modelinə uyğundur; boşdursa hamısına. | Operatora başqa printerin kartrici təklif olunmasın. |
| **Yer** | Rəf, otaq. | Operator nəyi haradan götürəcəyini bilsin. |
| **Hərəkət** | Qalığı dəyişən hərəkət yazır (aşağıda). | Alış, sayım, silinmə — hamısı izli. |
| **Redaktə (qələm)** | Ad, vahid, minimum və s. dəyişir; **qalığı dəyişmir**. | Qalıq yalnız hərəkətlə dəyişir — tarixçə itməsin. |
| **Yeni məhsul** | Yeni material əlavə edir. | |

### Yeni məhsul

![Yeni məhsul](screenshots/step-8/t520/a02-new-item.png)

| Sahə | Nə yazılır |
|---|---|
| **Ad, SKU** | Məs. "A4 kağız, 500 vərəq", `PAPER-A4-500`. |
| **Növ** | Kağızdırsa ölçüsü (A4 / A3) — operator dialoqu buna görə süzür. |
| **Ölçü vahidi** | Məhsulun **nə ilə** sayıldığı: bağlama, ədəd, qutu… Rəqəm yazılmır ("500" burada səhvdir — T-323). |
| **Bir vahiddə vərəq** | Yalnız kağız üçün: bir bağlamada neçə vərəq (adətən 500). **Doldurmada anbardan çıxılan bağlama bundan hesablanır** — düzgün yazılmalıdır. |
| **Minimal qalıq** | Bundan aşağı düşəndə incident. |
| **Başlanğıc qalıq** | Rəfdə indi neçə var — ilk "Alış" hərəkəti kimi yazılır ("Başlanğıc qalıq" qeydi ilə). |
| **Yer, İstifadədədir** | Söndürülən məhsul operatora təklif olunmur; silinmir (tarixçə qalır). |

### Hərəkət dialoqu

![Hərəkət](screenshots/step-8/t520/a03-movement.png)

| Növ | Qalığa təsiri | Nə vaxt |
|---|---|---|
| **Alış** | + | Anbara mal gəldi. |
| **Operatora verildi** | − | Operator rəfdən götürdü (operator özü "Özümə götürürəm" ilə də yazır). |
| **Kioskda işləndi** | − | Kioska qoyuldu (adətən operator doldurmada avtomatik yazılır; burada əl ilə, kiosk seçilərək). |
| **Sayım düzəlişi** | + və ya − | Rəfi saydınız, kitabdakı ilə fərq var — fərqi işarəsi ilə yazın (məs. −2). |
| **Silindi** | − | Zədələndi, itdi. |

### Hərəkətlər tabı

![Hərəkətlər](screenshots/step-8/t520/a06-movements.png)

Hər hərəkət: vaxt, məhsul, növ, say (+ / −), **qalıq sonra**, kiosk (doldurmada hansı kioska getdiyi) və qeyd. Məhsul və kiosk üzrə süzgəc var. Yuxarıdakı şəkildə: alış +4 → doldurma −1 (KSK-9017) → operatora verildi −1; qalıq 4 → 3 → 2.

Hərəkətlərdən sonra məhsullar siyahısı — qalıq 2, minimum 3, "Az qalıb" və incident dərhal açılıb:

![Hərəkətlərdən sonra](screenshots/step-8/t520/a05-items-after.png)

## Admin paneli — kioskun "Sərf" tabı

![Sərf tabı](screenshots/step-8/t520/a04-kiosk-supplies.png)

Kioskun **lotok sayğacı** (vərəq), son doldurma, proqnoz və son hərəkətlər. Buradakı "Kağız doldur" forması **yalnız sayğacı** düzəldir, anbara toxunmur — anbardan çıxma operatorun işidir (operator panelində). Sayğacı düzəltmək (məs. ilk dəfə saymaq) üçündür.

## Operator paneli (telefon)

### Kiosklarım → "Kağız doldur"

![Kiosklar](screenshots/step-8/t520/o01-kiosks.png)

Hər kartda lotokun vəziyyəti və bir əsas düymə — "Kağız doldur".

![Tam doldur](screenshots/step-8/t520/o02-refill-full.png)

| Sahə | Nə edir |
|---|---|
| **Ölçü** (A4 / A3) | Hansı lotok. Ən çox ehtiyacı olan özü seçilir. |
| **Əlavə et / Tam doldur / Dəqiq say** | Sayğacın necə yazılacağı: *Əlavə et* — qoyduğunuz vərəq sayı; *Tam doldur* — lotok tutumuna qədər, say lazım deyil; *Dəqiq say* — lotoku saydınız, sayğac bu rəqəm olur. |
| **Nəticə sətri** (yeni) | Həmişə yazılır: "Lotoka 380 vərəq əlavə olunur: 120 → 500". Anbar hesabı bu rəqəmdən gedir. |
| **Anbardan çıxılacaq məhsul** | Hansı bağlamadan götürdünüz; altında "Anbarda: 4 bağlama". "Anbardan çıxma" seçsəniz anbar dəyişmir. |
| **Neçə bağlama** (yeni məntiq) | **Vərəqdən özü hesablanır**: 380 vərəq / 500 = 1 bağlama. Açılan bağlama tam sayılır (1 vərəq də olsa, bağlama açılıb — rəfdən çıxıb); 501 vərəq = 2 bağlama. Altında izah: "380 vərəq ≈ 1 bağlama (hər birində 500 vərəq; açılan bağlama tam sayılır)". Rəqəmi dəyişə bilərsiniz — sizin rəqəminiz yazılır, "Vərəqə görə hesabla" düyməsi hesaba qaytarır. |

*Əlavə et* 120 vərəq — yenə 1 bağlama:

![Əlavə et](screenshots/step-8/t520/o03-refill-add.png)

Lotok artmırsa (dolu lotoku yenidən "Tam doldur", sayım az çıxdı) — anbardan heç nə çıxılmır və dialoq bunu deyir:

![Dəqiq say](screenshots/step-8/t520/o03b-refill-count.png)

**Əvvəl necə idi (səhv):** "Neçə bağlama" vərəqlə bağlı deyildi və həmişə 1 gəlirdi. 499/500 lotoka "Tam doldur" 1 vərəq əlavə edirdi, anbardan isə bütöv bağlama çıxırdı; 2000 vərəqlik lotoka 2000 vərəq qoyanda isə anbardan yenə 1 bağlama çıxırdı. Lotokdakı vərəq ilə anbardakı bağlama bir-birini tutmurdu.

### Kioskun səhifəsi → "Toner dəyişdirildi"

![Toner dəyişdirildi](screenshots/step-8/t520/o05-replaced.png)

Nə dəyişdirildi (toner, drum…), hansı (printerin yazdığı ad, məs. "Black Cartridge"), anbardan hansı məhsul və neçə ədəd. Toner səviyyəsini printer özü bildirir — xəbərdarlıq printer yeni kartrici görəndə bağlanır. Anbardan çıxılan kartric "Kioskda işləndi" kimi kioskla birlikdə yazılır.

### Anbar → "Özümə götürürəm"

![Operator anbarı](screenshots/step-8/t520/o06-inventory.png)

Operator rəfdəki materialları, qalığı və yerini görür. "Özümə götürürəm" — rəfdən götürdüyü (məs. maşına yüklədiyi) miqdarı öz adına yazır ("Operatora verildi"). Bunu edibsə, sonra kioskda doldurarkən "Anbardan çıxma" seçməlidir — yoxsa eyni bağlama iki dəfə çıxılar.

![Özümə götürürəm](screenshots/step-8/t520/o07-take.png)

## "Az qalıb" incident-i

Məhsul minimumdan aşağı düşən kimi High incident açılır (Incident-lər səhifəsi + email), qalıq qayıdanda özü bağlanır. **Əvvəl** bu yalnız "Anbar" səhifəsindəki hərəkətlərdə dərhal olurdu; kioskda doldurma, "Toner dəyişdirildi" və tapşırığın tamamlanması anbarı azaldanda incident saatlıq yoxlamanı gözləyirdi. İndi hamısında dərhal açılır.

## Necə yoxlanılır

```
cd admin
node e2e/warehouse-tour.mjs ../docs/screenshots/step-8/t520
```
