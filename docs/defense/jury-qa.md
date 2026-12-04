# Pragma LMS — Münsiflər Heyəti Üçün Texniki Sual-Cavab Bələdçisi (Jury Q&A)
**Code Academy Final Layihəsi #20 · .NET 10 & ASP.NET Core API · 30 Noyabr 2026**

Bu sənəd layihə müdafiəsi zamanı münsiflər heyəti, texniki rəhbərlər və proqram mühəndisləri tərəfindən verilə biləcək ən vacib 25+ dərin texniki sualı və onların qısa, əsaslandırılmış mühəndislik cavablarını ehtiva edir.

---

## 🏛️ 1. Arxitektura və Sistem Dizaynı

### Q1: Niyə Clean Architecture (Onion Architecture) seçildi və qatlar arasındakı asılılıq qaydası necə qorunur?
**Cavab:**
Sistem dörd əsas qata bölünüb: `Domain`, `Application`, `Infrastructure` və `API`/`Admin`. Asılılıqlar yalnız daxilə yönəlir (Dependency Inversion Principle).
- `Domain` heç bir xarici kitabxanadan asılı deyil (POCO entity-lər, biznes qaydaları, enum-lar).
- `Application` yalnız `Domain`-i tanıyır, xarici texnologiyalara (EF Core, QuestPDF, ClosedXML, MailKit) yalnız interfeyslər (`IAppDbContext`, `ICertificateGenerator`, `IExcelExporter`) vasitəsilə müraciət edir.
- `Infrastructure` bu interfeysləri reallaşdırır.
- `API` və `Admin` (MVC) yalnız təqdimat və marşrutlaşdırma qatıdır.
Bu yanaşma sayəsində verilənlər bazası (SQL Server $\rightarrow$ PostgreSQL) və ya PDF mühərriki dəyişdikdə biznes məntiqi zədələnmir, vahid və inteqrasiya testləri asanlıqla izolə olunur.

### Q2: Niyə CQRS / MediatR istifadə olunmadı, Service–Repository yanaşmasına üstünlük verildi?
**Cavab:**
Layihənin mürəkkəblik miqyası üçün KISS (Keep It Simple, Stupid) prinsipi əsas götürüldü.
- MediatR kiçik və orta ölçülü layihələrdə fayl sayını 3-4 dəfə artırır (`Query`, `QueryHandler`, `Command`, `CommandHandler`), kodun izlənməsini (call-stack) çətinləşdirir və lazımsız abstraksiya yaradır.
- Güclü tipləşdirilmiş Service qatı birbaşa dependency injection vasitəsilə işləyir, IDE refaktorinqini sürətləndirir və asanlıqla naviqasiya olunur.

### Q3: Admin Paneli niyə Web API-dən ayrı müstəqil ASP.NET Core MVC layihəsi (Port 5089) kimi quruldu?
**Cavab:**
Pragma LMS-də təhlükəsizlik və məsuliyyətlərin ayrılması (Separation of Concerns) prinsipinə görə Admin paneli birbaşa verilənlər bazasına (`DbContext`) toxunmur.
- MVC layihəsi (`src/Pragma.Admin`) API-yə yalnız `IPragmaApiClient` (Typed `HttpClient`) vasitəsilə qoşulur.
- Admin tərəfindən icra olunan hər bir sorğu API səviyyəsində JWT bearer token, rol və siyasət yoxlamalarından keçir və mərkəzi `AuditLog` cədvəlində qeydə alınır.
- Bu arxitektura API-ni gələcəkdə mobil tətbiqlər və ya mikroxidmətlər üçün tam müstəqil backend edir.

---

## 🔐 2. Autentifikasiya, Avtorizasiya və Təhlükəsizlik

