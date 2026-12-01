# Pragma LMS — 10 Dəqiqəlik Canlı Demo Ssenarisi

## Hazırlıq (Demodan 2 dəqiqə əvvəl)
1. API və Portalı işə salın: `dotnet run --project src/Pragma.API` (`http://localhost:5298/portal/index.html`).
2. Admin MVC Panelini ayrı terminalda işə salın: `dotnet run --project src/Pragma.Admin` (`http://localhost:5089`).
3. Brauzerdə 2 ayrı profil və ya gizli (Incognito) pəncərə açın: Pəncərə 1 → Admin (`localhost:5089`) və Müəllim (`localhost:5298/portal/index.html`); Pəncərə 2 → Tələbə (`student@pragma.edu.az` / `leyla@pragma.edu.az`).
4. Demo parolları yalnız `dotnet user-secrets` (`Seed:AdminPassword` və `Seed:DefaultPassword`) mənbəsindən götürülür.

---

## A) Admin MVC Paneli (`http://localhost:5089`)
| Ünvan | Hesab | Nə basılır | Nə görünməlidir | Demo zamanı deyiləcək 1 cümlə |
| :--- | :--- | :--- | :--- | :--- |
| `localhost:5089/Dashboard` | `admin@pragma.edu.az` (`Seed:AdminPassword`) | Dashboard səhifəsini açın və Excel ixracı düyməsini sıxın `(yoxla)` | Ümumi statistika kartları və `.xlsx` hesabat faylı | "Admin paneli DB-yə birbaşa toxunmur, bütün statistikaları və Excel hesabatlarını API üzərindən alır." |
| `localhost:5089/Courses` | `admin@pragma.edu.az` | Kurslardan birində redaktə / modul-dərs ağacını açın | Kursun modulları, dərsləri və nəşr statusu | "Kurrikulum modul və dərs ağacı şəklində idarə olunur və dərhal portalda əks olunur." |
| `localhost:5089/Categories` | `admin@pragma.edu.az` | Kateqoriyalar bölməsini açın | Çoxdilli kateqoriya siyahısı və yaratma/redaktə | "Kataloqdakı bütün kateqoriyalar AZ, EN və RU tərcümələri ilə saxlanılır." |
| `localhost:5089/Cohorts` | `admin@pragma.edu.az` | Yeni kohort yaradın və tələbə qeydiyyatı əlavə edin | Kohort çəkiləri (30/30/40), qayıb limiti (6) və tələbə siyahısı | "Akademik qaydalar kohort səviyyəsində konfiqurasiya edilir və serverdə qorunur." |
| `localhost:5089/Users` | `admin@pragma.edu.az` | İstifadəçilər siyahısından bir istifadəçidə rol və Pro statusuna baxın | İstifadəçi rolları (`Student`, `Teacher`, `Instructor`, `Admin`) və Pro statusu | "Admin rolları və Pro abunəlik statusunu mərkəzləşdirilmiş şəkildə idarə edir." |
| `localhost:5089/Announcements` | `admin@pragma.edu.az` | Yeni qlobal və ya kohort elanı yaradın | Yaradılmış elan siyahıda və tələbə portalında görünür | "Elanlar rol və kohort üzrə hədəflənir, pinlənə bilir." |
| `localhost:5089/Audit` | `admin@pragma.edu.az` | Audit jurnalı səhifəsini açın və filtr tətbiq edin | Tarix, əməliyyat və istifadəçi üzrə audit qeydləri | "Hər kritik dəyişiklik, o cümlədən qrupdan çıxarılma və bərpa `AuditLog`-a yazılır." |
| `localhost:5089/Certificates` | `admin@pragma.edu.az` | Sertifikat reyestrini açın | Verilmiş diplom/iştirak sertifikatları və ləğvetmə seçimi | "Admin sertifikatları izləyə və səbəb göstərərək ləğv edə bilir." |

---

