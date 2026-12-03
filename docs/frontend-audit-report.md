# Frontend audit hesabatı (Portal + Admin MVC)

Heç bir fayl dəyişdirilməyib. Yoxlanan fayllar: `portal/index.html` (14 679 sətir), `login.html`, `register.html`, `callback.html`, `verify.html`, `js/**` və `Pragma.Admin/Views/**`.

---

## A. Backend dəyişikliklərindən yaranan boşluqlar

| Kod | Vəziyyət | Tapıntı |
|---|---|---|
| **K3** | ⚠️ Ölü UI | [index.html:13553](src/Pragma.API/wwwroot/portal/index.html:13553) `submitAttendance()` `/api/teacher/grades`-ə hər dəfə `absentCount/lateCount` göndərir, ona görə 400 alacaq. Amma `openAttendanceModal()` heç yerdən çağırılmır, yəni modal ([index.html:5270-5330](src/Pragma.API/wwwroot/portal/index.html:5270)) əlçatmazdır. Əsl davamiyyət jurnalı `POST /api/cohorts/{id}/attendance` ilə işləyir ([index.html:13393](src/Pragma.API/wwwroot/portal/index.html:13393)) və uyğundur. Bal formu ([index.html:13513](src/Pragma.API/wwwroot/portal/index.html:13513)) `null` göndərir, o da keçir. Ölü modalda limit `/3` və `/6` kimi sərt yazılıb. **Tövsiyə: modal və `submitAttendance` silinsin.** |
| **K2** | 🟡 Ümumi xəta | `takeAssignedQuiz` ([index.html:14391](src/Pragma.API/wwwroot/portal/index.html:14391)) 403 alanda `err.detail` toast-da görünür («Bu imtahan sizə təyin edilməyib»). Kod (`QuizAssignment.NotAssigned`) ayrıca idarə olunmur. Mətn yalnız AZ dilindədir. Submit-də 403 gələrsə modal açıq qalır, ayrıca izah verilmir. |
| **O2** | ❌ İstifadə olunmur | `refreshTokenExpiresUtc` frontend-də heç yerdə oxunmur, proaktiv refresh yoxdur. Əlavə olaraq backend-də uyğunsuzluq var: `login`/`register` `AuthResponseDto` qaytarır və orada bu sahə **yoxdur**. `google`/`passwordless`/`refresh` isə `TokenResultDto` qaytarır və sahə oradadır. |
| **O5** | 🟡 Qismən | Banner var ([index.html:2316](src/Pragma.API/wwwroot/portal/index.html:2316)). O, `/account/me`-dəki `isPendingInstructorApproval` sahəsi ilə proaktiv göstərilir, `submitNewCourse` də bloklanır. Amma 403 cavabındakı `code: "InstructorPendingApproval"` heç yerdə yoxlanmır. `loadInstructorData`-da 403 gələndə səssizcə boş siyahı göstərilir. `login.html` `saveAndRedirect` gözləyən Instructor-u birbaşa `?view=instructor`-a göndərir və bu sahəni nəzərə almır. |
| **O9** | 🟡 Qismən | Hər iki login ekranı 429 + `retryAfterSeconds` cavabında geri sayım göstərir, düyməni bloklayır və `remainingAttempts`-i göstərir. Problemlər: **(1)** AZ mətni «**3 dəfə** yanlış şifrə» deyir, backend isə 5 cəhd sayır ([az.js:757](src/Pragma.API/wwwroot/portal/js/i18n/az.js:757), index.html:6913, [login.html:173](src/Pragma.API/wwwroot/portal/login.html:173)). **(2)** 300 saniyə «300 saniyə» kimi göstərilir, dəqiqə ilə yazılmır. **(3)** IP rate limiter-in 429 cavabının gövdəsi boşdur (`OnRejected` yoxdur), ona görə istifadəçi yanıltıcı «Email və ya şifrə yanlışdır» mesajını görür. **(4)** Daimi blok (403 `Auth.LockedOut`) yalnız `detail` ilə göstərilir, bu isə qəbul ediləndir. |
| **O14/16/17/18/20** | 🟡 Ümumi | Portalda bu kodların heç biri ayrıca idarə olunmur, hamısı `detail || title` ilə toast-a düşür (yalnız AZ dilində). `FutureDate` halı jurnalda `:max="journalToday()"` (Bakı vaxtı) ilə öncədən qarşısı alınır ✅. **Admin MVC-də vəziyyət daha pisdir:** `CreateCohortAsync`, `UpdateCohortAsync`, `EnrollStudentInCohortAsync`, `ReinstateStudentInCohortAsync`, `AdjustAttendanceAsync` `bool/null` qaytarır. Ona görə ProblemDetails tamamilə itir və istifadəçi «icra edilə bilmədi» kimi ümumi mesaj görür. Admin davamiyyət modalında tarix `DateTime.UtcNow`-dur (Bakı deyil) və `max` yoxdur. |
| **O24** | 🟡 | `apiFetch` 401-də refresh edir, 403-ü isə toxunmadan qaytarır, bu uyğundur. `/auth/me` frontend-də istifadə olunmur. Problem: [login.html:264](src/Pragma.API/wwwroot/portal/login.html:264), `:322` və [callback.html:46](src/Pragma.API/wwwroot/portal/callback.html:46) `res.ok` yoxlanmazdan əvvəl `await res.json()` çağırır və `.catch` yoxdur. Boş gövdəli 401/429 cavabında «Şəbəkə xətası» göstərilir. |
| **O3** | 🔴 Təhlükəsizlik | Refresh token **həm** HttpOnly `pragma_rt` cookie-də, **həm də** `localStorage['pragma-refresh-token']`-də saxlanır. Bunu 5 yer yazır: index.html:10693, login.html:232, callback.html:50, register.html, ölü `api.js`/`auth.js`. Bu, HttpOnly cookie-nin mənasını aradan qaldırır, çünki istənilən XSS uzunömürlü token-i oğurlaya bilər. Backend refresh body boş olanda artıq cookie-dən oxuyur, yəni localStorage lazım deyil. Access token də localStorage-dadır. Bunun üstündən CSP `'unsafe-inline' 'unsafe-eval'` icazə verir. |
| **Admin Details.cshtml:182** | 🔴 Həmişə uğursuz | [Cohorts/Details.cshtml:182](src/Pragma.Admin/Views/Cohorts/Details.cshtml:182) `EnrollmentId` yerinə `StudentId` göndərir və nəticə `Enrollment.NotFound` olur. `CohortStudentDto`-da `EnrollmentId` sahəsi **ümumiyyətlə yoxdur**, ona görə düzəliş DTO dəyişikliyi tələb edir. **Əlavə bug:** modal `absent=EffectiveAbsences`, `late=0` ilə öncədən doldurulur. Backend isə `AbsentCount.HasValue` olduqda `Attendance.UseAttendanceEndpoint` (400) qaytarır, yəni EnrollmentId düzəlsə belə modal **yenə uğursuz** olacaq. Davamiyyət sahələri modaldan çıxarılmalıdır. Mini və final balları modala ötürülmür (`''`). |