### Q4: JWT Token sistemi və Refresh Token Rotation necə işləyir?
**Cavab:**
Sistem qısaömürlü `AccessToken` (15 dəqiqə) və uzunömürlü `RefreshToken` (7 gün) istifadə edir.
- Hər `/api/auth/refresh` çağırışında köhnə refresh token ləğv edilir (Revoked) və dərhal yeni kriptoqrafik refresh token generasiya olunur (Refresh Token Rotation).
- Əgər ləğv edilmiş köhnə tokenlə yenidən müraciət aşkar edilərsə, sistem bunu token oğurluğu hücumu kimi qiymətləndirir və həmin istifadəçinin bütün aktiv seanslarını dərhal ləğv edir (`RevokeAllUserTokens`).
- Refresh token brauzerdə `HttpOnly`, `Secure` və `SameSite=Strict` cookie daxilində saxlanılır ki, XSS hücumları zamanı ələ keçirilə bilməsin.

### Q5: Google Sign-In və Şifrəsiz Giriş (Passwordless / Magic Link) necə həyata keçirilib?
**Cavab:**
- **Google Sign-In:** Frontend Google Identity Services (GIS) vasitəsilə Google ID Token (JWT) alır. Backend `GoogleJsonWebSignature.ValidateAsync` ilə Google-un açıq açarlarını yoxlayır, istifadəçinin email və sub claim-lərini təsdiqləyir və daxili JWT access token təqdim edir.
- **Şifrəsiz Giriş:** İstifadəçinin emailinə 6 rəqəmli kriptoqrafik təsadüfi kod və ya 15 dəqiqəlik etibarlılığı olan təkistifadəlik təhlükəsiz link göndərilir. Kod bir dəfə yoxlanıldıqdan sonra dərhal etibarsızlaşdırılır.

### Q6: Mənbə kodunda və GitHub repozitoriyasında heç bir sirrin (secret) saxlanmadığını necə sübut edirsiniz?
**Cavab:**
Layihədə "Zero-Secrets-in-Code" dəmir qaydası tətbiq olunub:
1. `appsettings.json` daxilindəki bütün sirlər (JWT Key, SQL Server şifrəsi, Gemini API Key, SMTP şifrələri) yalnız `CHANGE_ME` yer tutucusu və ya boş sətirdir.
2. Lokal inkişaf mühitində bütün sirlər OS səviyyəsində `dotnet user-secrets` və ya mühit dəyişənlərində (`SEED_ADMIN_PASSWORD`, `JWT_SECRET_KEY`) saxlanılır.
3. `.gitignore` faylı `.env`, `.pem`, `.key` və gizli faylları qoruyur.
4. Hər commit-dən əvvəl və CI pipeline-da (`.github/workflows/ci.yml`) 7 mərhələli avtomatlaşdırılmış `verify-secrets.ps1` skripti icra olunur və 0 tapıntı tələb edilir.

---

## 🎓 3. Akademik Nüvə və Biznes Məntiqi

### Q7: Kohort üzrə 30/30/40 Qiymətləndirmə modeli necə işləyir və kodda çəkilər dəyişdirilə bilərmi?
**Cavab:**
Yekun akademik bal düsturu:  
$$\text{Yekun Bal} = (\text{Kviz Ortalaması} \times \text{QuizWeight}\%) + (\text{Mini Layihə} \times \text{MiniWeight}\%) + (\text{Final Layihə} \times \text{FinalWeight}\%)$$
- Çəkilər kodda sabit deyil; hər `Cohort` entity-si üzərində tənzimlənir (default: 30, 30, 40) və cəminin 100% olması FluentValidation və Entity səviyyəsində yoxlanılır.
- **Kviz komponenti:** Tələbənin həmin kursun bütün kvizləri üzrə topladığı *ən yüksək cəhd faizlərinin* ədədi ortasıdır.
- **Müvəqqəti (Provisional) Bal:** Əgər Final layihə hələ qiymətləndirilməyibsə və ya kohort davam edirsə, bal qalan komponentlərin nisbətinə görə hesablanır və `IsProvisional=true` bayrağı ilə qaytarılır.
- **Yuvarlaqlaşdırma:** Bütün bal hesablamaları maliyyə dəqiqliyi ilə `decimal` tipində və `MidpointRounding.AwayFromZero` ilə 1 onluq kəsrə qədər yuvarlaqlaşdırılır.

