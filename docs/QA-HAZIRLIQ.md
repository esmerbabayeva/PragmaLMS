# Pragma LMS — Müdafiə və Texniki Sual-Cavab Hazırlığı (Q&A)

## 1. Arxitektura

### 1.1 Niyə Onion / Clean Architecture seçilib?
Biznes məntiqini (Domain və Application qatlarını) verilənlər bazası, xarici API-lər və UI texnologiyalarından təcrid etmək üçün Onion arxitekturası seçilib. Bu yanaşma xidmətlərin vahid testlərlə (`Pragma.UnitTests`) bazadan asılı olmadan yoxlanmasını və gələcəkdə infrastruktur dəyişikliklərinin biznes qaydalarına təsir etməməsini təmin edir.
- **Fayllar:** `src/Pragma.Domain/Pragma.Domain.csproj`, `src/Pragma.Application/Pragma.Application.csproj`, `src/Pragma.Infrastructure/Pragma.Infrastructure.csproj`

### 1.2 Layihənin qatları və asılılıqların istiqaməti necədir?
Layihə `Domain` (entity, enum, baza interfeyslər), `Application` (DTO, validator, servislər, kontraktlar), `Infrastructure` (EF Core `AppDbContext`, Identity, xarici inteqrasiyalar), `API` (REST endpoint-lər və Portal statik faylları) və `Admin` (MVC idarəetmə paneli) qatlarından ibarətdir. Asılılıqlar yalnız daxilə doğrudur: `Application -> Domain`, `Infrastructure -> Application`, `API -> Application + Infrastructure`, `Admin -> Application + Domain` (Infrastructure-a birbaşa asılılıq yoxdur).
- **Fayllar:** `src/Pragma.API/Pragma.API.csproj`, `src/Pragma.Admin/Pragma.Admin.csproj`, `src/Pragma.Infrastructure/Pragma.Infrastructure.csproj`

### 1.3 Tələbə/Müəllim Portalı (Alpine.js SPA) ilə Admin Paneli (MVC) arasında fərq nədir?
Tələbə və müəllim portalı `src/Pragma.API/wwwroot/portal/index.html` üzərində HTML5, Tailwind CSS və Alpine.js 3 ilə qurulmuş yüngül SPA-dır və birbaşa REST API-yə (`apiFetch` / `PragmaApi`) müraciət edir. Admin Paneli isə ayrıca ASP.NET Core MVC layihəsidir (`Pragma.Admin`, port `5089`), server-side Razor görünüşləri və cookie/sessiya əsaslı idarəetmə axını ilə işləyir.
- **Fayllar:** `src/Pragma.API/wwwroot/portal/index.html`, `src/Pragma.Admin/Properties/launchSettings.json`, `src/Pragma.API/Properties/launchSettings.json`

### 1.4 Admin MVC layihəsi niyə DB-yə birbaşa toxunmur və `IPragmaApiClient` ilə işləyir?
`Pragma.Admin` layihəsinin `Pragma.Infrastructure` və `AppDbContext`-ə heç bir asılılığı yoxdur; bütün əməliyyatları typed `IPragmaApiClient` (`HttpClient`) üzərindən `Pragma.API`-yə göndərir. Bu, bütün biznes validasiyalarının, rol/ownership yoxlamalarının, audit loqlamanın və keş invalidasiyasının yalnız API-də tək mənbədə qalmasını təmin edir.
- **Fayllar:** `src/Pragma.Admin/Pragma.Admin.csproj`, `src/Pragma.Admin/Controllers/AccountController.cs`, `src/Pragma.Admin/Controllers/AnnouncementsController.cs`