---

## B. Ümumi frontend auditi

### 🔴 Bug-lar
1. **Bildirişlər tamamilə işləmir.** `index.html` `window.PragmaModules.dashboard`-a müraciət edir (10353-10423), amma `dashboard.js` heç bir səhifədə yüklənmir. Polling, siyahı və «oxundu» funksiyaları səssizcə `return` edir.
2. **Logout server-ə müraciət etmir** ([index.html:10748](src/Pragma.API/wwwroot/portal/index.html:10748)). `/auth/logout` çağırılmır, ona görə refresh token DB-də aktiv qalır və `pragma_rt` cookie silinmir.
3. **72 xam `fetch` və 45 `apiFetch`.** Jurnal, quiz submit, qiymətlər və qeydlər xam `fetch` + əl ilə `Bearer` istifadə edir, ona görə 401-də refresh olmur. Uzun vaxt limitli quiz-də token bitərsə cavablar itə bilər ([index.html:14447](src/Pragma.API/wwwroot/portal/index.html:14447)).
4. `apiFetch`-də retry-dan sonra gələn ikinci 401 yoxlanmır. `_retried` `fetch` options-a ötürülür, amma heç bir təsiri yoxdur.
5. Davamiyyət xəbərdarlığı `>= 4` kimi sərt yazılıb ([index.html:1469](src/Pragma.API/wwwroot/portal/index.html:1469), [1495](src/Pragma.API/wwwroot/portal/index.html:1495)). Qayda `maxAbsenceLimit - 2` tələb edir. Yaşıl rəng `>= 70` şərtinə görə müvəqqəti balda da göstərilir.
6. `callback.html` Admin-i `?view=admin`-ə göndərir və token-i portalda saxlayır. `login.html` isə Admin-i MVC-yə yönləndirir. Bu ikisi bir-birinə uyğun deyil. `?view=instructor/teacher/dashboard` parametrləri `init`-də nəzərə alınmır (yalnız `profile` işləyir).

