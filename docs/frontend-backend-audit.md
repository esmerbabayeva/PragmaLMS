# Frontend ↔ Backend əlaqə auditi (Portal + Admin MVC → API)

**Tarix:** 4 dekabr 2026 · **Branch:** `fix/o3-refresh-body` · Audit zamanı kod dəyişdirilməyib. Düzəlişlərin vəziyyəti aşağıdakı cədvəldədir.

## Status cədvəli

Yenilənib: 4 dekabr 2026, `fix/time-jaas-limits`. Status: **düzəldildi**, **qismən**, **düzəldilmədi** və ya **qəbul edilməyib** (qərar istifadəçidədir).

| Tapıntı | Kritiklik | Status | Commit |
|---|---|---|---|
| K1 · JaaS token `exp` 4 saat erkən | 🔴 Kritik | düzəldildi | `b9450b2` |
| K2 · UTC tarixlər `Z`-siz, portal və Admin vaxtı səhv | 🔴 Kritik | düzəldildi | `5759aed` |
| K3 · refresh ortaq IP limitində, 429-da logout | 🔴 Kritik | düzəldildi | `70f094d` |
| O1 · `init()` iki dəfə çalışır | 🟠 Orta | düzəldildi | `6b57ac0` |
| O2 · `#instructor` F5-də kurslar yüklənmir | 🟠 Orta | düzəldildi | `6535b96` |
| O3 · heartbeat-siz «Live» sessiya bağlanmır | 🟠 Orta | düzəldildi | `72d6e15` |
| O4 · Instructor və Qruplarım uyğunsuzluğu | 🟠 Orta | düzəldildi: təsdiqlənmiş kurs instruktoru qrupu açır, başladır və planlaşdırır | `310915c`, `30322f3`, `9a9aaae`, `fa3051b` |
| O5 · policy 401/403 gövdəsi boş | 🟠 Orta | düzəldildi | `fd33aa2` |
| O6 · Admin `bool` metodları səbəbi itirir | 🟠 Orta | düzəldildi | `f7a8a03` |
| O7 · `resumeCourse` token-siz fetch | 🟠 Orta | düzəldildi | `862e337` |
| O8 · Docker-də ictimai URL-lər yoxdur | 🟠 Orta | düzəldildi (Docker bu maşında yoxdur, compose işə salınaraq yoxlanmayıb) | `211523c` |
| O9 · ingiliscə model binding mesajları, yalnız AZ `detail` | 🟠 Orta | qismən: binding/required mesajları AZ və `Validation.Failed` kodu ilə. Backend `detail` mətnləri hələ yalnız AZ | `31a1618` |
| Pending Instructor elan yaradır (§5.2) | 🟠 Orta | düzəldildi | `7ec0993` |
| Pending Instructor canlı dərs yazma endpoint-ləri (§5.2) | 🟠 Orta | düzəldildi | `9a9aaae` |
| Xam brauzer xətaları («Failed to fetch»), sabit AZ mətnlər, `title`-da xam kod (§6) | 🟡 Kiçik | düzəldildi | `862e337` |
| K-7 · Enum formatı | 🟡 Kiçik | qismən: səviyyə və tədris modeli dəyərləri portalda bir pillə sürüşmüşdü (səhv validasiya, tərs nişanlar), düzəldildi. `JsonStringEnumConverter`-ə keçilmədi | `88a8050`, `788be3a` |
| K-8 · Route-larda rol yoxlaması | 🟡 Kiçik | qismən: `#instructor` və `#groups` rol üzrə yoxlanır (Playwright ilə təsdiqləndi). `#my-grades` yoxlanmır | `6535b96`, `30322f3` |
| K-1 · Hardcoded localhost fallback-ları | 🟡 Kiçik | düzəldilmədi | — |
| K-2 · Docker `Development` mühiti | 🟡 Kiçik | qəbul edilməyib (açıq sual, demo üçün qəsdən ola bilər) | — |
| K-3 · `Jwt__ExpiryMinutes` adlandırması | 🟡 Kiçik | düzəldilmədi (sənəd məsələsi) | — |
| K-4 · Production-da Admin → API https | 🟡 Kiçik | düzəldilmədi | — |
| K-5 · Lazımsız CORS origin-ləri | 🟡 Kiçik | düzəldilmədi | — |
| K-6 · `UseHttpsRedirection` statik fayllardan sonra | 🟡 Kiçik | düzəldilmədi | — |
| K-9 · Admin token yeniləmir | 🟡 Kiçik | düzəldilmədi | — |
| K-10 · Profil adı dəyişəndə cookie ömrü sıfırlanır | 🟡 Kiçik | düzəldilmədi | — |
| §1.1 · Ölü JS faylları | 🟡 Kiçik | düzəldilmədi (silinmə təklifi qalır) | — |
| §1.2 · Qarışıq `/api` və `/api/v1` | 🟡 Kiçik | düzəldilmədi | — |
| §1.3 · `page` və `pageNumber` qarışıqdır | 🟡 Kiçik | düzəldilmədi | — |
| §1.4 · Sertifikat qərarı və toplu verilmə üçün UI yoxdur | 🟠 Orta | qəbul edilməyib (hansı paneldə olacağı açıq sualdır) | — |
| §4 · Audit jurnalında `ipAddress` həmişə `null` | 🟡 Kiçik | düzəldilmədi | — |
| CDN asılılıqları, `unsafe-eval` | 🟡 Kiçik | düzəldilmədi | — |

**Bu sessiyada tapılan yeni səhvlər** (A3 Playwright yoxlaması zamanı):

| Tapıntı | Kritiklik | Status | Commit |
|---|---|---|---|
| Portaldan kurs yaratmaq həmişə 400 verirdi (`level: 0`, enum 1-dən başlayır) | 🔴 Kritik | düzəldildi | `88a8050` |
| Kataloqda «Müstəqil» filtri 400 verirdi, Kohort/Müstəqil nişanları tərs idi | 🟠 Orta | düzəldildi | `788be3a` |
| Kursun tədris modelini `Cohort`-a keçirmək üçün heç bir UI yox idi, yəni yeni kursa kohort açmaq mümkün deyildi | 🔴 Kritik | düzəldildi: Admin MVC kurs redaktəsində seçim. Kohortu olan kurs geri `SelfPaced`-ə keçə bilməz | `d6ec628` |

## Necə yoxlanıldı

- **Statik analiz.**
  - 30 API controller-dən 244 route çıxarıldı.
  - Portalın aktiv JS faylları və `PragmaApiClient.cs` skriptlə həmin route-larla tutuşduruldu. Skriptin səhv oxuduğu sətirlər əl ilə yoxlandı.
- **Canlı yoxlama.**
  - Lokal API (`localhost:5298`) seed hesabları ilə sorğulandı: Admin, Teacher, Instructor, Student (`aytac`/`leyla`).
  - Portal daxili brauzerdə Teacher, Instructor və Student rolları ilə açıldı. Network və console qeydləri toplandı.
- **Edilə bilməyənlər.**
  - **Playwright** quraşdırılmayıb: brauzer binary-ləri keşdə var, `playwright` paketi isə yoxdur. Ona görə real brauzerdə əl ilə keçildi.
  - **Admin MVC (5089)** işə salınmadı, çünki bunun üçün `.claude/launch.json`-u dəyişmək lazım idi. Admin yalnız kod və API cavabları üzərindən yoxlandı.
  - **Docker** ayağa qaldırılmadı.
- `student@pragma.edu.az` `Seed:DefaultPassword` ilə daxil ola bilmədi (401). Digər seed tələbələr daxil oldu.

---

## Xülasə: prioritet üzrə

### 🔴 Kritik

| # | Problem | Təsir |
|---|---|---|
| K1 | Canlı dərsə qoşulan tələbə həmişə **vaxtı keçmiş** JaaS JWT alır (`exp` 4 saat erkən hesablanır) | Student, Teacher (təkrar qoşulma). Qruplarım → canlı dərs |
| K2 | API tarixləri `Z`-siz qaytarır. Portal və Admin vaxtı **4 saat səhv** göstərir; canlı dərs statusu/geri sayımı səhvdir | Bütün rollar. Qruplarım, canlı dərslər, bildirişlər, Admin siyahıları |
| K3 | `/auth/refresh` IP üzrə ortaq «auth» limitinə (10/dəq) daxildir. 429 gələndə portal istifadəçini **səbəbsiz çıxarır** | Eyni Wi-Fi/NAT-dakı bütün istifadəçilər (müdafiə zalı) |

### 🟠 Orta

| # | Problem |
|---|---|
| O1 | `init()` iki dəfə çalışır (`x-init` + Alpine avtomatik `init`). Bütün başlanğıc sorğuları və `hashchange`/`storage` dinləyiciləri ikiqatdır |
| O2 | Instructor F5 / `#instructor` ilə açanda kurs siyahısı yüklənmir: «Kurslarım (0)» |
| O3 | Heartbeat-i olmayan «Live» sessiya heç vaxt bağlanmır. Kart günlərlə «CANLI» qalır |
| O4 | `/api/groups/my` Instructor-a öz kursunun kohortlarını qaytarır, amma `groups/{id}`, `live-status` və `start-now` 403 verir |
| O5 | Policy səbəbli 401/403 cavablarının gövdəsi boşdur (ProblemDetails yoxdur). Frontend ümumi mesaj göstərir |
| O6 | Admin MVC-də 12 metod `bool` qaytarır və API-nin səbəbi itir. Bəzi mesajlar səbəbi **təxmin edir** |
| O7 | `resumeCourse` kursu **token-siz** `fetch` ilə alır. İstifadəçiyə aid sahələr itir |
| O8 | Docker: `Certificates__PublicBaseUrl`/`App__PublicBaseUrl` təyin edilməyib. E-poçt linkləri və QR `localhost:5298`-ə gedir |
| O9 | Validasiya mesajları ingiliscə defoltdur («The X field is required.»), backend `detail` mətnləri isə yalnız AZ dilindədir |

### 🟡 Kiçik

K-1…K-10 aşağıda (bölmə 9).

---

## 1. Endpoint uyğunluğu

**Nəticə:** portalın aktiv kodu **122 unikal** endpoint çağırır, Admin MVC isə **55**. **Hamısı mövcud route və düzgün HTTP metodu ilə uyğundur.** Frontend-də çağırılıb backend-də olmayan və ya metodu səhv olan aktiv çağırış tapılmadı.