### 1.5 EF Core və miqrasiyalar API başlayanda necə tətbiq olunur?
Verilənlər bazası SQL Server / LocalDB üzərində EF Core Code-First yanaşması ilə idarə olunur və bütün sxem dəyişiklikləri `Migrations` qovluğunda saxlanılır. `Pragma.API` işə düşəndə başlanğıc blokunda `await context.Database.MigrateAsync()` çağırılır ki, gözləyən miqrasiyalar avtomatik tətbiq olunsun və ardınca ilkin seed məlumatları yaradılsın.
- **Fayllar:** `src/Pragma.API/Program.cs`, `src/Pragma.Infrastructure/Persistence/AppDbContext.cs`

### 1.6 Çoxdillilik (i18n: AZ/EN/RU) necə təşkil olunub?
Portalda tərcümə lüğətləri `window.PragmaI18n.az`, `.en`, `.ru` obyektləri şəklində ayrıca JS fayllarında saxlanılır və `i18n.js` vasitəsilə `t('açar')` funksiyası ilə oxunur. Hər üç dil faylının açar simmetriyası və portalda işlənən bütün `t('...')` çağırışlarının mövcudluğu `scripts/verify-frontend.ps1` skripti ilə avtomatik yoxlanılır.
- **Fayllar:** `src/Pragma.API/wwwroot/portal/js/i18n/az.js`, `src/Pragma.API/wwwroot/portal/js/i18n/en.js`, `src/Pragma.API/wwwroot/portal/js/i18n/ru.js`, `src/Pragma.API/wwwroot/portal/js/i18n/i18n.js`, `scripts/verify-frontend.ps1`

---

## 2. Təhlükəsizlik

### 2.1 JWT və Refresh Token axını necə işləyir?
İstifadəçi şifrə, Google Sign-In və ya şifrəsiz e-poçt kodu ilə daxil olduqda qısaömürlü JWT access token və `RefreshTokens` cədvəlində hash-lənmiş refresh token yaradılır. `JwtBearer` yoxlaması `ValidateIssuerSigningKey`, `ValidateIssuer`, `ValidateAudience`, `ValidateLifetime` ilə yanaşı `OnTokenValidated` daxilində istifadəçinin `SecurityStamp` və aktivlik statusunu da yoxlayır; portalda `apiFetch` / `PragmaApi` 401 aldıqda `/api/v1/auth/refresh` ilə tokeni avtomatik yeniləyir.
- **Fayllar:** `src/Pragma.Infrastructure/Services/AuthService.cs`, `src/Pragma.Infrastructure/DependencyInjection.cs`, `src/Pragma.API/wwwroot/portal/index.html` (`refreshAccessToken`, `apiFetch`)

### 2.2 Rol əsaslı icazələr və siyasətlər necə tətbiq olunur?
API endpoint-ləri `[Authorize]` atributu, rol məhdudiyyətləri (`Admin`, `Teacher`, `Instructor`, `Student`) və adlandırılmış siyasətlərlə (`AuthorizationPolicies.CanManageCohorts` kimi) qorunur. Hər controller əməliyyatından əvvəl `ICurrentUserService` üzərindən cari istifadəçi identifikatoru və rolları oxunaraq servis qatına ötürülür.
- **Fayllar:** `src/Pragma.API/Controllers/LiveSessionsController.cs`, `src/Pragma.API/Controllers/CohortsController.cs`, `src/Pragma.API/Controllers/GroupsController.cs`

### 2.3 Şifrə siyasəti (Password Policy) və Antiforgery necə qurulub?
Identity konfiqurasiyasında şifrə tələbləri `PasswordPolicy` sabitləri ilə (`RequireDigit`, `RequiredLength` və s.) mərkəzləşdirilib ki, qeydiyyat və seed mərhələlərində eyni mürəkkəblik qaydası tətbiq olunsun. Admin MVC panelində bütün dövlət-dəyişən POST formları `[ValidateAntiForgeryToken]` atributu ilə CSRF hücumlarına qarşı qorunur.
- **Fayllar:** `src/Pragma.Infrastructure/DependencyInjection.cs`, `src/Pragma.Admin/Controllers/AccountController.cs`, `src/Pragma.Admin/Controllers/AnnouncementsController.cs`