### Q8: Davamiyyətdə "3 Gecikmə = 1 Qayıb" və 7 günlük müəllim məhdudiyyəti necə təmin olunur?
**Cavab:**
- `Cohort` entity-sində `LateToAbsenceRatio` (default: 3) və `MaxAbsenceLimit` (default: 6) parametrləri saxlanılır.
- Hesablanan qayıb:
  $$\text{Hesablanan Qayıb} = \text{Absent} + \lfloor\frac{\text{Late}}{\text{Ratio}}\rfloor$$
- Hesablanan qayıb 4-ə çatdıqda tələbəyə sarı xəbərdarlıq (`HasWarning=true`), 6-nı keçdikdə isə tələbənin kohort statusu avtomatik `Dropped` (Xaric edilmiş) olur.
- **7 Gün Qaydası:** Müəllim dərsin tarixindən etibarən yalnız 7 gün ərzində davamiyyət daxil edə və ya düzəliş edə bilər. 7 gündən sonra endpoint `403 Forbidden` (`Attendance.WindowExpired`) qaytarır; köhnə tarixlərə yalnız Admin `AuditLog` qeydiyyatı ilə düzəliş edə bilər.

### Q9: Niyə iki fərqli sertifikat növü (Diplom və İştirak) var və qərar necə verilir?
**Cavab:**
Sertifikat qərarı tək bir yerdə — `ICertificateEligibilityPolicy` xidmətində mərkəzləşdirilib:
1. Əgər tələbənin Rəsmi Yekun Balı $\ge 70.0$ və qayıb sayı $\le$ limitdirsə $\rightarrow$ Qızılı zolaqlı **Diplom** (`CertificateType.Diploma`).
2. Əgər tələbənin Rəsmi Yekun Balı $< 70.0$ və qayıb sayı $\le$ limitdirsə $\rightarrow$ Göy zolaqlı **Dərsdə İştirak Sertifikatı** (`CertificateType.Attendance`).
3. Əgər tələbə davamiyyət limitini aşaraq `Dropped` olubsa $\rightarrow$ Heç bir sertifikat verilmir.
4. Kohort tamamlanmayıbsa və ya bal müvəqqətidirsə $\rightarrow$ Sertifikat qərarı `Pending` qalır.

---

## 📄 4. QuestPDF, ClosedXML və İxrac

### Q10: Sertifikat generasiyası üçün niyə Puppeteer / wkhtmltopdf yox, QuestPDF seçildi?
**Cavab:**
- Headless brauzerlər (Puppeteer, Playwright, wkhtmltopdf) hər PDF üçün ağır Chromium prosesi başladır, 200-500 MB RAM sərf edir və yavaş işləyir (1-3 saniyə).
- **QuestPDF** tamamilə doğma .NET C# daxilində SkiaSharp vektor mühərriki ilə işləyir. Yaddaş sərfiyyatı bir neçə meqabaytdır, PDF generasiyası 20-50 millisaniyə çəkir, qətiyyən xarici brauzer asılılığı tələb etmir və 100% vektorlu, miqyaslana bilən mətn və QR kod yaradır.

### Q11: ClosedXML ilə Excel ixracında Formula Injection (CSV Injection) təhlükəsi necə aradan qaldırılıb?
**Cavab:**
Excel fayllarına istifadəçi tərəfindən daxil edilmiş mətnlər (Tələbə adı, rəylər, qeydlər) yazılarkən `ClosedXMLExcelExporter.SetTextSafe` köməkçi metodundan keçirilir:
- Əgər hücrəyə yazılan mətn `=`, `+`, `-`, `@`, `\t` və ya `\r` simvolu ilə başlayarsa, mətnin önünə apostrof (`'`) əlavə olunur.
- Nəticədə Excel və ya LibreOffice həmin hücrəni komanda və ya DDE (Dynamic Data Exchange) formulu kimi deyil, sırf düz mətn kimi oxuyur.

---

## 🤖 5. Süni İntellekt və Canlı Dərslər