### 🔴 XSS (Admin MVC)
- `onclick="openAdjustModal('@st.StudentId', '@st.FullName', ...)"`. Razor `'` simvolunu `&#x27;` kimi kodlayır, amma brauzer atributu JS-dən əvvəl dekod edir. Nəticədə `x');alert(1);('` kimi ad admin panelində kod icra edir. Eyni problem bu yerlərdə var: [Cohorts/Details.cshtml:182, 186, 192](src/Pragma.Admin/Views/Cohorts/Details.cshtml:182), [Certificates/Index.cshtml:116](src/Pragma.Admin/Views/Certificates/Index.cshtml:116) (`StudentName`, `CourseTitle`), [Categories/Index.cshtml:48](src/Pragma.Admin/Views/Categories/Index.cshtml:48). Həll: `data-*` atributları və ya `@Json.Serialize`.

### 🟡 Təhlükəsizlik (portal)
- Portalda `x-html` yoxdur ✅. `innerHTML` yalnız sabit mətnlə işlədilir ✅. `openNotification` open-redirect-dən qorunur ✅.
- Prod-da `cdn.tailwindcss.com` (runtime JIT) işlədilir. `alpinejs@3.x.x` versiyası sabitlənməyib və SRI yoxdur. CSP-də `'unsafe-eval'` var.
- `login.html?code=` OTP-ni URL-də saxlayır və o, brauzer tarixçəsinə düşür.

### 🟡 Təkrarlanan kod və bölünmə
- Sessiya saxlama kodu 5 yerdə təkrarlanır: index.html login, login.html, register.html, callback.html, ölü `auth.js`.
- Login UI iki dəfə yazılıb: `index.html` modalı və `login.html`.
- Tərcümələr iki yerdədir: `index.html`-də daxili `translations` obyekti (~2500 sətir) və `js/i18n/{az,en,ru}.js` (hərəsi 1156 sətir).
- `index.html` tək `x-data` komponentidir (382 `x-show`, 123 `x-if`). Bütün view-lar `x-show` ilə DOM-da qalır, böyük `translations` obyekti də reaktivdir. Bu, lazımsız re-render və yaddaş yükü yaradır.

### 🟡 i18n / UX
- Backend `detail` mətnləri yalnız AZ dilindədir. EN/RU istifadəçisi AZ xəta mesajı görür.
- `login.html`, `callback.html` və `submitNewCourse` validasiyasında mətnlər sərt yazılmış AZ mətnidir.
- Tək toast var: yeni mesaj əvvəlkini silir.

### ⚪ İstifadə olunmayan kod
- Heç yerdə yüklənməyən fayllar: `js/api.js`, `js/search.js`, `js/i18n/i18n.js` (`PragmaTranslation`), `js/modules/{auth, dashboard, player, grades, certificates, teacher-attendance, teacher-gradebook, teacher-qa}.js`.
- Bu ölü modullar mövcud olmayan endpoint-lərə müraciət edir: `enrollments/my`, `cohorts/{id}/student-grades/me`, `notes?lessonId`, `lessons/{id}/qa`, `lessons/qa/{id}/answers`, `progress/lessons/{id}`. Bundan əlavə, `api.js` `/api/v1/` yox, `/api/` prefiksi qurur.
- `variants.html` («Dizayn variantları») publik olaraq açıqdır və heç yerdən link verilmir.
- Index.html-də əlçatmaz davamiyyət modalı və `openAttendanceModal`/`submitAttendance` (K3).

### Backend-də yan qeydlər (frontend auditindən kənar)
- [TeacherService.cs:346](src/Pragma.Application/Services/TeacherService.cs:346): `LateCount / 3` sərt yazılıb, `LateToAbsenceRatio` nəzərə alınmır.
- TeacherService.cs:539-550: 415-ci sətirdəki rədddən sonra bu kod əlçatmazdır.

---

## Prioritet
1. Admin XSS (`onclick`) + AdjustGrade modalı (DTO-ya `EnrollmentId` əlavə etmək, davamiyyət sahələrini çıxarmaq) + Admin ApiClient-in ProblemDetails-i ötürməsi
2. Bildirişlər (`dashboard.js` yüklənməsi və ya məntiqin köçürülməsi) + server tərəfli logout
3. O3: refresh token-i localStorage-dan çıxarmaq + xam `fetch`-ləri `apiFetch`-ə keçirmək
4. O9 mətnləri («3 dəfə» → 5, dəqiqə formatı, rate-limit 429 gövdəsi), O5 403 kodunun idarəsi, `res.json()` qorunması
5. Ölü kodun təmizlənməsi və i18n təkrarlarının birləşdirilməsi