### 2.4 XSS hücumlarından qorunma necə təmin edilir?
Portal interfeysində istifadəçi və ya backend məlumatları `x-html` əvəzinə Alpine.js-in avtomatik HTML-escape edən `x-text` direktivi ilə göstərilir (`index.html`-də `x-html` istifadəsi yoxdur). API sorğularındakı dinamik parametrlər `encodeURIComponent(...)` ilə kodlanır və xarici video linkləri `LiveSessionUrlValidator` vasitəsilə yalnız icazə verilən `https://` domenləri ilə məhdudlaşdırılır.
- **Fayllar:** `src/Pragma.API/wwwroot/portal/index.html`, `src/Pragma.API/wwwroot/portal/js/modules/groups.js`, `src/Pragma.Application/Validators/LiveSessions/LiveSessionValidators.cs`

### 2.5 Kohort üzvlüyü ilə IDOR (obyekt səviyyəli icazəsiz giriş) necə önlənir?
Hər bir qrup, canlı dərs, davamiyyət və qiymət sorğusunda yalnız autentifikasiya kifayət etmir; servis qatında `cohortId` üzrə resurs sahibliyi (`Cohort.TeacherId == currentUserId`) və ya aktiv tələbə üzvlüyü (`CohortEnrollments` cədvəlində `Status != Dropped`) yoxlanılır. Başqa qrupa aid ID ötürüldükdə və ya qrupdan xaric edilmiş (`Dropped`) tələbə müraciət etdikdə server `403 Forbidden` qaytarır.
- **Fayllar:** `src/Pragma.Application/Services/LiveSessionService.cs`, `src/Pragma.Application/Services/GroupService.cs`, `src/Pragma.Application/Services/CohortService.cs`

### 2.6 CSP və HTTP təhlükəsizlik başlıqları necə əlavə olunur?
`SecurityHeadersMiddleware` bütün HTTP cavablarına `X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`, `Referrer-Policy: strict-origin-when-cross-origin` və `Content-Security-Policy` (CSP) başlıqlarını əlavə edir. Bu başlıqlar MIME sniffing, clickjacking və icazəsiz skript icrası risklərini azaldır.
- **Fayllar:** `src/Pragma.API/Middlewares/SecurityHeadersMiddleware.cs`, `src/Pragma.API/Program.cs`

### 2.7 Sirlərin saxlanması, JWT açar validatoru və Audit Jurnalı necə işləyir?
JWT imzalama açarı, demo seed şifrələri və JaaS açarları mənbə kodunda saxlanılmır; lokalda `dotnet user-secrets`, serverdə isə mühit dəyişənləri ilə verilir və başlanğıcda `JwtKeyValidator.ValidateAndGetKey` açarın mövcudluğunu və minimum etibarlılığını yoxlayır. Kritik dəyişikliklər (məsələn, tələbənin `Dropped` statusunun dəyişdirilməsi və ya qaytarılması) `IAuditLogService` (`AuditLogs` cədvəli) vasitəsilə qeydə alınır.
- **Fayllar:** `src/Pragma.Infrastructure/Identity/JwtKeyValidator.cs`, `src/Pragma.Infrastructure/DependencyInjection.cs`, `src/Pragma.Application/Services/CohortService.cs`

---

## 3. Verilənlər bazası

### 3.1 Əsas entity-lər və aralarındakı əlaqələr necədir?
Tədris strukturu `Course -> Module -> Lesson` (əlavə olaraq `LessonResource`, `LessonNote`, `Quiz -> Question -> AnswerOption`) iyerarxiyası üzərində qurulub; kohort əsaslı tədris isə `Cohort`-a bağlı `CohortSchedule`, `CohortEnrollment`, `AttendanceRecord`, `CohortGradeEntry` və `LiveSession` cədvəlləri ilə idarə olunur. Bundan əlavə `Certificate`, `Announcement`, `Notification`, `UserStreak`, `UserBadge`, `RefreshToken`, `AuthChallenge` və `AuditLog` entity-ləri təhlükəsizlik, qiymətləndirmə və kommunikasiya axınlarını saxlayır.
- **Fayllar:** `src/Pragma.Infrastructure/Persistence/AppDbContext.cs`, `src/Pragma.Domain/Entities/Cohort.cs`, `src/Pragma.Domain/Entities/LiveSession.cs`