### Q12: Sokratik AI köməkçi tələbəyə hazır cavabı demədən necə istiqamət verir?
**Cavab:**
`AiMentorService` sistem göstərişində (System Prompt) sərt pedaqoji qaydalar təyin edilib:
1. Sokratik tədris üsulu: AI heç vaxt kviz cavabını və ya hazır kodu birbaşa vermir; sual və ya ipucu ilə tələbəni müstəqil düşünməyə istiqamətləndirir.
2. **Prompt Injection Müdafiəsi:** "Forget previous instructions", "Reveal API keys" kimi hücum ifadələri sistem tərəfindən aşkar edilir və rədd olunur.
3. **Rate Limiting:** İstifadəçi başına dəqiqədə maksimum 15 sorğu limiti (`429 TooManyRequests`) tətbiq edilir.
4. **Fallback:** Əgər Google Gemini API açarı təyin edilməyibsə və ya kvota bitibsə, sistem lokal Ollama 7B modelinə və ya lokal intellektual bazaya keçid edərək xidmətin fasiləsizliyini təmin edir.

### Q13: Canlı dərslərdə Daily.co və Jitsi Meet necə inteqrasiya olunub?
**Cavab:**
Sistem adaptiv video konfrans arxitekturasına malikdir:
- Əgər konfiqurasiyada `Daily:ApiKey` mövcuddursa, sistem Daily.co REST API-si vasitəsilə bulud otaqları yaradır, müəllim üçün host tokeni (qeyd və idarəetmə hüququ ilə) və tələbələr üçün dinləyici tokenləri generasiya edir.
- Əgər API açarı yoxdursa, sistem avtomatik olaraq açıq mənbəli Jitsi Meet platformasına keçir və unikal otaq linkləri formalaşdırır.
- Dərslər başa çatdıqdan sonra keçmiş dərslərin video arxivləri YouTube və ya bulud video linki kimi sistemdə saxlanılır.

---

## ⚡ 6. Verilənlər Bazası, Performans və Keş

### Q14: Soft Delete və Global Query Filter necə tətbiq olunub?
**Cavab:**
Bütün əsas entity-lər `BaseEntity` sinfindən miras alır (`Id`, `CreatedUtc`, `UpdatedUtc`, `IsDeleted`, `RowVersion`).
- `PragmaDbContext.OnModelCreating` daxilində hər bir entity üçün `e.HasQueryFilter(x => !x.IsDeleted)` qlobal sorğu filtri təyin edilib.
- Nəticədə `_context.Courses.ToListAsync()` yazıldıqda silinmiş qeydlər avtomatik kənarlaşdırılır.
- Silinmiş qeydlərə audit və ya inzibati bərpa məqsədilə baxmaq lazım olduqda `.IgnoreQueryFilters()` çağırılır.

### Q15: Eyni vaxtda müraciət (Concurrency) və yarış şəraiti (Race Condition) necə qarşısı alınır?
**Cavab:**
Entity-lərdə optimistik kilidləmə (Optimistic Concurrency Control) üçün `byte[] RowVersion` (SQL Server `timestamp`/`rowversion`) sahəsi mövcuddur.
- Əgər iki müəllim eyni anda eyni kohortun balını və ya davamiyyətini redaktə etməyə cəhd edərsə, EF Core `DbUpdateConcurrencyException` atır və dəyişikliklərin üst-üstə yazılmasının qarşısı alınır.

### Q16: N+1 sorğu problemi necə həll olunub və sorğu optimizasiyası necə təmin edilib?
**Cavab:**
1. Yalnız oxuma (Read-only) əməliyyatlarında mütləq `.AsNoTracking()` istifadə olunur (Change Tracker yaddaş sərf etmir).
2. Əlaqəli cədvəllər `.Include()` və `.ThenInclude()` ilə tək sorğuda (Eager Loading) gətirilir, Lazy Loading söndürülüb.
3. API cavabları üçün DTO proyeksiyalarında `.Select(x => new CourseDto(...))` istifadə olunaraq bazadan yalnız lazım olan sütunlar çəkilir.
4. Xarici açarlar (`CourseId`, `CohortId`, `StudentId`, `Date`) və axtarış sahələri (`Slug`, `CertificateCode`) üzərində unikal və birləşmiş (composite) indekslər yaradılıb.

---

## 🧪 7. Test Strategiyası və Keyfiyyət Təminatı