## B) Müəllim Portalı (`http://localhost:5298/portal/index.html`)
| Ünvan | Hesab | Nə basılır | Nə görünməlidir | Demo zamanı deyiləcək 1 cümlə |
| :--- | :--- | :--- | :--- | :--- |
| `localhost:5298/portal/index.html` | `teacher@pragma.edu.az` (`Seed:DefaultPassword`) | Sol menyudan `Müəllim Kabineti` → `Qruplarım & Dərs Saatları` | Müəllimin təyin olunduğu qruplar və cədvəl | "Müəllim yalnız özünə təyin edilmiş kohortları və cədvəlləri görür." |
| `localhost:5298/portal/index.html#teacher` | `teacher@pragma.edu.az` | `Qrup Jurnalı` tabını açın, davamiyyət və mini/final balı yazın | `Present/Late/Absent/Excused` statusları və yekun bal hesablanması | "3 gecikmə 1 qayıb sayılır, limit aşıldıqda tələbə avtomatik `Dropped` olur." |
| `localhost:5298/portal/index.html#teacher` | `teacher@pragma.edu.az` | Qrup daxilində `Yeni Canlı Dərs Planlaşdır` düyməsini sıxın | Kohort seçimi dropdown-u ilə canlı dərs kartı | "Canlı dərs konkret kohorta bağlanır və yalnız həmin qrupun tələbələri görür." |
| `localhost:5298/portal/index.html#groups` | `teacher@pragma.edu.az` | Sol menyuda `Qruplarım` | Qrup kartları (FE-101, BE-102): rəngli banner, kurs adı, müəllim avatarı, «Növbəti dərs», tələbə sayı | "Qruplarım Google Classroom üslubunda hər kohort üçün ayrıca otaq verir." |
| `#groups/<FE-101 id>` | `teacher@pragma.edu.az` | `FE-101` kartına klik → `Dərslər` tabı → `+ Dərs planla` | Modal açılır, qrup dropdown-u FE-101 seçilmiş və kilidli, altında «Qrup səhifəsindən açıldığı üçün…» qeydi | "Qrup səhifəsindən planlananda kohort avtomatik seçilir və dəyişdirilə bilmir." |
| `#groups/<FE-101 id>` | `teacher@pragma.edu.az` | Sağ paneldə `Dərsi indi başlat` | Əsas sütunun üstündə 16:9 video otağı (8x8.vc / JaaS), `Tam ekran` və `Otaqdan çıx` düymələri, «● CANLI» nişanı | "Müəllim planlı dərs gözləmədən istənilən an canlı dərsi başlada bilər." |
| `#groups/<FE-101 id>` (zəngdə) | `teacher@pragma.edu.az` | `Axın` → `Dərslər` → `İştirakçılar` tablarını dəyişin | Video otağı yerində qalır, iştirakçılarda müəllim yuxarıda, e-poçt göstərilmir | "Tab dəyişəndə zəng kəsilmir, şəxsi məlumat (e-poçt) gizlidir." |
| `#groups/<FE-101 id>` (zəngdə) | `teacher@pragma.edu.az` | `Hamı üçün bitir` → təsdiq pəncərəsində `OK` | Video otağı bağlanır, «Canlı dərs başa çatdı.» bildirişi; `Otaqdan çıx` altında 2 dəqiqə qaydası qeydi | "Müəllim çıxıb 120 saniyə ərzində qayıtmasa (heartbeat yoxdursa) dərs avtomatik bitir." |
| `#groups/<FE-101 id>` | `student@pragma.edu.az` (ayrı brauzer / gizli pəncərə) | Sol menyuda `Qruplarım` → `FE-101` | Yalnız öz qrupları görünür (BE-201 yoxdur); sağ paneldə passiv düymə «Müəllim hələ dərsə qoşulmayıb.» | "Tələbə yalnız aktiv üzv olduğu qrupları görür və müəllimdən əvvəl otağa girə bilmir." |
| `#groups/<FE-101 id>` | `student@pragma.edu.az` | Müəllim dərsi başladandan sonra ≤15–20 san gözləyin → `Canlı dərsə qoşul` | Düymə avtomatik aktivləşir («Canlı dərs başladı» bildirişi), klikdə eyni video otağı açılır | "Status polling ilə yenilənir, səhifəni yeniləməyə ehtiyac yoxdur." |
| `#groups/<FE-101 id>` | `student@pragma.edu.az` | Müəllim `Hamı üçün bitir` edəndə gözləyin | Tələbədə zəng özü bağlanır, «Canlı dərs başa çatdı.» bildirişi, düymə yenidən passiv olur | "Dərs bitəndə bütün iştirakçılar avtomatik otaqdan çıxarılır." |
| `#groups/<BE-201 id>` (birbaşa ünvan) | `student@pragma.edu.az` | Admin-dən götürülmüş BE-201 ünvanını tələbə brauzerində açın | «Qrup tapılmadı və ya icazəniz yoxdur» və `Geri` düyməsi | "Başqasının qrupuna birbaşa link ilə də daxil olmaq mümkün deyil (server 403)." |