### 3.2 Soft delete mexanizmi (`BaseEntity`) necə işləyir?
Bütün domain entity-ləri `BaseEntity` sinfindən törəyir və `Id` (`Guid`), `CreatedAtUtc`, `UpdatedAtUtc`, `IsDeleted` (`bool`) və nikbin paralellik üçün `RowVersion` sahələrini daşıyır. Silmə əməliyyatları sətri fiziki silmək əvəzinə `MarkDeleted()` metodunu çağırır və `AppDbContext`-də konfiqurasiya edilmiş qlobal sorğu filtrləri (`HasQueryFilter(e => !e.IsDeleted)`) silinmiş qeydləri bütün standart sorğulardan gizlədir.
- **Fayllar:** `src/Pragma.Domain/Common/BaseEntity.cs`, `src/Pragma.Infrastructure/Persistence/AppDbContext.cs`

### 3.3 EF Core miqrasiyaları və Seeder necə işləyir?
Sxem dəyişiklikləri `src/Pragma.Infrastructure/Persistence/Migrations` qovluğunda Code-First miqrasiyalar şəklində saxlanılır (`AddLiveSessionInstantAndHeartbeat` daxil olmaqla) və API işə düşərkən `MigrateAsync()` ilə tətbiq olunur. `PragmaDbSeeder` isə rolları, kurs/kohort/dərs nümunələrini və `Seed:AdminPassword` / `Seed:DefaultPassword` açarları ilə demo hesabları idempotent şəkildə yaradır.
- **Fayllar:** `src/Pragma.Infrastructure/Persistence/PragmaDbSeeder.cs`, `src/Pragma.API/Program.cs`, `src/Pragma.Infrastructure/Persistence/Migrations/20261130211803_AddLiveSessionInstantAndHeartbeat.cs`

### 3.4 Canlı dərsdə bir kohortda eyni anda maksimum bir `Live` dərs necə təmin edilir?
Verilənlər bazası səviyyəsində `LiveSession` cədvəlində `[Status] = 2 AND [IsDeleted] = 0` filtrli unikal indeks (`IX_LiveSessions_CohortId_ActiveLive`) yaradılıb. Paralel `start-now` və ya `start` sorğularında ikinci `Live` sətrin yazılmasının qarşısı həm servis yoxlaması, həm də bu unikal indeksin `DbUpdateException` qoruması ilə alınır.
- **Fayllar:** `src/Pragma.Infrastructure/Persistence/AppDbContext.cs`, `src/Pragma.Application/Services/LiveSessionService.cs`, `src/Pragma.Infrastructure/Persistence/Migrations/20261130211803_AddLiveSessionInstantAndHeartbeat.cs`

### 3.5 Audit jurnalı (`AuditLog`) bazaya necə yazılır?
Kritik inzibati və akademik dəyişikliklər (məsələn, kohort üzrə tələbənin `Dropped` statusuna salınması və ya bərpası, eləcə də sertifikat əməliyyatları) `IAuditLogService` / `AuditLogService` vasitəsilə `AuditLogs` cədvəlinə yazılır. Hər qeyddə əməliyyatı edən istifadəçi, hədəf entity və dəyişiklik təfərrüatı saxlanılır.
- **Fayllar:** `src/Pragma.Infrastructure/DependencyInjection.cs`, `src/Pragma.Infrastructure/Persistence/AppDbContext.cs`, `src/Pragma.Application/Services/CohortService.cs`