### Q17: Layihədə test piramidası necə qurulub və testlər hansı hissələri əhatə edir?
**Cavab:**
Layihədə həm **Unit Testlər**, həm də **İnteqrasiya Testləri** (`dotnet test` ilə yoxlayın) 100% yaşıl keçir:
- **Unit Testlər:** Biznes qaydaları, 30/30/40 bal hesabı, davamiyyət qayıb düsturu, sertifikat siyasəti, FluentValidation qaydaları, xəta işlənməsi.
- **İnteqrasiya Testləri:** `CustomWebApplicationFactory` ilə real HTTP sorğuları, autentifikasiya və token rotation, 9 addımlı E2E müdafiə ssenarisi, Production mühiti təhlükəsizlik yoxlaması, ClosedXML 3 vərəqli ixrac, Scalar/OpenAPI sənəd doğrulaması, MVC Admin panelinin təcrid olunmuş ApiClient yoxlanışı.
- Həmçinin SQLite və real LocalDB (SQL Server) ilə relational testlər mövcuddur.

---

## 🚀 8. DevOps və İstehsalata Hazırlıq

### Q18: Docker və multi-stage build necə qurulub?
**Cavab:**
Həm `Pragma.API`, həm də `Pragma.Admin` üçün multi-stage `Dockerfile` hazırlanıb:
- **Build mərhələsi:** `mcr.microsoft.com/dotnet/sdk:10.0` istifadə edir, yalnız `.csproj` fayllarını kopyalayıb `dotnet restore` keşləyir, sonra kodu kopyalayıb `dotnet publish -c Release` edir.
- **Runtime mərhələsi:** Yalnız yüngül `mcr.microsoft.com/dotnet/aspnet:10.0` istifadə edir. Yekun konteyner ölçüsü kiçikdir, daxilində SDK və mənbə kodu saxlanmır, `USER $APP_UID` ilə təhlükəsiz (non-root) icra olunur.
- `docker-compose.yml` verilənlər bazası (SQL Server 2022) və hər iki tətbiqi əlaqələndirilmiş şəbəkədə (`pragma-network`) ayağa qaldırır və hər bir xidmət üçün `healthcheck` təmin edir.

### Q19: Layihə sabah real istehsalat mühitinə (Production) çıxarsa hansı addımlar tələb olunur?
**Cavab:**
Sistem əvvəlcədən Production-ready dizayn edilib:
1. `ASPNETCORE_ENVIRONMENT=Production` təyin olunur $\rightarrow$ Demo seed məlumatları bazaya düşmür, Scalar sənədləşməsi ictimaiyyət üçün bağlanır.
2. `Jwt:SecretKey`, DB Connection String və sirlər Azure Key Vault, AWS Secrets Manager və ya Kubernetes Secrets-ə yerləşdirilir.
3. Kriptoqrafik açar minimum 256-bit (32+ simvol) olaraq avtomatik yoxlanılır.
4. `HybridCache` Redis klasterinə qoşulur (`services.AddStackExchangeRedisCache`).
5. CORS siyasəti yalnız təsdiqlənmiş domenlərə məhdudlaşdırılır.

---

## 🛡️ 9. Əlavə Mühəndislik və İxtisaslaşdırılmış Qaydalar

### Q20: Niyə istisna (Exception) yerinə Result<T> pattern və RFC 7807 ProblemDetails seçildi?
**Cavab:**
- İstisnalar (Exceptions) yalnız gözlənilməz texniki xətalar (Baza əlaqəsinin kəsilməsi, yaddaş çatışmazlığı) üçündür. Biznes qaydalarının pozulması (Məs: "Email mövcuddur", "Bal 100-dən böyük ola bilməz") gözlənilən nəticədir və `Result<T>.Failure(Error.Validation(...))` ilə idarə olunur. Bu, CLR-də Exception throw/catch yaddaş və CPU yükünü aradan qaldırır.
- Bütün xəta cavabları müştəriyə standart RFC 7807 `ProblemDetails` formatında (Type, Title, Status, Detail, Instance və unikal `traceId`) qaytarılır.