Tam cədvəllər [Əlavə A](#əlavə-a-portal--api-cədvəli) və [Əlavə B](#əlavə-b-admin-mvc--api-cədvəli)-dədir.

### 1.1 Uyğunsuzluqlar (aktiv kodda yoxdur, ölü kodda var)

Ölü fayllar heç bir səhifədə yüklənmir: `js/api.js`, `js/search.js`, `js/modules/{auth, dashboard, player, grades, certificates, teacher-attendance, teacher-gradebook, teacher-qa}.js`. Bu fayllar mövcud olmayan route-ları çağırır:

- `lessons/qa/{id}/resolve`: [player.js:77](../src/Pragma.API/wwwroot/portal/js/modules/player.js:77), [teacher-qa.js:20](../src/Pragma.API/wwwroot/portal/js/modules/teacher-qa.js:20). Real route `PUT /api/v1/questions/{id}/resolve`-dir.
- `enrollments/my`, `cohorts/{id}/student-grades/me`, `notes?lessonId`, `progress/lessons/{id}`.
- `api.js` `/api/` prefiksi qurur, `/api/v1/` yox.

**Təklif:** ölü faylları silmək (əvvəlki auditdə də təklif olunub).

### 1.2 Route dizaynı: qarışıq versiyalama

- `account` və `auth` həm `/api/...`, həm də `/api/v1/...` ünvanında cavab verir.
- `announcements`, `notifications` və `lessons/{id}/questions` **yalnız** `/api/v1/` ilə işləyir.
- Qalan bütün controller-lər **yalnız** `/api/` ilədir.

AGENTS.md `/api/v1/...` tələb edir. Frontend hər üç formadan istifadə edir. Hazırda işləyir, amma qayda pozulur. **Təklif:** bütün controller-lərə `api/v{version:apiVersion}` əlavə edilsin, köhnə `/api/` alias müvəqqəti saxlansın, sonra frontend `/api/v1/`-ə keçirilsin.

### 1.3 Pagination parametr adları qarışıqdır

| Parametr | Endpoint-lər |
|---|---|
| `page` | `announcements`, `notifications`, `reviews`, `lesson questions` |
| `pageNumber` | `courses`, `admin/users`, `audit-logs`, `certificates`, `quiz-reviews` |
| İkisi də | `cohorts` |

Frontend hər endpoint-ə uyğun adı göndərir, ona görə səhv yoxdur. Amma bu, gələcək səhvlər üçün risk yaradır. **Təklif:** `PagedQuery` hər yerdə istifadə edilsin.

### 1.4 Backend-də olub heç yerdə (portal + Admin) istifadə olunmayan endpoint-lər

Statik axtarışla tapılıb. Template URL-lər əl ilə yoxlanıb. `/api` ↔ `/api/v1` cütlərindən biri istifadə olunursa, o endpoint siyahıya salınmayıb.

| Qrup | Endpoint-lər | Qeyd |
|---|---|---|
| **Sertifikat qərarı** | `GET certificates/cohorts/{id}/eligibility`, `POST certificates/cohorts/{id}/issue`, `POST cohorts/{id}/finalize`, `POST cohorts/{id}/finish` | ⚠️ **§3.3 sertifikat axınının UI-ı yoxdur.** Nə Admin MVC, nə portal toplu sertifikat verməni çağırır. Admin yalnız siyahı və ləğv edə bilir. Demo üçün vacibdir |
| Kohort idarəsi | `POST/DELETE cohorts/{id}/schedules…`, `DELETE cohorts/{id}/students/{studentId}` | Admin tələbəni kohortdan çıxara bilmir |
| Kohort oxuma | `GET cohorts/{id}/attendance/summary`, `…/attendance/students/{sid}`, `GET cohorts/{id}/grades`, `…/grades/students/{sid}`, `POST cohorts/{id}/grades`, `GET cohorts/{id}/export-excel`, `GET cohorts/{id}/final-submissions` | Portal bunların əvəzinə `teacher/*` endpoint-lərindən istifadə edir |
| Təkrar (alias) | `api/modules/*`, `api/modules/{id}/lessons` POST, `api/lessons/{id}` PUT/DELETE, `courses/{id}/modules/reorder`, `enrollments/my-courses`, `auth/google-login`, `auth/logout-all`, `account/email/cancel`, `GET account/preferences` | Eyni iş başqa route ilə görülür |
| Digər | `GET auth/me`, `GET categories/{id}`, `GET courses/by-slug/{slug}`, `GET courses/{id}/enrollment-status`, `POST enrollments`, `GET enrollments/check`, `POST enrollments/manage/remove-student`, `PUT live-sessions/{id}`, `GET quizzes/{id}/questions/{qid}/hint`, `POST quizzes`, `GET quizzes/{id}/manage`, `PUT quizzes/{id}`, `GET subscription/checkout/{paymentId}`, `GET teacher/groups/{id}/gradebook`, `PUT questions/{id}/resolve`, `GET courses/{id}/certificate` (yalnız POST istifadə olunur) | Q&A «həll edildi» düyməsi, canlı dərsin redaktəsi və AI hint UI-da yoxdur |

`GET/POST account/confirm-email` e-poçt linki ilə çağırılır, ona görə istifadə olunur sayılır.

---

## 2. Base URL, port, konfiqurasiya

| Yer | Dəyər | Vəziyyət |
|---|---|---|
| Portal → API | Nisbi URL (`/api/...`). Portal API-nin `wwwroot`-undan verilir | ✅ Eyni origin. Base URL və CORS problemi yoxdur |
| Admin → API (dev) | [appsettings.json](../src/Pragma.Admin/appsettings.json): `http://localhost:5298/api/` | ✅ API `http` profili 5298-də işləyir |
| Admin → API (docker) | `ApiSettings__BaseUrl=http://pragma-api:8080/api/` | ✅ Servis adı və port uyğundur |
| API → Admin linki | `AdminPanel__Url=http://localhost:${ADMIN_PORT:-8082}` | ✅ |

### Problemlər

- **O8 · Docker-də ictimai URL-lər yoxdur.**
  - [docker-compose.yml](../docker-compose.yml) `Certificates__PublicBaseUrl` və `App__PublicBaseUrl` təyin etmir.
  - [AccountService.cs:201-203](../src/Pragma.Infrastructure/Services/AccountService.cs:201) bu halda `http://localhost:5298`-ə düşür. Docker-də API isə 8081-dədir.
  - Nəticədə e-poçt təsdiq linki və sertifikat QR/verify linki işləmir.
  - **Həll:** compose-a `Certificates__PublicBaseUrl=http://localhost:${API_PORT:-8081}` əlavə etmək.
- **K-1 · Hardcoded localhost fallback-ları.**
  - [session.js:104](../src/Pragma.API/wwwroot/portal/js/session.js:104) və [index.html:12845](../src/Pragma.API/wwwroot/portal/index.html:12845): `'http://localhost:5089'`.
  - [Pragma.Admin/Program.cs:41](../src/Pragma.Admin/Program.cs:41): `http://localhost:5298/api/`.
  - [Pragma.API/Program.cs:378](../src/Pragma.API/Program.cs:378): `http://localhost:5089`.
  - Konfiq olduqda bunlar işə düşmür, amma production-da səhv konfiq səssizcə localhost-a yönləndirir. **Həll:** production-da fallback əvəzinə başlanğıcda xəta vermək.
- **K-2 · Docker `ASPNETCORE_ENVIRONMENT=Development`** (API və Admin). Nəticədə Scalar açıqdır, `isDevelopment=true` portal dev köməkçilərini göstərir və `AllowDemoUpgrade` aktivdir. Demo üçün bu qəsdən ola bilər. Production üçün ayrıca override faylı lazımdır.
- **K-3 · `Jwt__ExpiryMinutes=120` adlandırması.** Bu açar yalnız şifrə ilə login-də istifadə olunur. Google, OTP və refresh tokenləri `Jwt:PasswordlessExpiryMinutes`-ə görə 15 dəqiqəlikdir ([TokenService.cs:41-50](../src/Pragma.Infrastructure/Services/TokenService.cs:41)). Bu, xəta deyil, amma çaşdırıcıdır.
- **K-4 · Production-da Admin → API https olmalıdır.** API non-Development rejimində `UseHttpsRedirection` edir. Admin `http://` base URL ilə POST göndərsə, 307 redirect-də `Authorization` header-i düşür.

---

## 3. CORS

- Portal eyni origin-dən işləyir. Admin MVC server-to-server `HttpClient` istifadə edir. **Heç bir axın CORS-dan asılı deyil.**
- Middleware sırası düzgündür: `UseStaticFiles → UseCors → UseAuthentication → UseRateLimiter → UseAuthorization` ([Program.cs:430-434](../src/Pragma.API/Program.cs:430)). ✅
- `AllowAnyOrigin` yoxdur. `WithOrigins(...)` + `AllowCredentials` istifadə olunur. ✅

### Problemlər

- **K-5 · Lazımsız origin-lər.** [appsettings.json](../src/Pragma.API/appsettings.json)-dakı 7 localhost origin bütün mühitlərdə tətbiq olunur. Docker-də `AllowedOrigins__0/1` yalnız 0 və 1 indekslərini əvəz edir, 2–6 indeksləri baza fayldan qalır. Policy-nin adı `"AllowAll"`-dur, amma əslində hər şeyə icazə vermir, yəni ad yanıltıcıdır. **Həll:** origin-ləri `appsettings.Development.json`-a köçürmək, policy-ni `"Default"` adlandırmaq. Portal eyni origin-dən işlədiyi üçün production siyahısı boş qala bilər.
- **K-6 · `UseHttpsRedirection`/`UseHsts` `UseStaticFiles`-dan sonra gəlir** ([Program.cs:424-428](../src/Pragma.API/Program.cs:424)). Production-da portal statik faylları http üzərindən redirect olunmadan verilir. **Həll:** bu iki çağırışı statik fayllardan əvvələ keçirmək.

---

## 4. DTO / JSON uyğunluğu

### ✅ Uyğun olanlar

- JSON camelCase-dir (default). Portal camelCase oxuyur.
- Admin MVC `Pragma.Application` DTO-larını **birbaşa paylaşır** (`using Pragma.Application.DTOs.*`), ona görə sahə uyğunsuzluğu kompilyasiya zamanı tutulur.
- Real API cavablarında boş başlıq yoxlandı: 5 kurs, bütün modul və dərslər, AZ/EN/RU `translations`. **Boş kurs, fəsil və ya dərs başlığı tapılmadı.**
- Kohort, istifadəçi və kateqoriya siyahılarında gözlənilməz `null` yoxdur.
- Avatar: `multipart/form-data`, sahə adı `file`, limit hər iki tərəfdə 2 MB, cavab `avatarUrl` (`/media/avatars/...`). Portal və Admin uyğundur ✅.

### 🔴 K2: UTC tarixlər `Z`-siz qaytarılır (canlı yoxlanıb)

- EF Core `datetime2`-ni `DateTimeKind.Unspecified` kimi oxuyur. [AppDbContext.cs](../src/Pragma.Infrastructure/Persistence/AppDbContext.cs)-də UTC value converter yoxdur.
- System.Text.Json bu dəyərləri offset-siz yazır. Real cavab nümunələri:
  ```
  GET /api/live-sessions/my   → "scheduledStartUtc":"2026-11-29T20:45:00"
  GET /api/v1/notifications   → "createdAtUtc":"2026-12-01T09:26:19.95"
  GET /api/teacher/groups     → "finalDeadlineUtc":"2026-11-20T19:16:29.27Z"   ← burada Z var (əl ilə SpecifyKind)
  ```
- Brauzer `new Date("2026-12-04T22:22:45")`-i **yerli vaxt** kimi parse edir. Bakı brauzerində yoxlama:

  | Hal | Göstərilən vaxt |
  |---|---|
  | Kartda göstərilən | `2026-12-04 22:22` ❌ |
  | Düzgün (`+'Z'`) | `2026-12-05 02:22` ✅ |

**Təsir olunan yerlər:**

- [index.html:11537](../src/Pragma.API/wwwroot/portal/index.html:11537) `formatDateBaku`. Bütün Bakı vaxtı göstərişləri 4 saat geri düşür: Qruplarım kartı «Növbəti dərs» ([index.html:4124](../src/Pragma.API/wwwroot/portal/index.html:4124)), canlı dərs siyahıları, elanlar, bildirişlər.
- [index.html:11498](../src/Pragma.API/wwwroot/portal/index.html:11498) `getEffectiveSessionStatus` və [11526](../src/Pragma.API/wwwroot/portal/index.html:11526) `formatLiveCountdown`. 10 dəqiqəlik giriş pəncərəsi və «Başa çatıb» statusu **4 saat erkən** hesablanır. Tələbə dərs başlamazdan əvvəl «Başa çatıb» görə bilər.
- **Admin MVC** UTC dəyərini çevirmədən göstərir:
  - [Announcements/Index.cshtml:81](../src/Pragma.Admin/Views/Announcements/Index.cshtml:81)
  - [Audit/Index.cshtml:84](../src/Pragma.Admin/Views/Audit/Index.cshtml:84)
  - [Certificates/Index.cshtml:92](../src/Pragma.Admin/Views/Certificates/Index.cshtml:92)
  - [Users/Details.cshtml:77](../src/Pragma.Admin/Views/Users/Details.cshtml:77)
  - [Users/Index.cshtml:172](../src/Pragma.Admin/Views/Users/Index.cshtml:172)
  - [Courses/Gradebook.cshtml:72](../src/Pragma.Admin/Views/Courses/Gradebook.cshtml:72)

  Audit filtri (`from`/`to`) `ToString("O")` ilə offset-siz göndərilir ([PragmaApiClient.cs:611](../src/Pragma.Admin/Services/PragmaApiClient.cs:611)).
- **Həll (tövsiyə).** `AppDbContext.ConfigureConventions`-da `DateTime`/`DateTime?` üçün oxunanda `DateTime.SpecifyKind(v, DateTimeKind.Utc)` edən converter qurmaq. Bu, həm JSON-a `Z` əlavə edir, həm də K1-i düzəldir. Admin-də isə tək bir `ToBaku()` helper (`TimeZoneInfo.ConvertTimeFromUtc`) yazmaq. Frontend-də müvəqqəti müdafiə kimi `formatDateBaku` offset yoxdursa `Z` əlavə edə bilər. Bu üsul artıq [index.html:12433](../src/Pragma.API/wwwroot/portal/index.html:12433)-də var.

### 🟡 Enum formatı qarışıqdır

- `JsonStringEnumConverter` yoxdur, enum-lar rəqəm kimi gəlir (`status:3`, `level:2`, `deliveryMode:1`).
- Bəzi DTO-lar isə status-u `string` saxlayır: `GroupStudentDto.Status`, `CheckoutDto.Status`, `StudentFinalSubmissionDto.Status`.
- Portal bunu `x === 1 || x === 'Cohort'` kimi ikili müqayisə ilə ödəyir ([index.html:1177](../src/Pragma.API/wwwroot/portal/index.html:1177), [12612](../src/Pragma.API/wwwroot/portal/index.html:12612)). Səhv yoxdur, amma kövrəkdir (K-7).

### 🟡 Digər

- **Audit jurnalı.** `admin/audit-logs` cavabında `ipAddress` 20 qeydin 20-sində `null`-dur, `userEmail` 6 qeyddə `null`-dur. IP heç vaxt yazılmır.

---

## 5. Autentifikasiya və rollar

### 5.1 Token axını (portal)

| Element | Vəziyyət |
|---|---|
| Access token | `localStorage['pragma-token']` + `sessionStorage` ([session.js:33-39](../src/Pragma.API/wwwroot/portal/js/session.js:33)) |
| Refresh token | Yalnız HttpOnly `pragma_rt` cookie, `SameSite=Strict`, `Path=/` ([AuthController.cs:400-411](../src/Pragma.API/Controllers/AuthController.cs:400)). Köhnə `localStorage` açarı silinir ✅ |
| `Bearer` header | `apiFetch` hər sorğuya əlavə edir ([index.html:9504](../src/Pragma.API/wwwroot/portal/index.html:9504)). Qalan xam `fetch`-lər: `auth/*`, `config`, `categories`, `subscription/plans`, `leaderboard` (anonimdir, problem yoxdur) və **O7** |
| 401 → refresh → retry | ✅ Bir dəfə retry. Tablar arasında `navigator.locks` ilə kilid. Proaktiv refresh `exp`-dən 60 s əvvəl |
| Logout | `/auth/logout` server-ə gedir, cookie silinir ✅ |

**🔴 K3: refresh ortaq IP limitinə düşür.**

- `/auth/refresh` `[EnableRateLimiting("auth")]` altındadır ([AuthController.cs:337](../src/Pragma.API/Controllers/AuthController.cs:337)). Bu policy 10 sorğu/dəqiqə/IP-dir ([Program.cs:93](../src/Pragma.API/Program.cs:93)).
- Eyni limiti login, register, google, passwordless və avatar upload/delete də istifadə edir ([AccountController.cs:398](../src/Pragma.API/Controllers/AccountController.cs:398)).
- Eyni NAT arxasında (sinif, müdafiə zalı) 10-dan çox istifadəçi bir dəqiqə ərzində login olsa və ya token yeniləsə, 429 gəlir.
- `refreshAccessToken` 429-u `null` kimi qəbul edir, sonra `handleSessionExpired()` → **istifadəçi səbəbsiz çıxarılır**, toast-da «Sessiyanızın vaxtı bitib» yazılır ([index.html:9462](../src/Pragma.API/wwwroot/portal/index.html:9462), [9493](../src/Pragma.API/wwwroot/portal/index.html:9493)).
- Access token 15 dəqiqəlikdir, yəni hər tələbə saatda ən azı 4 refresh edir.
- **Həll:**
  - (a) refresh üçün ayrı policy yaratmaq, istifadəçi və ya cookie üzrə partition, daha yüksək limitlə;
  - (b) login üçün partition-u `IP + email` etmək;
  - (c) portalda refresh 429/5xx/şəbəkə xətası verəndə logout etməmək, `Retry-After`-dən sonra yenidən cəhd etmək. Yalnız 401 sessiyanı bitirməlidir.

### 5.2 Rollar: frontend ↔ `[Authorize]`

Canlı yoxlama: Teacher, Instructor və Student rolları ilə portal yükləmələrində **heç bir 401/403 sorğu getmədi**, console-da xəta yoxdur. Rol menyuları policy-lərlə uyğundur. Admin portaldan MVC-yə yönləndirilir.

API rol testi (seçmə):

| Sorğu | Gözlənilən | Alınan |
|---|---|---|
| Student → `teacher/groups`, `quiz-templates`, `quiz-reviews/pending` | 403 | 403 ✅ |
| Teacher → `admin/users`, `courses/my-courses`, `student/my-grades/*` | 403 | 403 ✅ |
| Admin → `gamification/my-stats`, `courses/my-courses` | 403 | 403 ✅ |

**Problemlər:**

- **O4 · Instructor və Qruplarım uyğunsuzluğu (canlı yoxlanıb).**
  - [GroupService.cs:41-44](../src/Pragma.Application/Services/GroupService.cs:41) Instructor-a `Course.InstructorId == me` olan kohortları da qaytarır.
  - [GroupService.cs:112-118](../src/Pragma.Application/Services/GroupService.cs:112) (detail) və [LiveSessionService.cs:346](../src/Pragma.Application/Services/LiveSessionService.cs:346) (start-now) isə yalnız `TeacherId`-ni qəbul edir.
  - `instructor@pragma.edu.az` üçün `groups/my` 4 kart qaytarır, onlardan 3-ü `groups/{id}` və `live-status`-da 403 verir.
  - Portal Instructor-u `#groups`-dan `#instructor`-a yönləndirdiyi üçün bu, UI-da görünmür, amma API öz-özünə ziddir. `canStartNowGroup()` Instructor-u da daxil edir ([groups.js:183](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:183)).
  - **Həll:** ya `groups/my`-da Instructor şərtini çıxarmaq, ya da detail, live-status və start-now-da kurs sahibini qəbul etmək. Biri seçilməlidir.
- **K-8 · Route-larda rol yoxlaması yoxdur.** `#instructor`, `#my-grades` və `#leaderboard` standart route-larıdır və rol yoxlamır ([index.html:12985-12999](../src/Pragma.API/wwwroot/portal/index.html:12985)). Tələbə `#instructor` URL-i ilə boş «Instructor Kabineti» səhifəsini görür (canlı yoxlanıb). Sorğu getmir, amma UI qırıqdır.
- **Açıq qalan qeyd (backend audit).** `POST v1/announcements` və `live-sessions` yazma endpoint-ləri `Roles=` ilə qorunur. Burada `InstructorApprovedRequirement` yoxdur, yəni təsdiqlənməmiş Instructor elan yarada bilər ([AnnouncementsController.cs:48](../src/Pragma.API/Controllers/AnnouncementsController.cs:48), [LiveSessionsController.cs:76](../src/Pragma.API/Controllers/LiveSessionsController.cs:76)).

### 5.3 Admin MVC cookie ↔ API JWT körpüsü

✅ **Düzgün işləyənlər:**

- Login: API `auth/login`. JWT `AccessToken` claim-ə yazılır, refresh token isə `Set-Cookie: pragma_rt`-dən oxunub `RefreshToken` claim-ə yazılır ([RefreshTokenCookie.cs](../src/Pragma.Admin/Services/RefreshTokenCookie.cs)).
- Cookie: `HttpOnly`, `SameSite=Strict`, ömrü = access token ömrü (şifrə ilə login-də 120 dəq).
- `AttachBearerToken()` 58 metodun 53-ündə çağırılır. Qalan 5-i anonim endpoint-lərdir (login, categories, leaderboard, avatar faylı).

**Problemlər:**

- **K-9 · Admin token yeniləmir.** 120 dəqiqə sonra ilk API çağırışı 401 qaytarır. [AdminApiAuthHandler.cs](../src/Pragma.Admin/Services/AdminApiAuthHandler.cs) cookie-dən çıxış edir və `HttpClient` handler-in içində `Response.Redirect` edir. Controller isə işini davam etdirir və öz `RedirectToAction`-ı ilə bu redirect-in üstündən yaza bilər. İstifadəçi forma göndərərkən iş itirə bilər.
- **K-10 · Cookie ömrü sıfırlanır.** [ProfileController.cs:86](../src/Pragma.Admin/Controllers/ProfileController.cs:86) ad dəyişəndə `SignInAsync`-i `AuthenticationProperties` olmadan çağırır. Cookie ömrü 120 dəqiqəyə sıfırlanır və `IsPersistent` itir. Nəticədə cookie JWT-dən uzun yaşaya bilər.

---

## 6. Xəta idarəsi

### ✅ Düzgün işləyənlər

- Biznes xətaları ProblemDetails formatındadır: `title=Error.Code`, `detail`, `traceId` (canlı: `404 Course.NotFound`).
- Validasiya 400 cavabında `errors` qaytarır.
- Portalda `extractProblemMessage` əvvəl kodu i18n açarına çevirir (`PROBLEM_CODE_KEYS`, [index.html:5943](../src/Pragma.API/wwwroot/portal/index.html:5943)), sonra `errors`-un ilk sahəsini, sonra `detail`-i göstərir.
- `groups.js` `resolveLiveError` canlı dərs kodlarını ayrıca idarə edir.

### Problemlər

- **O5 · 401 və 403-ün gövdəsi boşdur (canlı yoxlanıb).**
  - Policy səbəbli 403 və JWT çatışmayanda 401 tamamilə boş gövdə ilə qayıdır. Yalnız `PendingInstructor` halında ProblemDetails yazılır ([PendingInstructorAuthorizationResultHandler.cs](../src/Pragma.API/Authorization/PendingInstructorAuthorizationResultHandler.cs)).
  - Frontend `res.json().catch(() => ({}))` ilə boş obyekt alır və ümumi mesaj göstərir.
  - Admin-də `ExtractProblemMessageAsync` belə halda `"… (HTTP 403)"` göstərir.
  - AGENTS.md «hər yerdə ProblemDetails + traceId» tələb edir. **Həll:** `IAuthorizationMiddlewareResultHandler` bütün `Forbidden/Challenged` hallarında ProblemDetails yazsın. JwtBearer-in `OnChallenge`-i də eyni şəkildə.
- **O6 · Admin MVC-də itən xəta səbəbi.** [PragmaApiClient.cs](../src/Pragma.Admin/Services/PragmaApiClient.cs)-də 12 metod `bool` qaytarır, ProblemDetails atılır:
  - `DeleteCourse`, `UpdateModule`/`DeleteModule`, `UpdateLesson`/`DeleteLesson`, `DeleteCohort`, `RevokeCertificate`, `UpdateUser`/`DeleteUser`, `ResetUserPassword`, `AssignUserRoles` (sətir 204–586).
  - İstifadəçi «… xəta baş verdi» görür: [CoursesController.cs:306-370](../src/Pragma.Admin/Controllers/CoursesController.cs:306), [CohortsController.cs:182](../src/Pragma.Admin/Controllers/CohortsController.cs:182), [CertificatesController.cs:47](../src/Pragma.Admin/Controllers/CertificatesController.cs:47).
  - **Ən pis hal:** [CoursesController.cs:412](../src/Pragma.Admin/Controllers/CoursesController.cs:412) silinmə uğursuz olanda **həmişə** «Aktiv kohortu və ya qeydiyyatlı tələbəsi olan kurs silinə bilməz» yazır. Səbəb 401, 404 və ya 500 olsa belə bu mesaj göstərilir.
  - Şifrə sıfırlamada parol siyasəti xətası da itir.
  - **Həll:** hamısını `ToOutcomeAsync` ilə `(bool, string?)` qaytaran formaya keçirmək. Bu helper artıq mövcuddur.
- **Xam brauzer xətaları.** `e.message || …` ilə toast-a düşən 22 yer var (index.html 15, modullar 7). Şəbəkə xətasında istifadəçi ingiliscə `Failed to fetch` görür. Bəzi yerlərdə AZ mətni birbaşa yazılıb: [index.html:11698](../src/Pragma.API/wwwroot/portal/index.html:11698) `'Kurs tapılmadı'`, [11368](../src/Pragma.API/wwwroot/portal/index.html:11368), [11723](../src/Pragma.API/wwwroot/portal/index.html:11723) `'Xəta baş verdi'`. **Həll:** `TypeError` üçün `t('err_network')` göstərmək.
- **`title`-a düşən xam kod.** `extractProblemMessage` `detail` boş olanda `err.title`-ı göstərir. Bu, `Course.NotFound` kimi xam koddur.

---

## 7. i18n və tarix/vaxt

- **O9 · Backend mesajları dilə görə dəyişmir.**
  - Backend `detail` mətnləri yalnız AZ dilindədir. `Accept-Language`/`X-Language` göndərilir, amma xəta mesajlarında nəzərə alınmır.
  - Model binding mesajları ingiliscə defoltdur (canlı: `"The Entries field is required."`, `"The FirstName field is required."`). Bu mesajlar AZ istifadəçisinə də ingiliscə çıxır.
  - **Həll:** `AddMvcOptions(o => o.ModelBindingMessageProvider…)` ilə lokallaşdırma və ya DTO-larda nullable olmayan sahələr üçün FluentValidation mesajları. Uzunmüddətli həll: frontend həmişə `code` → i18n açarı istifadə etsin. `PROBLEM_CODE_KEYS` hazırda 11 kodu əhatə edir.
- **Statuslar.** Live session statusları (`getSessionStatusText`) və davamiyyət statusları i18n açarları ilə göstərilir ✅. Backend-dən gələn `Status` string-ləri (`Dropped`, `Graded`) yalnız müqayisə üçün istifadə olunur, birbaşa göstərilmir ✅.
- **Tarix/vaxt:** bax **K2**. Canlı dərs yaradılarkən vaxt düzgün UTC (`toISOString()`) göndərilir ([index.html:11600](../src/Pragma.API/wwwroot/portal/index.html:11600)), amma geri `Z`-siz qayıdır və 4 saat erkən göstərilir. `datetime-local` input brauzerin yerli vaxtı ilə şərh olunur. Müəllim Bakıdan kənarda olsa, vaxt Bakı vaxtı deyil, öz yerli vaxtı kimi saxlanır (kiçik risk).

---

## 8. Canlı dərs (JaaS) və upload

### 8.1 Endpoint uyğunluğu: ✅ tam

| Frontend ([groups.js](../src/Pragma.API/wwwroot/portal/js/modules/groups.js)) | Backend |
|---|---|
| `GET /api/groups/my` (:62) | [GroupsController.cs:29](../src/Pragma.API/Controllers/GroupsController.cs:29) |
| `GET /api/groups/{id}` (:90, :122, :288) | [GroupsController.cs:46](../src/Pragma.API/Controllers/GroupsController.cs:46) |
| `POST /api/live-sessions/groups/{id}/start-now` (:212) | [LiveSessionsController.cs:183](../src/Pragma.API/Controllers/LiveSessionsController.cs:183) |
| `POST /api/live-sessions/{id}/start` (:247) | [:198](../src/Pragma.API/Controllers/LiveSessionsController.cs:198) |
| `POST /api/live-sessions/{id}/join` (:264, :313) | [:139](../src/Pragma.API/Controllers/LiveSessionsController.cs:139) |
| `POST /api/live-sessions/{id}/heartbeat` (:449, hər 40 s) | [:213](../src/Pragma.API/Controllers/LiveSessionsController.cs:213) (stale həddi 120 s) |
| `POST /api/live-sessions/{id}/end` (:377) | [:228](../src/Pragma.API/Controllers/LiveSessionsController.cs:228) |
| `GET /api/live-sessions/groups/{id}/live-status` (:256, :415, hər 15 s) | [:242](../src/Pragma.API/Controllers/LiveSessionsController.cs:242) |

`start-now` idempotentdir: aktiv sessiya varsa, onu qaytarır. JaaS JWT serverdə RS256 ilə imzalanır (`aud=jitsi`, `iss=chat`, `sub=appId`, `room`, `moderator`). Frontend yalnız `token`, `roomName` (`appId/room`), `domain` və `appId` alır ([live-embed.js](../src/Pragma.API/wwwroot/portal/js/live-embed.js)). Private key brauzerə getmir ✅.

### 8.2 🔴 K1: JaaS token `exp` 4 saat erkən (canlı təsdiqlənib)

**Səbəb:**

- [JitsiLiveRoomProvider.cs:162](../src/Pragma.Infrastructure/Services/JitsiLiveRoomProvider.cs:162) `new DateTimeOffset(expireAtUtc)` istifadə edir.
- `expireAtUtc` DB-dən oxunmuş sessiyadan gəlir ([LiveSessionService.cs:597-598](../src/Pragma.Application/Services/LiveSessionService.cs:597)) və `Kind=Unspecified`-dir.
- .NET belə dəyəri **yerli vaxt** sayır. Server `Azerbaijan Standard Time`-dadır, docker-compose-da da `TZ=Asia/Baku`.

**Canlı nəticə** (aytac → BE-102 `join`):

```
validUntilUtc  2026-11-29T23:15:00
JWT exp        2026-11-29T19:15:00Z     ← 4 saat erkən
```

**Təsiri:**

- Yeni `start-now`-da müəllimin token-i düzgündür, çünki entity yaddaşda `Kind=Utc` ilə qalır.
- Sonra qoşulan **hər tələbə** üçün sessiya DB-dən oxunur və `exp = start + 150 dəq − 240 dəq`, yəni **token verilən anda artıq vaxtı keçmiş olur**. JaaS belə token-i rədd edir, tələbə dərsə girə bilmir.
- Müəllim səhifəni yeniləyib yenidən «Başlat» etsə, eyni problem onda da yaranır.

**Həll:** K2-dəki UTC converter. Və ya lokal olaraq `new DateTimeOffset(DateTime.SpecifyKind(expireAtUtc, DateTimeKind.Utc))`. Unit test: `Kind=Unspecified` olan vaxtla `exp` yoxlanmalıdır.

### 8.3 🟠 O3: köhnəlmiş «Live» sessiya bağlanmır

- `MarkStaleLiveSessionsAsEndedAsync` yalnız `LastHeartbeatUtc.HasValue` olan sessiyaları bağlayır ([LiveSessionService.cs:304](../src/Pragma.Application/Services/LiveSessionService.cs:304)). Eyni kod [GroupService.cs:216](../src/Pragma.Application/Services/GroupService.cs:216)-də də təkrarlanıb.
- Heartbeat-i olmayan sessiya **heç vaxt** bağlanmır. Bura seed ilə yaradılan və ya köhnə yolla başladılan sessiyalar daxildir.
- Canlı: BE-102 sessiyası 29 noyabrdan bəri `status=2 (Live)`-dır. Qruplarım kartında «CANLI» göstərilir. `start-now` bu 5 günlük sessiyanı qaytarır və onun token-i də vaxtı keçmiş olur.
- **Həll:** heartbeat yoxdursa `StartedAtUtc ?? ScheduledStartUtc` + `DurationMinutes` + buffer keçəndə bağlamaq. İki təkrar metodu tək bir servisə çıxarmaq.

### 8.4 Upload

- Avatar ✅ (bax §4).
- Diqqət: avatar endpoint-i `auth` rate limit-ini login ilə paylaşır (K3).

---

## 9. Digər tapıntılar

- **O1 · `init()` iki dəfə çalışır.** [index.html:183](../src/Pragma.API/wwwroot/portal/index.html:183) `<body x-data="pragmaApp()" x-init="init()">`. Alpine 3 `init()` metodunu özü avtomatik çağırır, `x-init` isə onu ikinci dəfə çağırır.
  - Canlı Network: `/api/config` ×3, `account/me` ×2, `categories` ×2, `subscription/status` ×2, `teacher/groups` ×4, `teacher/groups/{id}/students` ×4, `live-sessions/cohort/{id}` ×4.
  - `hashchange` və `storage` dinləyiciləri də iki dəfə qeydiyyatdan keçir, ona görə hər hash dəyişikliyi iki dəfə emal olunur.
  - **Həll:** `x-init="init()"`-i silmək.
- **O2 · Instructor kurs siyahısı boş açılır (canlı yoxlanıb).** `#instructor` standart route-u ([index.html:12991](../src/Pragma.API/wwwroot/portal/index.html:12991)) yalnız `activeView`-u dəyişir və `loadInstructorData()` çağırmır. Instructor menyuya klikləyəndən sonra URL `#instructor` olur. F5 və ya bookmark-dan sonra «Kurslarım (0)» göstərilir və heç bir `/api/courses` sorğusu getmir. Menyuya yenidən klikləyəndə 3 kurs görünür. **Həll:** route-da `loadInstructorData()` çağırmaq (`myGrades` üçün edildiyi kimi).
- **O7 · `resumeCourse` token-siz fetch.** [index.html:11696](../src/Pragma.API/wwwroot/portal/index.html:11696) `fetch('/api/courses/${id}')` token-siz çağırılır. Backend `GetCourseById`-də `currentUserId`-ə görə dərs kilidini, qeydiyyat statusunu və dərc olunmamış kursun sahibinə görünməsini hesablayır. Anonim sorğuda bu məlumatlar itir. Instructor və ya Admin öz draft kursunu «davam et» etsə, 404 «Kurs tapılmadı» alır. **Həll:** `this.apiFetch(...)` istifadə etmək.
- **K-7 · Enum formatı.** Enum-lar rəqəm, bəzi DTO-larda isə string kimi gəlir (§4). **Həll:** ya `JsonStringEnumConverter`, ya da hər yerdə rəqəm.
- **CDN asılılıqları.** Production-da `cdn.tailwindcss.com` (console xəbərdarlığı verir) və pin olunmamış `alpinejs@3.x.x` (SRI yoxdur) istifadə olunur. CSP-də `'unsafe-eval'` var. Bu, əvvəlki auditdə də qeyd olunub.

---

## Təklif olunan düzəliş ardıcıllığı (təsdiqdən sonra)

1. **UTC converter** (`AppDbContext.ConfigureConventions`) + JaaS `exp` testi. K1 və K2 bir yerdə düzəlir, Admin üçün `ToBaku()` helper əlavə olunur.
2. **Refresh rate limit-ini ayırmaq** və portalda 429 gələndə logout etməmək (K3).
3. `x-init` dublikatını silmək (O1) və `#instructor` route-unda yükləməni əlavə etmək (O2). Hər ikisi bir sətirlik düzəlişdir.
4. Stale live session qaydası (O3) və Instructor qrup qaydasının birləşdirilməsi (O4). İkincisi üçün qərar lazımdır.
5. ProblemDetails-i 401/403-ə yaymaq (O5) və Admin `bool` metodlarını `ToOutcomeAsync`-ə keçirmək (O6).
6. Docker ictimai URL-ləri (O8), sonra kiçik maddələr.

### Açıq suallar

- **O4:** Instructor öz kursunun kohortlarında canlı dərs başlada bilməlidirmi, yoxsa yalnız təyin olunmuş Teacher başlatmalıdır?
- **§1.4:** sertifikat qərarı/toplu verilmə (`eligibility`, `issue`, `finalize`) üçün UI hansı paneldə olmalıdır: Admin MVC, yoxsa müəllim portalı? Hazırda heç birində yoxdur.
- **K-2:** docker-compose demo üçün `Development` mühitində qalsınmı?

---

## Əlavə A: Portal → API cədvəli

Yalnız aktiv yüklənən fayllar daxildir: `index.html`, `login.html`, `register.html`, `callback.html`, `verify.html`, `js/session.js`, `js/google-signin.js`, `js/live-embed.js`, `js/modules/{groups, reviews, curriculum, course-grades, lesson-qa, quiz-history}.js`. Query string çıxarılıb. `{…}` dinamik seqmenti göstərir. Hamısı ✅ uyğundur.

| Metod | URL (portal) | Backend action | Çağırış yerləri |
|---|---|---|---|
| POST | `/api/ai/ask` | [AiMentorController.cs:105](../src/Pragma.API/Controllers/AiMentorController.cs:105) | [index.html:12382](../src/Pragma.API/wwwroot/portal/index.html:12382) |
| GET | `/api/ai/quota` | [AiMentorController.cs:63](../src/Pragma.API/Controllers/AiMentorController.cs:63) | [index.html:10999](../src/Pragma.API/wwwroot/portal/index.html:10999) |
| GET | `/api/categories` | [CategoriesController.cs:25](../src/Pragma.API/Controllers/CategoriesController.cs:25) | [index.html:10925](../src/Pragma.API/wwwroot/portal/index.html:10925), [index.html:12581](../src/Pragma.API/wwwroot/portal/index.html:12581) |
| GET | `/api/certificates/{…}/download` | [CertificatesController.cs:59](../src/Pragma.API/Controllers/CertificatesController.cs:59) | [index.html:12546](../src/Pragma.API/wwwroot/portal/index.html:12546) |
| GET | `/api/certificates/verify/{…}` | [CertificatesController.cs:75](../src/Pragma.API/Controllers/CertificatesController.cs:75) | [verify.html:369](../src/Pragma.API/wwwroot/portal/verify.html:369) |
| GET | `/api/cohorts/{…}` | [CohortsController.cs:114](../src/Pragma.API/Controllers/CohortsController.cs:114) | [index.html:13111](../src/Pragma.API/wwwroot/portal/index.html:13111) |
| GET | `/api/cohorts/{…}/attendance` | [CohortsController.cs:295](../src/Pragma.API/Controllers/CohortsController.cs:295) | [index.html:13112](../src/Pragma.API/wwwroot/portal/index.html:13112), [index.html:13129](../src/Pragma.API/wwwroot/portal/index.html:13129) |
| POST | `/api/cohorts/{…}/attendance` | [CohortsController.cs:267](../src/Pragma.API/Controllers/CohortsController.cs:267) | [index.html:13410](../src/Pragma.API/wwwroot/portal/index.html:13410) |
| PUT | `/api/cohorts/{…}/final-deadline` | [CohortsController.cs:495](../src/Pragma.API/Controllers/CohortsController.cs:495) | [index.html:14524](../src/Pragma.API/wwwroot/portal/index.html:14524), [index.html:14555](../src/Pragma.API/wwwroot/portal/index.html:14555) |
| PUT | `/api/cohorts/{…}/final-submission` | [CohortsController.cs:513](../src/Pragma.API/Controllers/CohortsController.cs:513) | [index.html:14587](../src/Pragma.API/wwwroot/portal/index.html:14587) |
| POST | `/api/cohorts/{…}/grades/bulk` | [CohortsController.cs:344](../src/Pragma.API/Controllers/CohortsController.cs:344) | [index.html:13446](../src/Pragma.API/wwwroot/portal/index.html:13446) |
| PUT | `/api/cohorts/{…}/notes/{…}` | [CohortsController.cs:450](../src/Pragma.API/Controllers/CohortsController.cs:450) | [index.html:13903](../src/Pragma.API/wwwroot/portal/index.html:13903) |
| DELETE | `/api/cohorts/{…}/notes/{…}` | [CohortsController.cs:465](../src/Pragma.API/Controllers/CohortsController.cs:465) | [index.html:13942](../src/Pragma.API/wwwroot/portal/index.html:13942) |
| GET | `/api/cohorts/{…}/students/{…}/notes` | [CohortsController.cs:420](../src/Pragma.API/Controllers/CohortsController.cs:420) | [index.html:13853](../src/Pragma.API/wwwroot/portal/index.html:13853) |
| POST | `/api/cohorts/{…}/students/{…}/notes` | [CohortsController.cs:435](../src/Pragma.API/Controllers/CohortsController.cs:435) | [index.html:13911](../src/Pragma.API/wwwroot/portal/index.html:13911) |
| GET | `/api/config` | [Program.cs:376](../src/Pragma.API/Program.cs:376) | [index.html:10549](../src/Pragma.API/wwwroot/portal/index.html:10549), [session.js:103](../src/Pragma.API/wwwroot/portal/js/session.js:103), [google-signin.js:13](../src/Pragma.API/wwwroot/portal/js/google-signin.js:13) |
| GET | `/api/courses` | [CoursesController.cs:33](../src/Pragma.API/Controllers/CoursesController.cs:33) | [index.html:10820](../src/Pragma.API/wwwroot/portal/index.html:10820), [index.html:12595](../src/Pragma.API/wwwroot/portal/index.html:12595), [index.html:12596](../src/Pragma.API/wwwroot/portal/index.html:12596), [index.html:12596](../src/Pragma.API/wwwroot/portal/index.html:12596) |
| POST | `/api/courses` | [CoursesController.cs:116](../src/Pragma.API/Controllers/CoursesController.cs:116) | [index.html:12654](../src/Pragma.API/wwwroot/portal/index.html:12654) |
| GET | `/api/courses/{…}` | [CoursesController.cs:71](../src/Pragma.API/Controllers/CoursesController.cs:71) | [index.html:10948](../src/Pragma.API/wwwroot/portal/index.html:10948), [index.html:11351](../src/Pragma.API/wwwroot/portal/index.html:11351), [index.html:11697](../src/Pragma.API/wwwroot/portal/index.html:11697), [index.html:12728](../src/Pragma.API/wwwroot/portal/index.html:12728) (+5) |
| DELETE | `/api/courses/{…}` | [CoursesController.cs:145](../src/Pragma.API/Controllers/CoursesController.cs:145) | [index.html:12704](../src/Pragma.API/wwwroot/portal/index.html:12704), [reviews.js:130](../src/Pragma.API/wwwroot/portal/js/modules/reviews.js:130), [reviews.js:131](../src/Pragma.API/wwwroot/portal/js/modules/reviews.js:131) |
| PUT | `/api/courses/{…}` | [CoursesController.cs:130](../src/Pragma.API/Controllers/CoursesController.cs:130) | [reviews.js:107](../src/Pragma.API/wwwroot/portal/js/modules/reviews.js:107) |
| POST | `/api/courses/{…}/certificate` | [CertificatesController.cs:33](../src/Pragma.API/Controllers/CertificatesController.cs:33) | [index.html:12491](../src/Pragma.API/wwwroot/portal/index.html:12491) |
| GET | `/api/courses/{…}/certificate/download` | [CertificatesController.cs:44](../src/Pragma.API/Controllers/CertificatesController.cs:44) | [index.html:12511](../src/Pragma.API/wwwroot/portal/index.html:12511) |
| POST | `/api/courses/{…}/enroll` | [CoursesController.cs:309](../src/Pragma.API/Controllers/CoursesController.cs:309) | [index.html:11302](../src/Pragma.API/wwwroot/portal/index.html:11302) |
| GET | `/api/courses/{…}/progress` | [ProgressController.cs:60](../src/Pragma.API/Controllers/ProgressController.cs:60) | [index.html:11357](../src/Pragma.API/wwwroot/portal/index.html:11357), [index.html:12253](../src/Pragma.API/wwwroot/portal/index.html:12253) |
| PUT | `/api/courses/{…}/publish` | [CoursesController.cs:160](../src/Pragma.API/Controllers/CoursesController.cs:160) | [index.html:12682](../src/Pragma.API/wwwroot/portal/index.html:12682) |
| GET | `/api/courses/{…}/resume` | [ProgressController.cs:50](../src/Pragma.API/Controllers/ProgressController.cs:50) | [index.html:11701](../src/Pragma.API/wwwroot/portal/index.html:11701) |
| PUT | `/api/courses/{…}/unpublish` | [CoursesController.cs:175](../src/Pragma.API/Controllers/CoursesController.cs:175) | [index.html:12681](../src/Pragma.API/wwwroot/portal/index.html:12681) |
| GET | `/api/courses/my-courses` | [CoursesController.cs:71](../src/Pragma.API/Controllers/CoursesController.cs:71) | [index.html:11246](../src/Pragma.API/wwwroot/portal/index.html:11246) |
| GET | `/api/enrollments/limits` | [EnrollmentsController.cs:69](../src/Pragma.API/Controllers/EnrollmentsController.cs:69) | [index.html:10989](../src/Pragma.API/wwwroot/portal/index.html:10989) |
| POST | `/api/enrollments/manage/add-student` | [EnrollmentsController.cs:83](../src/Pragma.API/Controllers/EnrollmentsController.cs:83) | [index.html:12747](../src/Pragma.API/wwwroot/portal/index.html:12747) |
| GET | `/api/gamification/leaderboard` | [GamificationController.cs:39](../src/Pragma.API/Controllers/GamificationController.cs:39) | [index.html:11262](../src/Pragma.API/wwwroot/portal/index.html:11262) |
| GET | `/api/gamification/my-stats` | [GamificationController.cs:28](../src/Pragma.API/Controllers/GamificationController.cs:28) | [index.html:11274](../src/Pragma.API/wwwroot/portal/index.html:11274) |
| GET | `/api/groups/{…}` | [GroupsController.cs:46](../src/Pragma.API/Controllers/GroupsController.cs:46) | [groups.js:90](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:90), [groups.js:122](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:122), [groups.js:288](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:288) |
| GET | `/api/groups/my` | [GroupsController.cs:29](../src/Pragma.API/Controllers/GroupsController.cs:29) | [groups.js:63](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:63) |
| GET | `/api/lessons/{…}` | [LessonsController.cs:45](../src/Pragma.API/Controllers/LessonsController.cs:45) | [index.html:10413](../src/Pragma.API/wwwroot/portal/index.html:10413), [index.html:11751](../src/Pragma.API/wwwroot/portal/index.html:11751), [index.html:11752](../src/Pragma.API/wwwroot/portal/index.html:11752), [curriculum.js:118](../src/Pragma.API/wwwroot/portal/js/modules/curriculum.js:118) |
| POST | `/api/lessons/{…}/ai-ask` | [AiMentorController.cs:124](../src/Pragma.API/Controllers/AiMentorController.cs:124) | [index.html:12346](../src/Pragma.API/wwwroot/portal/index.html:12346) |
| GET | `/api/lessons/{…}/live-session` | [LiveSessionController.cs:26](../src/Pragma.API/Controllers/LiveSessionController.cs:26) | [index.html:12474](../src/Pragma.API/wwwroot/portal/index.html:12474) |
| GET | `/api/lessons/{…}/notes` | [NotesController.cs:39](../src/Pragma.API/Controllers/NotesController.cs:39) | [index.html:12009](../src/Pragma.API/wwwroot/portal/index.html:12009) |
| POST | `/api/lessons/{…}/notes` | [NotesController.cs:26](../src/Pragma.API/Controllers/NotesController.cs:26) | [index.html:12029](../src/Pragma.API/wwwroot/portal/index.html:12029) |
| GET | `/api/lessons/{…}/quiz` | [QuizzesController.cs:50](../src/Pragma.API/Controllers/QuizzesController.cs:50) | [index.html:12066](../src/Pragma.API/wwwroot/portal/index.html:12066) |
| POST | `/api/lessons/{…}/quiz` | [QuizzesController.cs:35](../src/Pragma.API/Controllers/QuizzesController.cs:35) | [index.html:13793](../src/Pragma.API/wwwroot/portal/index.html:13793) |
| POST | `/api/lessons/{…}/toggle-complete` | [ProgressController.cs:40](../src/Pragma.API/Controllers/ProgressController.cs:40) | [index.html:12282](../src/Pragma.API/wwwroot/portal/index.html:12282) |
| PUT | `/api/lessons/{…}/video-position` | [ProgressController.cs:27](../src/Pragma.API/Controllers/ProgressController.cs:27) | [index.html:11925](../src/Pragma.API/wwwroot/portal/index.html:11925), [index.html:12309](../src/Pragma.API/wwwroot/portal/index.html:12309) |
| POST | `/api/live-sessions` | [LiveSessionsController.cs:76](../src/Pragma.API/Controllers/LiveSessionsController.cs:76) | [index.html:11605](../src/Pragma.API/wwwroot/portal/index.html:11605) |
| DELETE | `/api/live-sessions/{…}` | [LiveSessionsController.cs:125](../src/Pragma.API/Controllers/LiveSessionsController.cs:125) | [index.html:11667](../src/Pragma.API/wwwroot/portal/index.html:11667) |
| POST | `/api/live-sessions/{…}/cancel` | [LiveSessionsController.cs:110](../src/Pragma.API/Controllers/LiveSessionsController.cs:110) | [index.html:11648](../src/Pragma.API/wwwroot/portal/index.html:11648) |
| POST | `/api/live-sessions/{…}/join` | [LiveSessionsController.cs:139](../src/Pragma.API/Controllers/LiveSessionsController.cs:139) | [index.html:11424](../src/Pragma.API/wwwroot/portal/index.html:11424) |
| GET | `/api/live-sessions/{…}/recording` | [LiveSessionsController.cs:168](../src/Pragma.API/Controllers/LiveSessionsController.cs:168) | [index.html:11446](../src/Pragma.API/wwwroot/portal/index.html:11446) |
| POST | `/api/live-sessions/{…}/sync-recording` | [LiveSessionsController.cs:154](../src/Pragma.API/Controllers/LiveSessionsController.cs:154) | [index.html:11630](../src/Pragma.API/wwwroot/portal/index.html:11630) |
| POST | `/api/live-sessions/{id}/end` | [LiveSessionsController.cs:228](../src/Pragma.API/Controllers/LiveSessionsController.cs:228) | [groups.js:377](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:377) |
| POST | `/api/live-sessions/{id}/heartbeat` | [LiveSessionsController.cs:213](../src/Pragma.API/Controllers/LiveSessionsController.cs:213) | [groups.js:449](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:449) |
| POST | `/api/live-sessions/{id}/join` | [LiveSessionsController.cs:139](../src/Pragma.API/Controllers/LiveSessionsController.cs:139) | [groups.js:264](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:264), [groups.js:313](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:313) |
| POST | `/api/live-sessions/{id}/start` | [LiveSessionsController.cs:198](../src/Pragma.API/Controllers/LiveSessionsController.cs:198) | [groups.js:247](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:247) |
| GET | `/api/live-sessions/cohort/{…}` | [LiveSessionsController.cs:47](../src/Pragma.API/Controllers/LiveSessionsController.cs:47) | [index.html:11553](../src/Pragma.API/wwwroot/portal/index.html:11553) |
| GET | `/api/live-sessions/groups/{cohortId}/live-status` | [LiveSessionsController.cs:242](../src/Pragma.API/Controllers/LiveSessionsController.cs:242) | [groups.js:256](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:256), [groups.js:415](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:415) |
| POST | `/api/live-sessions/groups/{cohortId}/start-now` | [LiveSessionsController.cs:183](../src/Pragma.API/Controllers/LiveSessionsController.cs:183) | [groups.js:212](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:212) |
| GET | `/api/live-sessions/my` | [LiveSessionsController.cs:32](../src/Pragma.API/Controllers/LiveSessionsController.cs:32) | [index.html:11408](../src/Pragma.API/wwwroot/portal/index.html:11408) |
| PUT | `/api/modules/{…}` | [ModulesController.cs:46](../src/Pragma.API/Controllers/ModulesController.cs:46) | [curriculum.js:209](../src/Pragma.API/wwwroot/portal/js/modules/curriculum.js:209) |
| DELETE | `/api/notes/{…}` | [NotesController.cs:49](../src/Pragma.API/Controllers/NotesController.cs:49) | [index.html:12050](../src/Pragma.API/wwwroot/portal/index.html:12050) |
| GET | `/api/quiz-assignments` | [QuizAssignmentsController.cs:52](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:52) | [index.html:14168](../src/Pragma.API/wwwroot/portal/index.html:14168), [index.html:14168](../src/Pragma.API/wwwroot/portal/index.html:14168) |
| POST | `/api/quiz-assignments` | [QuizAssignmentsController.cs:37](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:37) | [index.html:14238](../src/Pragma.API/wwwroot/portal/index.html:14238) |
| DELETE | `/api/quiz-assignments/{…}` | [QuizAssignmentsController.cs:96](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:96) | [index.html:14278](../src/Pragma.API/wwwroot/portal/index.html:14278) |
| POST | `/api/quiz-assignments/{…}/submit` | [QuizAssignmentsController.cs:141](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:141) | [index.html:14386](../src/Pragma.API/wwwroot/portal/index.html:14386) |
| GET | `/api/quiz-assignments/{…}/take` | [QuizAssignmentsController.cs:125](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:125) | [index.html:14329](../src/Pragma.API/wwwroot/portal/index.html:14329) |
| PUT | `/api/quiz-assignments/{…}/toggle-active` | [QuizAssignmentsController.cs:81](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:81) | [index.html:14264](../src/Pragma.API/wwwroot/portal/index.html:14264) |
| GET | `/api/quiz-assignments/my-assigned` | [QuizAssignmentsController.cs:66](../src/Pragma.API/Controllers/QuizAssignmentsController.cs:66) | [index.html:14312](../src/Pragma.API/wwwroot/portal/index.html:14312) |
| GET | `/api/quiz-reviews/{…}` | [QuizReviewsController.cs:44](../src/Pragma.API/Controllers/QuizReviewsController.cs:44) | [index.html:12796](../src/Pragma.API/wwwroot/portal/index.html:12796) |
| POST | `/api/quiz-reviews/{…}/grade` | [QuizReviewsController.cs:58](../src/Pragma.API/Controllers/QuizReviewsController.cs:58) | [index.html:12823](../src/Pragma.API/wwwroot/portal/index.html:12823) |
| GET | `/api/quiz-reviews/pending` | [QuizReviewsController.cs:31](../src/Pragma.API/Controllers/QuizReviewsController.cs:31) | [index.html:12776](../src/Pragma.API/wwwroot/portal/index.html:12776) |
| GET | `/api/quiz-templates` | [QuizTemplatesController.cs:49](../src/Pragma.API/Controllers/QuizTemplatesController.cs:49) | [index.html:13964](../src/Pragma.API/wwwroot/portal/index.html:13964), [index.html:14118](../src/Pragma.API/wwwroot/portal/index.html:14118) |
| GET | `/api/quiz-templates/{…}` | [QuizTemplatesController.cs:64](../src/Pragma.API/Controllers/QuizTemplatesController.cs:64) | [index.html:14010](../src/Pragma.API/wwwroot/portal/index.html:14010), [index.html:14118](../src/Pragma.API/wwwroot/portal/index.html:14118) |
| DELETE | `/api/quiz-templates/{…}` | [QuizTemplatesController.cs:94](../src/Pragma.API/Controllers/QuizTemplatesController.cs:94) | [index.html:14147](../src/Pragma.API/wwwroot/portal/index.html:14147) |
| DELETE | `/api/quizzes/{…}` | [QuizzesController.cs:115](../src/Pragma.API/Controllers/QuizzesController.cs:115) | [curriculum.js:184](../src/Pragma.API/wwwroot/portal/js/modules/curriculum.js:184) |
| GET | `/api/quizzes/{…}` | [QuizzesController.cs:130](../src/Pragma.API/Controllers/QuizzesController.cs:130) | [quiz-history.js:14](../src/Pragma.API/wwwroot/portal/js/modules/quiz-history.js:14) |
| GET | `/api/quizzes/{…}/for-taking` | [QuizzesController.cs:145](../src/Pragma.API/Controllers/QuizzesController.cs:145) | [index.html:12457](../src/Pragma.API/wwwroot/portal/index.html:12457) |
| POST | `/api/quizzes/{…}/submit` | [QuizzesController.cs:179](../src/Pragma.API/Controllers/QuizzesController.cs:179) | [index.html:12155](../src/Pragma.API/wwwroot/portal/index.html:12155) |
| GET | `/api/quizzes/session/active` | [QuizzesController.cs:163](../src/Pragma.API/Controllers/QuizzesController.cs:163) | [index.html:12447](../src/Pragma.API/wwwroot/portal/index.html:12447) |
| GET | `/api/student/my-grades/cohorts` | [StudentGradesController.cs:50](../src/Pragma.API/Controllers/StudentGradesController.cs:50) | [index.html:9560](../src/Pragma.API/wwwroot/portal/index.html:9560), [index.html:14423](../src/Pragma.API/wwwroot/portal/index.html:14423) |
| GET | `/api/student/my-grades/cohorts/{…}` | [StudentGradesController.cs:64](../src/Pragma.API/Controllers/StudentGradesController.cs:64) | [index.html:9565](../src/Pragma.API/wwwroot/portal/index.html:9565), [index.html:14452](../src/Pragma.API/wwwroot/portal/index.html:14452) |
| GET | `/api/student/my-grades/courses` | [StudentGradesController.cs:35](../src/Pragma.API/Controllers/StudentGradesController.cs:35) | [course-grades.js:15](../src/Pragma.API/wwwroot/portal/js/modules/course-grades.js:15) |
| POST | `/api/subscription/cancel` | [SubscriptionController.cs:172](../src/Pragma.API/Controllers/SubscriptionController.cs:172) | [index.html:11212](../src/Pragma.API/wwwroot/portal/index.html:11212) |
| POST | `/api/subscription/checkout` | [SubscriptionController.cs:64](../src/Pragma.API/Controllers/SubscriptionController.cs:64) | [index.html:11133](../src/Pragma.API/wwwroot/portal/index.html:11133) |
| POST | `/api/subscription/checkout/{…}/confirm-3ds` | [SubscriptionController.cs:120](../src/Pragma.API/Controllers/SubscriptionController.cs:120) | [index.html:11160](../src/Pragma.API/wwwroot/portal/index.html:11160) |
| POST | `/api/subscription/checkout/{…}/pay` | [SubscriptionController.cs:99](../src/Pragma.API/Controllers/SubscriptionController.cs:99) | [index.html:11141](../src/Pragma.API/wwwroot/portal/index.html:11141) |
| GET | `/api/subscription/payments` | [SubscriptionController.cs:140](../src/Pragma.API/Controllers/SubscriptionController.cs:140) | [index.html:11031](../src/Pragma.API/wwwroot/portal/index.html:11031) |
| GET | `/api/subscription/payments/{…}/receipt` | [SubscriptionController.cs:153](../src/Pragma.API/Controllers/SubscriptionController.cs:153) | [index.html:11171](../src/Pragma.API/wwwroot/portal/index.html:11171) |
| GET | `/api/subscription/plans` | [SubscriptionController.cs:56](../src/Pragma.API/Controllers/SubscriptionController.cs:56) | [index.html:11022](../src/Pragma.API/wwwroot/portal/index.html:11022) |
| GET | `/api/subscription/status` | [SubscriptionController.cs:41](../src/Pragma.API/Controllers/SubscriptionController.cs:41) | [index.html:10970](../src/Pragma.API/wwwroot/portal/index.html:10970) |
| POST | `/api/teacher/grades` | [TeacherController.cs:70](../src/Pragma.API/Controllers/TeacherController.cs:70) | [index.html:13534](../src/Pragma.API/wwwroot/portal/index.html:13534) |
| GET | `/api/teacher/groups` | [TeacherController.cs:40](../src/Pragma.API/Controllers/TeacherController.cs:40) | [index.html:13010](../src/Pragma.API/wwwroot/portal/index.html:13010) |
| GET | `/api/teacher/groups/{…}/export-excel` | [TeacherController.cs:111](../src/Pragma.API/Controllers/TeacherController.cs:111) | [index.html:13566](../src/Pragma.API/wwwroot/portal/index.html:13566) |
| GET | `/api/teacher/groups/{…}/quizzes` | [TeacherController.cs:85](../src/Pragma.API/Controllers/TeacherController.cs:85) | [index.html:13468](../src/Pragma.API/wwwroot/portal/index.html:13468) |
| GET | `/api/teacher/groups/{…}/students` | [TeacherController.cs:55](../src/Pragma.API/Controllers/TeacherController.cs:55) | [index.html:13050](../src/Pragma.API/wwwroot/portal/index.html:13050) |
| POST | `/api/v1/account/avatar` | [AccountController.cs:397](../src/Pragma.API/Controllers/AccountController.cs:397) | [index.html:9910](../src/Pragma.API/wwwroot/portal/index.html:9910) |
| DELETE | `/api/v1/account/avatar` | [AccountController.cs:430](../src/Pragma.API/Controllers/AccountController.cs:430) | [index.html:9941](../src/Pragma.API/wwwroot/portal/index.html:9941) |
| PUT | `/api/v1/account/email` | [AccountController.cs:98](../src/Pragma.API/Controllers/AccountController.cs:98) | [index.html:10033](../src/Pragma.API/wwwroot/portal/index.html:10033) |
| DELETE | `/api/v1/account/email/pending` | [AccountController.cs:142](../src/Pragma.API/Controllers/AccountController.cs:142) | [index.html:10101](../src/Pragma.API/wwwroot/portal/index.html:10101) |
| POST | `/api/v1/account/email/resend` | [AccountController.cs:123](../src/Pragma.API/Controllers/AccountController.cs:123) | [index.html:10071](../src/Pragma.API/wwwroot/portal/index.html:10071) |
| POST | `/api/v1/account/logout-all` | [AccountController.cs:334](../src/Pragma.API/Controllers/AccountController.cs:334) | [index.html:10486](../src/Pragma.API/wwwroot/portal/index.html:10486) |
| POST | `/api/v1/account/logout-other-devices` | [AccountController.cs:351](../src/Pragma.API/Controllers/AccountController.cs:351) | [index.html:10457](../src/Pragma.API/wwwroot/portal/index.html:10457) |
| GET | `/api/v1/account/me` | [AccountController.cs:58](../src/Pragma.API/Controllers/AccountController.cs:58) | [index.html:9810](../src/Pragma.API/wwwroot/portal/index.html:9810), [index.html:12574](../src/Pragma.API/wwwroot/portal/index.html:12574) |
| PUT | `/api/v1/account/password` | [AccountController.cs:212](../src/Pragma.API/Controllers/AccountController.cs:212) | [index.html:10141](../src/Pragma.API/wwwroot/portal/index.html:10141) |
| PUT | `/api/v1/account/preferences` | [AccountController.cs:311](../src/Pragma.API/Controllers/AccountController.cs:311) | [index.html:9360](../src/Pragma.API/wwwroot/portal/index.html:9360), [index.html:9420](../src/Pragma.API/wwwroot/portal/index.html:9420), [index.html:9720](../src/Pragma.API/wwwroot/portal/index.html:9720), [index.html:9858](../src/Pragma.API/wwwroot/portal/index.html:9858) (+1) |
| PUT | `/api/v1/account/profile` | [AccountController.cs:75](../src/Pragma.API/Controllers/AccountController.cs:75) | [index.html:9980](../src/Pragma.API/wwwroot/portal/index.html:9980), [index.html:10204](../src/Pragma.API/wwwroot/portal/index.html:10204) |
| POST | `/api/v1/account/set-password` | [AccountController.cs:251](../src/Pragma.API/Controllers/AccountController.cs:251) | [index.html:10290](../src/Pragma.API/wwwroot/portal/index.html:10290) |
| GET | `/api/v1/account/users/{…}/public-profile` | [AccountController.cs:384](../src/Pragma.API/Controllers/AccountController.cs:384) | [index.html:10513](../src/Pragma.API/wwwroot/portal/index.html:10513) |
| GET | `/api/v1/announcements` | [AnnouncementsController.cs:28](../src/Pragma.API/Controllers/AnnouncementsController.cs:28) | [index.html:14296](../src/Pragma.API/wwwroot/portal/index.html:14296), [groups.js:137](../src/Pragma.API/wwwroot/portal/js/modules/groups.js:137) |
| POST | `/api/v1/auth/google` | [AuthController.cs:269](../src/Pragma.API/Controllers/AuthController.cs:269) | [login.html:244](../src/Pragma.API/wwwroot/portal/login.html:244), [register.html:480](../src/Pragma.API/wwwroot/portal/register.html:480) |
| POST | `/api/v1/auth/login` | [AuthController.cs:212](../src/Pragma.API/Controllers/AuthController.cs:212) | [index.html:10697](../src/Pragma.API/wwwroot/portal/index.html:10697), [login.html:330](../src/Pragma.API/wwwroot/portal/login.html:330) |
| POST | `/api/v1/auth/logout` | [AuthController.cs:360](../src/Pragma.API/Controllers/AuthController.cs:360) | [index.html:10772](../src/Pragma.API/wwwroot/portal/index.html:10772), [session.js:102](../src/Pragma.API/wwwroot/portal/js/session.js:102) |
| POST | `/api/v1/auth/passwordless/request` | [AuthController.cs:296](../src/Pragma.API/Controllers/AuthController.cs:296) | [login.html:272](../src/Pragma.API/wwwroot/portal/login.html:272) |
| POST | `/api/v1/auth/passwordless/verify` | [AuthController.cs:315](../src/Pragma.API/Controllers/AuthController.cs:315) | [login.html:302](../src/Pragma.API/wwwroot/portal/login.html:302), [callback.html:41](../src/Pragma.API/wwwroot/portal/callback.html:41) |
| POST | `/api/v1/auth/refresh` | [AuthController.cs:338](../src/Pragma.API/Controllers/AuthController.cs:338) | [index.html:9459](../src/Pragma.API/wwwroot/portal/index.html:9459) |
| POST | `/api/v1/auth/register` | [AuthController.cs:60](../src/Pragma.API/Controllers/AuthController.cs:60) | [register.html:607](../src/Pragma.API/wwwroot/portal/register.html:607) |
| GET | `/api/v1/lessons/{lessonId}/questions` | [LessonQaController.cs:27](../src/Pragma.API/Controllers/LessonQaController.cs:27) | [lesson-qa.js:22](../src/Pragma.API/wwwroot/portal/js/modules/lesson-qa.js:22) |
| POST | `/api/v1/lessons/{lessonId}/questions` | [LessonQaController.cs:50](../src/Pragma.API/Controllers/LessonQaController.cs:50) | [lesson-qa.js:73](../src/Pragma.API/wwwroot/portal/js/modules/lesson-qa.js:73) |
| GET | `/api/v1/notifications` | [NotificationsController.cs:28](../src/Pragma.API/Controllers/NotificationsController.cs:28) | [index.html:10367](../src/Pragma.API/wwwroot/portal/index.html:10367) |
| POST | `/api/v1/notifications/{…}/read` | [NotificationsController.cs:62](../src/Pragma.API/Controllers/NotificationsController.cs:62) | [index.html:10383](../src/Pragma.API/wwwroot/portal/index.html:10383) |
| POST | `/api/v1/notifications/read-all` | [NotificationsController.cs:77](../src/Pragma.API/Controllers/NotificationsController.cs:77) | [index.html:10434](../src/Pragma.API/wwwroot/portal/index.html:10434) |
| GET | `/api/v1/notifications/unread-count` | [NotificationsController.cs:47](../src/Pragma.API/Controllers/NotificationsController.cs:47) | [index.html:10355](../src/Pragma.API/wwwroot/portal/index.html:10355) |
| POST | `/api/v1/questions/{questionId}/answers` | [LessonQaController.cs:72](../src/Pragma.API/Controllers/LessonQaController.cs:72) | [lesson-qa.js:98](../src/Pragma.API/wwwroot/portal/js/modules/lesson-qa.js:98) |

## Əlavə B: Admin MVC → API cədvəli

`HttpClient.BaseAddress = …/api/`. Hamısı ✅ uyğundur.

| Metod | URL (Admin → API) | Backend action | PragmaApiClient |
|---|---|---|---|
| POST | `/api/auth/login` | [AuthController.cs:212](../src/Pragma.API/Controllers/AuthController.cs:212) | [:60](../src/Pragma.Admin/Services/PragmaApiClient.cs:60) |
| GET | `/api/admin/statistics` | [AdminController.cs:244](../src/Pragma.API/Controllers/AdminController.cs:244) | [:104](../src/Pragma.Admin/Services/PragmaApiClient.cs:104) |
| GET | `/api/admin/statistics/export-excel` | [AdminController.cs:255](../src/Pragma.API/Controllers/AdminController.cs:255) | [:115](../src/Pragma.Admin/Services/PragmaApiClient.cs:115) |
| GET | `/api/courses` | [CoursesController.cs:33](../src/Pragma.API/Controllers/CoursesController.cs:33) | [:138](../src/Pragma.Admin/Services/PragmaApiClient.cs:138) |
| GET | `/api/courses/{id}` | [CoursesController.cs:71](../src/Pragma.API/Controllers/CoursesController.cs:71) | [:149](../src/Pragma.Admin/Services/PragmaApiClient.cs:149) |
| POST | `/api/courses` | [CoursesController.cs:116](../src/Pragma.API/Controllers/CoursesController.cs:116) | [:162](../src/Pragma.Admin/Services/PragmaApiClient.cs:162) |
| PUT | `/api/courses/{id}` | [CoursesController.cs:130](../src/Pragma.API/Controllers/CoursesController.cs:130) | [:174](../src/Pragma.Admin/Services/PragmaApiClient.cs:174) |
| PUT | `/api/courses/{id}/publish` | [CoursesController.cs:160](../src/Pragma.API/Controllers/CoursesController.cs:160) | [:185](../src/Pragma.Admin/Services/PragmaApiClient.cs:185) |
| PUT | `/api/courses/{id}/unpublish` | [CoursesController.cs:175](../src/Pragma.API/Controllers/CoursesController.cs:175) | [:196](../src/Pragma.Admin/Services/PragmaApiClient.cs:196) |
| DELETE | `/api/courses/{id}` | [CoursesController.cs:145](../src/Pragma.API/Controllers/CoursesController.cs:145) | [:207](../src/Pragma.Admin/Services/PragmaApiClient.cs:207) |
| POST | `/api/courses/{courseId}/modules` | [CoursesController.cs:190](../src/Pragma.API/Controllers/CoursesController.cs:190) | [:216](../src/Pragma.Admin/Services/PragmaApiClient.cs:216) |
| PUT | `/api/courses/{courseId}/modules/{moduleId}` | [CoursesController.cs:205](../src/Pragma.API/Controllers/CoursesController.cs:205) | [:228](../src/Pragma.Admin/Services/PragmaApiClient.cs:228) |
| DELETE | `/api/courses/{courseId}/modules/{moduleId}` | [CoursesController.cs:220](../src/Pragma.API/Controllers/CoursesController.cs:220) | [:235](../src/Pragma.Admin/Services/PragmaApiClient.cs:235) |
| POST | `/api/courses/{courseId}/modules/{moduleId}/lessons` | [CoursesController.cs:235](../src/Pragma.API/Controllers/CoursesController.cs:235) | [:244](../src/Pragma.Admin/Services/PragmaApiClient.cs:244) |
| PUT | `/api/courses/{courseId}/modules/{moduleId}/lessons/{lessonId}` | [CoursesController.cs:250](../src/Pragma.API/Controllers/CoursesController.cs:250) | [:256](../src/Pragma.Admin/Services/PragmaApiClient.cs:256) |
| DELETE | `/api/courses/{courseId}/modules/{moduleId}/lessons/{lessonId}` | [CoursesController.cs:265](../src/Pragma.API/Controllers/CoursesController.cs:265) | [:263](../src/Pragma.Admin/Services/PragmaApiClient.cs:263) |
| GET | `/api/categories` | [CategoriesController.cs:25](../src/Pragma.API/Controllers/CategoriesController.cs:25) | [:269](../src/Pragma.Admin/Services/PragmaApiClient.cs:269) |
| POST | `/api/categories` | [CategoriesController.cs:68](../src/Pragma.API/Controllers/CategoriesController.cs:68) | [:283](../src/Pragma.Admin/Services/PragmaApiClient.cs:283) |
| PUT | `/api/categories/{id}` | [CategoriesController.cs:84](../src/Pragma.API/Controllers/CategoriesController.cs:84) | [:296](../src/Pragma.Admin/Services/PragmaApiClient.cs:296) |
| DELETE | `/api/categories/{id}` | [CategoriesController.cs:95](../src/Pragma.API/Controllers/CategoriesController.cs:95) | [:307](../src/Pragma.Admin/Services/PragmaApiClient.cs:307) |
| GET | `/api/cohorts` | [CohortsController.cs:59](../src/Pragma.API/Controllers/CohortsController.cs:59) | [:327](../src/Pragma.Admin/Services/PragmaApiClient.cs:327) |
| GET | `/api/cohorts/{id}` | [CohortsController.cs:114](../src/Pragma.API/Controllers/CohortsController.cs:114) | [:338](../src/Pragma.Admin/Services/PragmaApiClient.cs:338) |
| POST | `/api/cohorts` | [CohortsController.cs:45](../src/Pragma.API/Controllers/CohortsController.cs:45) | [:351](../src/Pragma.Admin/Services/PragmaApiClient.cs:351) |
| PUT | `/api/cohorts/{id}` | [CohortsController.cs:129](../src/Pragma.API/Controllers/CohortsController.cs:129) | [:366](../src/Pragma.Admin/Services/PragmaApiClient.cs:366) |
| DELETE | `/api/cohorts/{id}` | [CohortsController.cs:144](../src/Pragma.API/Controllers/CohortsController.cs:144) | [:373](../src/Pragma.Admin/Services/PragmaApiClient.cs:373) |
| POST | `/api/cohorts/{cohortId}/students` | [CohortsController.cs:189](../src/Pragma.API/Controllers/CohortsController.cs:189) | [:382](../src/Pragma.Admin/Services/PragmaApiClient.cs:382) |
| POST | `/api/cohorts/{cohortId}/students/{studentId}/reinstate` | [CohortsController.cs:219](../src/Pragma.API/Controllers/CohortsController.cs:219) | [:391](../src/Pragma.Admin/Services/PragmaApiClient.cs:391) |
| POST | `/api/cohorts/{cohortId}/attendance` | [CohortsController.cs:267](../src/Pragma.API/Controllers/CohortsController.cs:267) | [:404](../src/Pragma.Admin/Services/PragmaApiClient.cs:404) |
| GET | `/api/cohorts/{cohortId}/students` | [CohortsController.cs:233](../src/Pragma.API/Controllers/CohortsController.cs:233) | [:411](../src/Pragma.Admin/Services/PragmaApiClient.cs:411) |
| POST | `/api/admin/grades/adjust` | [AdminController.cs:228](../src/Pragma.API/Controllers/AdminController.cs:228) | [:424](../src/Pragma.Admin/Services/PragmaApiClient.cs:424) |
| GET | `/api/certificates` | [CertificatesController.cs:116](../src/Pragma.API/Controllers/CertificatesController.cs:116) | [:439](../src/Pragma.Admin/Services/PragmaApiClient.cs:439) |
| POST | `/api/certificates/{Uri.EscapeDataString(code)}/revoke` | [CertificatesController.cs:132](../src/Pragma.API/Controllers/CertificatesController.cs:132) | [:452](../src/Pragma.Admin/Services/PragmaApiClient.cs:452) |
| GET | `/api/admin/users` | [AdminController.cs:34](../src/Pragma.API/Controllers/AdminController.cs:34) | [:467](../src/Pragma.Admin/Services/PragmaApiClient.cs:467) |
| GET | `/api/admin/users/{id}` | [AdminController.cs:50](../src/Pragma.API/Controllers/AdminController.cs:50) | [:478](../src/Pragma.Admin/Services/PragmaApiClient.cs:478) |
| POST | `/api/admin/users/staff` | [AdminController.cs:63](../src/Pragma.API/Controllers/AdminController.cs:63) | [:491](../src/Pragma.Admin/Services/PragmaApiClient.cs:491) |
| POST | `/api/admin/users/{id}/grant-pro` | [AdminController.cs:79](../src/Pragma.API/Controllers/AdminController.cs:79) | [:508](../src/Pragma.Admin/Services/PragmaApiClient.cs:508) |
| POST | `/api/admin/users/{id}/revoke-pro` | [AdminController.cs:113](../src/Pragma.API/Controllers/AdminController.cs:113) | [:519](../src/Pragma.Admin/Services/PragmaApiClient.cs:519) |
| POST | `/api/admin/users/{id}/approve-instructor` | [AdminController.cs:96](../src/Pragma.API/Controllers/AdminController.cs:96) | [:530](../src/Pragma.Admin/Services/PragmaApiClient.cs:530) |
| POST | `/api/admin/users` | [AdminController.cs:129](../src/Pragma.API/Controllers/AdminController.cs:129) | [:543](../src/Pragma.Admin/Services/PragmaApiClient.cs:543) |
| PUT | `/api/admin/users/{id}` | [AdminController.cs:145](../src/Pragma.API/Controllers/AdminController.cs:145) | [:555](../src/Pragma.Admin/Services/PragmaApiClient.cs:555) |
| DELETE | `/api/admin/users/{id}` | [AdminController.cs:162](../src/Pragma.API/Controllers/AdminController.cs:162) | [:562](../src/Pragma.Admin/Services/PragmaApiClient.cs:562) |
| POST | `/api/admin/users/{id}/toggle-lock` | [AdminController.cs:178](../src/Pragma.API/Controllers/AdminController.cs:178) | [:569](../src/Pragma.Admin/Services/PragmaApiClient.cs:569) |
| POST | `/api/admin/users/{id}/reset-password` | [AdminController.cs:194](../src/Pragma.API/Controllers/AdminController.cs:194) | [:582](../src/Pragma.Admin/Services/PragmaApiClient.cs:582) |
| PUT | `/api/admin/users/{id}/roles` | [AdminController.cs:211](../src/Pragma.API/Controllers/AdminController.cs:211) | [:591](../src/Pragma.Admin/Services/PragmaApiClient.cs:591) |
| GET | `/api/admin/audit-logs` | [AdminController.cs:267](../src/Pragma.API/Controllers/AdminController.cs:267) | [:615](../src/Pragma.Admin/Services/PragmaApiClient.cs:615) |
| GET | `/api/v1/announcements` | [AnnouncementsController.cs:28](../src/Pragma.API/Controllers/AnnouncementsController.cs:28) | [:633](../src/Pragma.Admin/Services/PragmaApiClient.cs:633) |
| POST | `/api/v1/announcements` | [AnnouncementsController.cs:48](../src/Pragma.API/Controllers/AnnouncementsController.cs:48) | [:646](../src/Pragma.Admin/Services/PragmaApiClient.cs:646) |
| DELETE | `/api/v1/announcements/{id}` | [AnnouncementsController.cs:68](../src/Pragma.API/Controllers/AnnouncementsController.cs:68) | [:661](../src/Pragma.Admin/Services/PragmaApiClient.cs:661) |
| GET | `/api/courses/{courseId}/gradebook` | [GradebookController.cs:32](../src/Pragma.API/Controllers/GradebookController.cs:32) | [:676](../src/Pragma.Admin/Services/PragmaApiClient.cs:676) |
| GET | `/api/courses/{courseId}/gradebook/export-excel` | [GradebookController.cs:42](../src/Pragma.API/Controllers/GradebookController.cs:42) | [:687](../src/Pragma.Admin/Services/PragmaApiClient.cs:687) |
| GET | `/api/gamification/leaderboard` | [GamificationController.cs:39](../src/Pragma.API/Controllers/GamificationController.cs:39) | [:703](../src/Pragma.Admin/Services/PragmaApiClient.cs:703) |
| GET | `/api/account/me` | [AccountController.cs:58](../src/Pragma.API/Controllers/AccountController.cs:58) | [:718](../src/Pragma.Admin/Services/PragmaApiClient.cs:718) |
| PUT | `/api/account/profile` | [AccountController.cs:75](../src/Pragma.API/Controllers/AccountController.cs:75) | [:737](../src/Pragma.Admin/Services/PragmaApiClient.cs:737) |
| PUT | `/api/account/password` | [AccountController.cs:212](../src/Pragma.API/Controllers/AccountController.cs:212) | [:756](../src/Pragma.Admin/Services/PragmaApiClient.cs:756) |
| POST | `/api/account/avatar` | [AccountController.cs:397](../src/Pragma.API/Controllers/AccountController.cs:397) | [:791](../src/Pragma.Admin/Services/PragmaApiClient.cs:791) |
| DELETE | `/api/account/avatar` | [AccountController.cs:430](../src/Pragma.API/Controllers/AccountController.cs:430) | [:816](../src/Pragma.Admin/Services/PragmaApiClient.cs:816) |