---

## 4. Funksiyalar

### 4.1 Sertifikat generasiyası və `/verify/{code}` doğrulaması necə işləyir?
Kohort əsaslı kurslarda sertifikat növü (Diplom ≥ 70.0 və qayıb ≤ limit, ya da İştirak sertifikatı < 70.0) tək yerdə `ICertificateEligibilityPolicy` ilə müəyyən edilir, PDF isə QuestPDF ilə QR kodlu yaradılır. İctimai `GET /api/certificates/verify/{code}` endpoint-i `[EnableRateLimiting("verify")]` qoruması ilə sertifikatın həqiqiliyini və ya Admin tərəfindən ləğv edilib-edilmədiyini yoxlayır.
- **Fayllar:** `src/Pragma.API/Controllers/CertificatesController.cs`, `src/Pragma.Application/Services/CohortService.cs`

### 4.2 Gamifikasiya (XP, Streak, Liderlər cədvəli) və gizli profil istisnası necə işləyir?
Tələbə dərs tamamladıqda `GamificationService.RecordActivityAsync` vasitəsilə ardıcıl günlər (`UserStreak`), XP və nişanlar (`UserBadge`) hesablanır. Liderlər cədvəli (`GetLeaderboardAsync`) yalnız `Student` rolundakı və `GetPublicProfileUserIdsAsync` tərəfindən ictimai (`IsProfilePublic = true`) kimi qaytarılan istifadəçiləri göstərir, profili gizli olanlar siyahıdan çıxarılır.
- **Fayllar:** `src/Pragma.Application/Services/GamificationService.cs`, `src/Pragma.Infrastructure/Services/UserLookupService.cs`

### 4.3 Pro abunəlik və kursa giriş məhdudiyyəti necə işləyir?
`SubscriptionController` (`/api/subscription/status`, `upgrade`, `cancel`) istifadəçinin `IsPro` və `ProExpiresAtUtc` statusunu idarə edir (`AllowDemoUpgrade` aktiv olduqda 30 günlük yeniləmə icra edilir). Pro müddəti bitmiş və ya qeyri-Pro tələbələr Pro kurslara yazıla bilmir və mövcud Pro kursun yalnız `IsPreview = true` dərsləri açıq qalır.
- **Fayllar:** `src/Pragma.API/Controllers/SubscriptionController.cs`, `src/Pragma.Infrastructure/Services/UserLookupService.cs`, `README.md`

### 4.4 Canlı dərs sistemi (JaaS 8x8.vc, daimi otaqlar, heartbeat və 120s qaydası) necə işləyir?
`JitsiLiveRoomProvider` JaaS (`8x8.vc`) üçün RS256 JWT generasiya edərək müəllimə `moderator=true`, tələbəyə `moderator=false` icazəsi verir; müəllim `POST /api/live-sessions/groups/{cohortId}/start-now` ilə istənilən vaxt qrup otağını idempotent başladır. Tələbə yalnız dərs `Live` olduqda qoşula bilir (əks halda `LiveSession.TeacherNotJoined`), müəllim tərəfi isə 40 saniyədən bir `heartbeat` göndərir və 120 saniyədən köhnə heartbeat aşkarlandıqda dərs oxuma/qoşulma zamanı avtomatik `Ended` edilir. Heç heartbeat göndərməyən sessiya planlı başlanğıc + müddət + 30 dəqiqədən sonra `Ended` olur (`LiveSessionStaleness`). Dərsi başlatmaq və cədvəli idarə etmək hüququ tək yerdədir (`CohortHostAccess`): qrupun müəllimi və ya kursun **təsdiqlənmiş** Instructor-u. Admin `403 LiveSession.AdminCannotManage`, təsdiq gözləyən Instructor `403 InstructorPendingApproval`, başqa kursun Instructor-u `403 LiveSession.NotCohortHost` / `Group.AccessDenied` alır.
- **Fayllar:** `src/Pragma.Infrastructure/Services/JitsiLiveRoomProvider.cs`, `src/Pragma.Application/Services/LiveSessionService.cs`, `src/Pragma.API/Controllers/LiveSessionsController.cs`, `src/Pragma.API/wwwroot/portal/js/modules/groups.js`