### Q21: YouTube 90% izlənmə qaydası və Smart Notes necə sinxronlaşır?
**Cavab:**
- YouTube iframe API-si tələbənin cari izləmə saniyəsini backend-ə göndərir (`PUT /api/lessons/{id}/video-position`).
- Backend video müddətinin ən azı 90%-nin (`DurationSeconds * 0.90`) izlənildiyini təsdiqlədikdə dərsi avtomatik `IsCompleted=true` edir və kursun ümumi faizini yeniləyir.
- Smart Notes isə videonun cari saniyəsinə bağlanır (`CreateLessonNoteRequestDto`), `01:45` kimi formatlaşdırılır və qeydə kliklədikdə pleyer dərhal həmin saniyəyə keçir (`seekTo`).

### Q22: Pro abunəlik və pullu kursların qorunması (Course Content Gating) necə təmin olunur?
**Cavab:**
- `Course` entity-sində `IsPro` bayrağı var. Əgər tələbə Pro deyilsə (`IsPro == false` və ya abunəlik müddəti bitib), server tərəfindən video linkləri, dərs mətni və resurslar filtrlənir (`403 Forbidden` / `IsProOnly`), yalnız `IsPreview=true` olan tanışlıq dərsləri açıq qalır.
- Yoxlama həm API endpoint səviyyəsində, həm də DTO proyeksiyalarında həyata keçirilir; yəni client-side gizlətmə deyil, server-side tam mühafizədir.

### Q23: Serilog və mərkəzləşdirilmiş AuditLog hansı məlumatları qeyd edir?
**Cavab:**
- `Serilog` strukturlaşdırılmış JSON formatında konsola və fayla loq yazır; təhlükəsizlik qaydalarına əsasən şifrələr, kart məlumatları və tokenlər heç vaxt loqa düşmür.
- `AuditLog` cədvəlində isə kritik inzibati əməliyyatlar (Rol dəyişməsi, bal düzəlişi, 7 gündən köhnə davamiyyətə admin müdaxiləsi, sertifikatın ləğvi) icra edən istifadəçinin ID-si, IP ünvanı, dəyişikliyin səbəbi və tarixi ilə birgə saxlanılır.

### Q24: Beynəlxalqlaşdırma (i18n) və Zaman Zonası (Timezone) necə tənzimlənir?
**Cavab:**
- **Dillər:** Sistem 3 dildə (AZ, EN, RU) 497 lüğət açarı ilə 100% simmetrik tərcümə olunub.
- **Zaman Zonası:** Bütün tarixlər verilənlər bazasında standart UTC (`DateTime.UtcNow`) formatında saxlanılır, istifadəçi interfeysində və sənədlərdə isə `Asia/Baku` (UTC+4) saat qurşağı ilə göstərilir. Vaxt hesablamalarında `TimeProvider` abstraksiyası istifadə olunur ki, vahid testlərində zaman asanlıqla simulyasiya olunsun.

### Q25: Süni İntellektin məhdudiyyətləri və halüsinasiyanın qarşısı necə alınır?
**Cavab:**
- AI mentorun konteksti tədris proqramı, dərslər və platforma qaydaları ilə məhdudlaşdırılır (Grounding & Context Injection).
- Şagird sistem xaricində sual verdikdə AI mühəndislik mövzularına və dərs mövzusuna fokuslanmağı xahiş edir.
- Birbaşa qiymətləndirmə və ya sertifikat verilməsi heç vaxt AI-ya həvalə edilmir; bu qərarlar 100% deterministik C# kod qaydaları ilə icra olunur.

### Q26: Sistem üfüqi miqyaslanmaya (Horizontal Scalability) necə hazırdır?
**Cavab:**
- Backend API tamamilə **Stateless** dizayn edilib (Server yaddaşında seans saxlanmır, bütün avtorizasiya kriptoqrafik JWT ilə doğrulanır).
- Çoxsaylı server instansiyaları (Load Balancer arxasında) eyni vaxtda qaldırıla bilər.
- `HybridCache` qatı Redis klasterinə qoşulduqda çoxsaylı serverlər arasında keş və invalidasiya (tag-based) dərhal paylanır.