---

## C) Tələbə Portalı (`http://localhost:5298/portal/index.html`)
| Ünvan | Hesab | Nə basılır | Nə görünməlidir | Demo zamanı deyiləcək 1 cümlə |
| :--- | :--- | :--- | :--- | :--- |
| `localhost:5298/portal/index.html#catalog` | `student@pragma.edu.az` (`Seed:DefaultPassword`) | `Kurslar Kataloqu` bölməsini açın | Kurs kartları, Pro nişanları və filtrlər | "Kataloqda pulsuz və Pro kurslar ayrılır, Pro olmayan tələbə Pro kursa yazıla bilmir." |
| `localhost:5298/portal/index.html#dashboard` | `student@pragma.edu.az` | `Mənim Dərslərim` → kurs və dərs seçin | Video/mətn pleyeri, dərs qeydləri və tamamlama işarəsi | "Tələbə dərs izlədikcə qeydlər aparır və irəliləyiş avtomatik yadda saxlanılır." |
| `localhost:5298/portal/index.html` (Pleyer / AI vidcet) | `student@pragma.edu.az` | Pleyerdə `AI` tabını və ya üzən AI vidcetini açın, sual verin | Gemini / Fallback AI mentor cavabı | "AI Mentor dərs kontekstinə və akademik qaydalara uyğun ani izah verir." |
| `localhost:5298/portal/index.html` (Pleyer Quiz) | `student@pragma.edu.az` | Quiz tabında test suallarını cavablayın | Quiz nəticəsi və ən yaxşı cəhdin bal hesabına təsiri | "Quiz nəticələri avtomatik hesablanır və yekun balın 30%-ni təşkil edir." |
| `localhost:5298/portal/index.html#leaderboard` | `leyla@pragma.edu.az` (`Seed:DefaultPassword`) | `Liderlər Cədvəli` və `Mənim Dərslərim` (elanlar/XP/streak) | Streak, XP, nişanlar və yalnız açıq profilli liderlər | "Gamifikasiya tələbə motivasiyasını artırır, gizli profillər isə liderlər cədvəlindən çıxarılır." |
| `localhost:5298/portal/index.html#settings` | `student@pragma.edu.az` | `Ayarlar` bölməsində dil (`AZ/EN/RU`), tema (`Light/Dark/System`) və məxfiliyi dəyişin | Dərhal yenilənən UI dili, tema və profil görünürlüyü | "Portal tam 3 dildə işləyir və istifadəçi məxfiliyinə tam nəzarət edir." |
| `localhost:5298/verify/{kod}` | İctimai / `student@pragma.edu.az` | `Profilim` bölməsindən sertifikatı açın və ya `/verify/{kod}` ünvanına keçin | QR kodlu PDF və ictimai doğrulama səhifəsi | "Hər diplom və iştirak sertifikatı unikal kod və QR vasitəsilə ictimai doğrulana bilir." |

---

## D) Demo zamanı yarana biləcək problemlər və tez həllər
| Problem | Səbəb | Tez həll |
| :--- | :--- | :--- |
| `Address already in use` (`5298` / `5089`) | Köhnə dotnet prosesi açıq qalıb | `Get-Process dotnet \| Stop-Process` edib layihələri yenidən başladın |
| JaaS video otağı açılmır / token xətası | `JaaS:AppId`, `KeyId` və ya `PrivateKey` user-secrets-də yoxdur | `dotnet user-secrets list --project src/Pragma.API` yoxlayın və ya fallback `MeetingUrl` (`https://meet.jit.si/...`) istifadə edin |
| Demo video qeyd/link açılmır (`Video unavailable`) | Xarici video linki məhdudlaşıb və ya şəbəkə yoxdur | Lokal statik dərs və ya etibarlı YouTube/Jitsi test linki ilə davam edin |
| `Jwt:SecretKey` və ya seed xətası | `user-secrets` təyin olunmayıb | `./scripts/setup-dev.ps1` işə salın və bazanı yeniləyin |