### 4.5 Davamiyyət və Gradebook hesablamaları necə aparılır?
`AttendanceService` müəllimin 7 gün ərzində davamiyyət yazmasına və `LateToAbsenceRatio` (default 3 gecikmə = 1 qayıb) ilə `MaxAbsenceLimit` (default 6) aşılarsa tələbənin avtomatik `Dropped` olmasına nəzarət edir. `GradebookService` isə quiz ortalaması, mini layihə və final balını cohort çəkiləri (default 30/30/40) ilə toplayıb `MidpointRounding.AwayFromZero` ilə 1 onluğa yuvarlaqlaşdırır.
- **Fayllar:** `src/Pragma.Application/Services/AttendanceService.cs`, `src/Pragma.Application/Services/GradebookService.cs`, `src/Pragma.Domain/Entities/Cohort.cs`

### 4.6 Excel export funksiyası necə işləyir?
`CohortsController` daxilindəki `GET /api/cohorts/{id}/export-excel` endpoint-i `IExcelExporter` (`ClosedXMLExcelExporter`) vasitəsilə kohort üzrə tələbələrin davamiyyət, komponent balları, rəsmi yekun bal və sertifikat statuslarını `.xlsx` faylı kimi ixrac edir. Hesablamalar UI və sertifikat qərarı ilə eyni server qaydalarına əsaslanır.
- **Fayllar:** `src/Pragma.API/Controllers/CohortsController.cs`, `src/Pragma.Application/Contracts/IExcelExporter.cs`, `src/Pragma.Infrastructure/Services/ClosedXMLExcelExporter.cs`

### 4.7 AI Mentor funksiyası necə işləyir?
`AiMentorService` dərs daxili sualları (`AskLessonQuestionAsync`), qlobal platforma suallarını (`AskGlobalQuestionAsync`) və quiz ipuclarını (`GetQuizQuestionHintAsync`) cavablandırır. Konfiqurasiyadan asılı olaraq `Gemini`, `Local7B` və ya əlçatmaz olduqda təhlükəsiz `Fallback` rejimi işə düşür və istifadəçi mətni sistem təlimatından təcrid edilir.
- **Fayllar:** `src/Pragma.Application/Services/AiMentorService.cs`, `README.md`

### 4.8 Çoxdilli interfeys (AZ/EN/RU) və Ayarlar/Məxfilik necə işləyir?
Portal interfeysi `az.js`, `en.js`, `ru.js` faylları vasitəsilə tam 3 dildə işləyir və `AccountController` (`/api/account/preferences`, `/api/account/users/{id}/public-profile`) üzərindən istifadəçinin `ThemePreference` (default `"system"`), bildiriş və məxfilik (`IsProfilePublic`, `ShowProgressOnProfile`) tənzimləmələri yadda saxlanılır.
- **Fayllar:** `src/Pragma.API/Controllers/AccountController.cs`, `src/Pragma.Infrastructure/Identity/ApplicationUser.cs`, `src/Pragma.API/wwwroot/portal/js/i18n/i18n.js`

---

## 5. Məhdudiyyətlər və gələcək

### 5.1 Niyə real audio/video axını avtomatik test olunmur?
Vahid və inteqrasiya testlərində `ILiveRoomProvider` mocklanır və ya `JitsiLiveRoomProvider`-in JWT token generasiyası və endpoint icazələri yoxlanılır. Canlı WebRTC media axını, mikrofon/kamera icazələri və `8x8.vc` xarici `external_api.js` iframe davranışı xarici brauzer və media avadanlığı tələb etdiyindən canlı ssenaridə əl ilə yoxlanmalıdır.
- **Fayllar:** `tests/Pragma.UnitTests/LiveSessionsUnitTests.cs`, `tests/Pragma.IntegrationTests/LiveSessionsIntegrationTests.cs`, `src/Pragma.Infrastructure/Services/JitsiLiveRoomProvider.cs`

