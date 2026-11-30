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
- **Fayllar:** `src/Pragma.Infrastructure/Services/AuthService.cs`, `src/Pragma.Infrastructure/DependencyInjection.cs`, `src/Pragma.API/wwwroot/portal/js/api.js`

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