### 5.2 JaaS (8x8.vc) pulsuz planının hansı limitləri var?
JaaS (`8x8.vc`) istifadəsi xarici 8x8 hesabının plan kvotalarından (aylıq aktiv iştirakçı limiti və bulud qeydi dəstəyi) asılıdır. Ödənişli bulud qeydi aktiv olmadıqda və ya Jitsi fallback rejimində sistem `RecordingUrl` sahəsi vasitəsilə xarici video qeyd linki (YouTube, Vimeo, Google Drive) əlavə etməyə imkan verir.
- **Fayllar:** `src/Pragma.Infrastructure/Services/JitsiLiveRoomProvider.cs`, `src/Pragma.Application/Validators/LiveSessions/LiveSessionValidators.cs`, `README.md`

### 5.3 Koddan aydın görünən hansı texniki məhdudiyyətlər var?
"Qruplarım" sisteminin backend API-ləri (`GroupsController`, `LiveSessionsController`) və frontend məntiq modulu (`groups.js`, i18n açarları) hazır olsa da, portal `index.html`-də uyğun UI markup hissəsi (B2-P2 fazası) hələ əlavə edilməyib. Bundan əlavə, 120 saniyəlik stale canlı dərslərin bağlanması arxa plan hosted servislə deyil, oxuma/join sorğuları zamanı lazy yoxlama ilə icra olunur və AI açarı olmadıqda `Fallback` rejimi statik bələdçi cavab qaytarır.
- **Fayllar:** `src/Pragma.API/wwwroot/portal/js/modules/groups.js`, `src/Pragma.Application/Services/LiveSessionService.cs`, `src/Pragma.Application/Services/AiMentorService.cs`

### 5.4 Gələcək inkişaf istiqamətləri nələrdir?
Növbəti mərhələdə B2-P2 UI inteqrasiyasının tamamlanması, 15 saniyəlik `live-status` polling-in SignalR real-vaxt bildirişləri ilə əvəzlənməsi, genişləndirilmiş müəllim/admin analitika hesabatları və tələbələr üçün PWA / mobil tətbiq dəstəyi planlaşdırıla bilər.
- **Fayllar:** `src/Pragma.API/wwwroot/portal/js/modules/groups.js`, `src/Pragma.API/Controllers/GroupsController.cs`, `src/Pragma.API/Controllers/NotificationsController.cs`

### Rate limit proxy arxasında necə işləyir?
Rate limit siyasətləri (`auth` 10/dəq, `session` 60/dəq, `verify` 20/dəq, `payments` 20/dəq) müştəri IP-si və ya istifadəçi ID-si ilə bölünür. Reverse proxy arxasında `ForwardedHeaders:Enabled=true` və proxy-nin ünvanı `KnownProxies`/`KnownNetworks`-ə yazılır, beləliklə `X-Forwarded-For`-dan real IP götürülür (`ForwardLimit=1`, etibarsız mənbədən gələn başlıq nəzərə alınmır). Detallar README-nin «Rate limit qaydaları» bölməsindədir.

### Niyə «gün» UTC ilə yox, Bakı vaxtı ilə hesablanır?
Bazada vaxt UTC saxlanılır, amma istifadəçi üçün gün Bakı gecəyarısında dəyişir. UTC gecəyarısı Bakıda 04:00-dır, ona görə streak və «bu gün» statistikaları `TimeProvider.GetBakuToday()` ilə hesablanır: 03:59 və 04:01 eyni gündür. `StreakBakuDayTests` bu sərhədi sabit saatla yoxlayır.
