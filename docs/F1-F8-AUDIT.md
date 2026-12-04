# Pragma LMS — "Project 20: Online LMS" tələblərinə qarşı audit (F1–F8, D1–D4)

Tarix: 2026-12-01 · Əhatə: yalnız oxuma/audit, kod dəyişdirilməyib. Sübutlar `fayl:sətir` formatındadır (`index.html` = `src/Pragma.API/wwwroot/portal/index.html`).
Canlı yoxlama (API 5298, seed hesabları) yalnız 3 nöqtə üçün edilib — E bölməsində qeyd olunub.

## A) Xülasə cədvəli

| ID | Tələb | Status | Əsas sübut | Boşluq | Ciddilik | Ölçü |
|---|---|---|---|---|---|---|
| F1 | Rol qeydiyyatı + ayrı panellər | ✅ Tam (audit sonrası tamamlandı) | `register.html`-də "Tələbə / Müəllim (Instructor)" seçimi → `POST /api/v1/auth/register` (`UserRoles.IsPublicRegistrationRole`); müəllim `IsPendingInstructorApproval` ilə yaranır, Admin MVC İstifadəçilər → "Təsdiqlə" (`POST /api/admin/users/{id}/approve-instructor`, AuditLog); təsdiqə qədər kurs yaratmaq 403; ayrı panellər `index.html` (student/teacher/instructor/admin); testlər `InstructorRegistrationIntegrationTests.cs` (5), `RegisterRequestValidatorTests.cs` | Teacher (kohort müəllimi) və Admin rolları yalnız admin tərəfindən verilir (bilərəkdən) | — | — |
| F2 | Kurs, modul, dərs (mətn/video), sıralama | ✅ Tam (audit sonrası tamamlandı) | Instructor paneli → "Modullar və Dərslər": `js/modules/curriculum.js` — modul/dərs yaratma, redaktə, silmə (mətn/video URL/müddət/önizləmə), HTML5 drag-and-drop + ↑↓ düymələri → `PUT /api/courses/{id}/modules/reorder`, `PUT /api/modules/{id}/lessons/reorder`; testlər `CurriculumBuilderIntegrationTests.cs` (3) | Dərslər modullar arasında sürüşdürülə bilmir (API yalnız modul daxili sıralamanı dəstəkləyir); yüklənə bilən resurslar hələ yoxdur (D1) | Kiçik | M |
| F3 | Yazılma və giriş idarəsi | ✅ Tam (kiçik boşluqlarla) | `index.html:1046` → `enrollOrOpenCourse` `:9902` → `POST /api/courses/{id}/enroll` (`CoursesController.cs:309`); giriş yoxlaması `CourseAccessService.cs:73-96`, `LessonService.cs:80-88` | Tələbə özü yazılmanı ləğv edə bilmir; müəllim üçün "çıxar" UI yoxdur (yalnız API `EnrollmentsController.cs:85`) | Kiçik | S |
| F4 | Quiz qurucusu, düzgün cavab, dərsə təyin | ✅ Tam (kiçik boşluqlarla) | UI `index.html:11826-11853` → `POST /api/lessons/{id}/quiz` (`QuizzesController.cs:32`); qiymətləndirmə `QuizService.cs:364-430`; nəticə UI `index.html:3392` | Portalda quiz redaktə/silmə UI yoxdur (API var `:97,:112`); yalnız çoxseçimli sual növü; qurucu yalnız Teacher menyusunda | Kiçik | M |
| F5 | Tamamla işarəsi, qaldığın yerdən davam | ✅ Tam (audit sonrası tamamlandı) | Pleyerdə "Dərsi tamamla / ✓ Tamamlanıb" → `POST /api/lessons/{id}/toggle-complete`; kurs səhifəsi `GET /api/courses/{id}/progress` ilə ✓ və "Davam et" (ilk tamamlanmamış dərs); seed faizləri real `LessonProgress` sətirləri ilə; testlər `LessonCompletionToggleTests.cs` | Yalnız video saniyəsi bərpa olunmur (dərs səviyyəsində resume işləyir) | Kiçik | M |
| F6 | Qiymət jurnalı: quiz balları + ümumi tamamlanma % | ✅ Tam (audit sonrası tamamlandı) | `GET /api/student/my-grades/courses` (`StudentCourseGradeService.cs`), "Qiymətlərim"də "Kurslar üzrə qiymət jurnalı" (`js/modules/course-grades.js`): tamamlanma faizi + hər quiz üzrə ən yaxşı nəticə/cəhd/status, self-paced və kohort kursları; testlər `StudentCourseGradeServiceTests.cs` (3), `StudentCourseGradesIntegrationTests.cs` (1) | — | — | — |
| F7 | Reytinq və yazılı rəy | ✅ Tam (audit sonrası tamamlandı) | `ReviewsController.cs`, `ReviewService.cs`, portal `js/modules/reviews.js` + kurs detal modalı | Admin MVC-də ayrıca rəy moderasiya səhifəsi yoxdur (Admin portal modalından və API ilə silir) | Kiçik | S |
| F8 | Tamamlama sertifikatı | ✅ Tam (asılılıqla) | `CertificateService.cs:68,95,146`; `CertificatesController.cs:32-75`; yükləmə `index.html:10903`; doğrulama `verify.html:113,189`; QR `QuestPdf...Generator` (QRCoder) | Praktikada F5 boşluğuna görə videosuz dərsi olan kursda 100%-ə çatmaq mümkün deyil; "Linki kopyala/paylaş" düyməsi yoxdur | Orta | S |
| D1 | Dərs: mətn + video + resurs + quiz | 🟡 Qismən | `Lesson.cs:18,23,28,40,43`; videosuz dərsdə mətn video sahəsində, video+mətn dərsində "📄 Dərs mətni" tabı (audit sonrası) | Yüklənə bilən resurs: entity/DTO var (`LessonResource.cs`, `LessonService.cs:71,90`), amma upload endpoint, UI və seed yoxdur | Orta | L |
| D2 | Öz tempində öyrənmə, kataloq axtarış/filtr | ✅ Tam | `Course.DeliveryMode`, `CertificateService.cs:95`; kataloq filtri `index.html:902-908`, `CoursesController.cs:33` | — | — | — |
| D3 | Demo seed | 🟡 Qismən | Seeder: 4 quiz, 9 QuizAttempt, 3 sertifikat, kohortlar, elanlar | Rəy/reytinq 0, LessonProgress 0, LessonResource 0; 7 video ID-dən 6-sı YouTube-da əlçatmaz (404) | Orta | S |
| D4 | Avtomatlaşdırılmış testlər | 🟡 Qismən | 497 unit + 167 integration; F1/F3/F8 yaxşı əhatəli | F7 üçün 0 test, reorder üçün 0, quiz auto-grading üçün birbaşa test zəif (1), tərəqqi üçün yalnız validator testi | Orta | M |

> **Audit sonrası əlavə (quiz əsaslı irəliləmə):** hər 2-3 dərsdən sonra bölmə quizi (seed: Frontend və AI kurslarında 2-ci dərsdə, C#-da 4-cü dərsdə yekun quiz; keçid 60%, limitsiz cəhd). Quizdən sonrakı dərslər quiz keçilənə qədər kilidlidir (`LessonGatingService`, server tərəfində), quiz keçiləndə dərs tamamlanır, self-paced sertifikat bütün quizlər keçilmədən verilmir. Instructor kurrikulum qurucusundan dərsə quiz əlavə edə/silə bilir. Testlər: `QuizGatedProgressionTests.cs` (6), `QuizGatedProgressionIntegrationTests.cs` (1), `CurriculumBuilderIntegrationTests.cs`.

## B) Ətraflı tapıntılar

### F1 — Qeydiyyat və paneller (🟡)
- **a)** İctimai qeydiyyat: `register.html:91` (`submitRegister()`) → `POST /api/v1/auth/register` (`AuthController.cs:56`). `RegisterRequestDto` `Role` sahəsi qəbul edir, lakin validator (`RegisterRequestValidator.cs:42-44`) və controller (`AuthController.cs` ~91-102) yalnız `Student`-ə icazə verir. Canlı: `role=Instructor` → **400**. Müəllim/Instructor-u Admin yaradır: `POST /api/admin/users/staff` (`AdminController.cs:63`), `PUT users/{id}/roles` (`:194`). Tapşırıqdakı "Instructors register on the platform" ilə **boşluq**.
- **b)** Giriş sonrası görünüşlər (`index.html:432-449`, sidebar `~186-370` rol şərtləri):
  - Student: Mənim Dərslərim (`dashboard` :505), Qiymətlərim (:1109), Kataloq (:882), Liderlər (:1059), Qruplarım, Profil, Ayarlar, pleyer (:3200).
  - Teacher: Müəllim Kabineti (:1583) → Jurnal, Quizlər, Qruplarım & Dərs saatları; Qruplarım; Profil/Ayarlar.
  - Instructor: Instructor paneli (:2115) → Kurslarım, Yeni kurs, Modullar və Dərslər (oxu), Tələbə qeydiyyatı; Qruplarım.
  - Admin: Admin paneli (:1436) + Admin MVC (5089).
  - **Teacher vs Instructor:** Instructor kursun sahibidir (kurs yaradır, dərc edir, tələbə yazır); Teacher kohortun müəllimidir (davamiyyət, qiymət, quiz, canlı dərs). Policy `CanManageCourses` = Admin, Instructor, Moderator (`Program.cs:175`).
- **c)** Validasiya: e-poçt formatı (`RegisterRequestValidator.cs:26`), parol siyasəti (:30-34: uzunluq, böyük/kiçik hərf, rəqəm, simvol). Testlər: `Stage12RegisterAndProfileIntegrationTests.cs:46` (uğurlu), `:78` (dublikat e-poçt, zəif parol, uyğunsuzluq → ProblemDetails).
- **Həll planı:** `register.html`-ə "Tələbə / Müəllim" seçimi; `RegisterRequestValidator` və `AuthController`-də `Instructor`-a icazə (ideal halda `IsApproved=false` + Admin təsdiqi, yoxdursa birbaşa); `AuthService` rol təyini; integration test `Register_Instructor_CreatesInstructorRole`. Risk: təhlükəsizlik qaydası (ictimai qeydiyyat yalnız Student) bilərəkdən qoyulub — qərar verilməlidir; alternativ: müdafiədə "Instructor-u admin dəvət edir" kimi əsaslandırmaq.

### F2 — Kurs yaratma (🟡)
- **a)** Instructor portalda kurs yaradır: `index.html:11139` `submitNewCourse` (Instructor paneli "Yeni kurs"), dərc/silmə `toggleInstructorCoursePublish`, `deleteInstructorCourse`. Sahiblik: `CourseService.cs:477` (redaktə), `:571` (silmə), `:605/:645` (publish/unpublish), `:672` (reorder), `:745` (modul əlavə).
- **b)** Modul/dərs CRUD API: `CoursesController.cs:190,205,220,235,250,265`; `LessonsController.cs:31,57,72`. UI: yalnız Admin MVC (`Pragma.Admin/Controllers/CoursesController.cs:275-364`, `Views/Courses/Details.cshtml`), o da `[Authorize(Roles=Admin)]` (`:13`). Portaldakı "Modullar və Dərslər" tabı (`index.html:2257-2294`) yalnız siyahıdır. Dərs sahələri: `Content` (mətn, düz mətn — rich text/markdown yoxdur, `whitespace-pre-wrap` ilə göstərilir), `VideoUrl`, `DurationSeconds`, `IsPreview`, `Type` (`Lesson.cs:11-33`).
- **c)** Sıra sahəsi: `Module.OrderIndex`, `Lesson.OrderIndex` (bazada var). Reorder API: `PUT /api/courses/{id}/modules/reorder` (`CoursesController.cs:280`), `PUT /api/modules/{id}/lessons/reorder` (`ModulesController.cs:76`). UI: **drag-and-drop yoxdur** (`draggable|Sortable|dragstart` portal və Admin-də tapılmadı); Admin MVC-də yalnız rəqəm daxil etmə (`Details.cshtml:216,257`). Reorder API-ni heç bir UI çağırmır. Test: reorder üçün 0.
- **d)** Yüklənə bilən resurs: `LessonResource` entity (`LessonResource.cs:10-16`), `LessonDto.Resources` (`LessonDto.cs:31`), oxuma `LessonService.cs:71,90`. **Yoxdur:** upload endpoint, Admin/portal UI, tələbə tərəfdə siyahı/yükləmə, seed.
- **e)** Publish/unpublish (`CoursesController.cs:160,175`), kateqoriya, səviyyə, qiymət, Pro (`PragmaDbSeeder.cs:240-280` `EnsureCourseAsync` parametrləri) — var.
- **Həll planı:** (1) Instructor panelinə kurrikulum CRUD formaları (mövcud API-lər), (2) modul və dərs siyahısında HTML5 native drag-and-drop (`draggable`, `@dragstart/@drop`, yeni kitabxana yox) → `PUT .../reorder`; (3) dərs formunda mətn, video URL, müddət; (4) integration test `ReorderModules_Owner_PersistsOrder`, `ReorderModules_NonOwner_Forbidden`. Risk: böyük `index.html`-də yeni UI, i18n simmetriyası.

### F3 — Yazılma və giriş (✅, kiçik boşluqlar)
- **a)** Kataloq kartında tək düymə (`index.html:1046`) → `enrollOrOpenCourse` (`:9902`) → `POST /api/courses/{id}/enroll` (`CoursesController.cs:309`); alternativ `POST /api/enrollments` (`EnrollmentsController.cs:31`).
- **b)** `CourseAccessService.CanAccessLessonAsync` (`:73-96`): admin → icazə, `IsPreview` → icazə, kurs sahibi/kohort müəllimi → icazə, əks halda yazılma tələb olunur; `LessonService.cs:80-88` `Lesson.AccessDenied` (403). Test: `Stage11FixesIntegrationTests.cs:107` `PreviewLesson_IsAccessibleToGuestAndNonEnrolledUser_WhileNonPreviewIsBlocked`.
- **c)** Instructor əl ilə yazır: `index.html:11257` → `POST /api/enrollments/manage/add-student`. Çıxarma yalnız API (`EnrollmentsController.cs:85`), UI yoxdur. Tələbənin özü yazılmanı ləğv etməsi yoxdur.
- **d)** Pro kurs: `Enrollment.ProRequired` 403 (`index.html:~9905`), test `Batch1SecurityAndIntegrityTests.cs:142`. Tamamlanmış kursa qayıtmaq: dashboard "tamamlanmış" siyahısı (`index.html:5266`) — mümkündür.

### F4 — Quiz qurucusu (✅, kiçik boşluqlar)
- **a)** UI (Teacher → Quizlər, `showNewQuizModal`): sual mətni, bal, variantlar, ən azı bir düzgün cavab yoxlaması (`index.html:11820-11830`), keçid balı, vaxt limiti, cəhd limiti (`:11837-11839`). Sual növü: yalnız çoxseçimli (`Question.cs`-də tip sahəsi yoxdur; bir neçə düzgün variant mümkündür). Redaktə/silmə: API `PUT/DELETE /api/quizzes/{id}` (`QuizzesController.cs:97,112`), **portal UI yoxdur**.
- **b)** Dərsə təyin: `POST /api/lessons/{lessonId}/quiz` (`QuizzesController.cs:32`, policy `CanManageQuiz`), `Lesson.Quiz` əlaqəsi (`Lesson.cs:40`).
- **c)** Avtomatik qiymətləndirmə: `QuizService.cs:364` cəhd limiti, düzgün variantlarla müqayisə, `ScorePercentage`, `IsPassed`, `QuizAttempts.Add` (~:420-430); `QuizAttempt` cədvəli (`QuizAttempt.cs`); nəticə və sual-sual baxış UI `index.html:3392-3402`; `GET /api/quizzes/{id}/my-attempts` (`:156`).
- **Həll planı (kiçik):** Teacher quiz siyahısına "Redaktə/Sil" (mövcud API); Instructor panelinə də quiz qurucusuna keçid; unit test `SubmitQuiz_ScoresAndPersistsAttempt`.

### F5 — Tərəqqi (🟡, Kritik)
- **a)** API: `POST /api/lessons/{id}/toggle-complete` (`ProgressController.cs:40`) — canlı yoxlamada 200, `isCompleted` true/false dəyişir (geri qaytarılıb). **UI bunu çağırmır.** Portalda tamamlanma yalnız `simulateVideoProgress` (`index.html:10737`) ilə: YouTube `ENDED` hadisəsi (`initYouTubePlayer`) və ya yalnız `isDevelopment` olanda görünən "90% simulyasiya" düyməsi (`index.html:3260`). Nəticə: videosuz dərs (məs. "4. Bilik Yoxlama Sınağı") və video əlçatmaz dərslər istehsal rejimində tamamlana bilmir.
- **b)** Resume: `startOrResumeCourse` ilk tamamlanmamış dərsi açır (dərs səviyyəsi ✅). `GET /api/courses/{id}/resume` (`ProgressController.cs:50`) `lastPositionSeconds` qaytarır, lakin yalnız istifadə olunmayan `resumeCourse` (`index.html:10353-10372`) oxuyur; video `seekTo` yoxdur. `video-position` yalnız tamamlananda, 100-lük saxta müddətlə göndərilir (`:10740-10747`).
- **c)** Faiz: `Enrollment.ProgressPercentage` (`LearningProgressService.cs`), UI dashboard kartı `index.html:699-702`, Instructor `:2485`, Teacher `:1905`.
- **Həll planı:** pleyer alt panelinə "Dərsi tamamla / Tamamlanıb ✓" düyməsi → `POST toggle-complete`, sonra `loadEnrolledCourses()`; (opsional) 15 san-də bir real `video-position` + açılışda `seekTo(lastPositionSeconds)`; i18n 3 dil; test `ToggleComplete_Twice_RevertsAndRecalculatesProgress`. Risk: az; `simulateVideoProgress` ilə ikiqat XP verilməsini yoxlamaq.

### F6 — Qiymət jurnalı (🟡)
- **a)** Tələbə "Qiymətlərim" (`index.html:1109`, `isStudent`) yalnız kohort məlumatını göstərir (`/api/student/my-grades/cohorts`, `:8574`, `:12493`): Yekun bal, quiz ortalaması (`StudentGradeDtos.cs:15-18`), mini/final, davamiyyət. Hər quiz üzrə bal siyahısı və kurs tamamlanma faizi bu görünüşdə yoxdur; self-paced kurs yazılmaları burada görünmür.
- **b)** Müəllim: `GET /api/courses/{id}/gradebook` (`GradebookController.cs:32`, `StudentGradeSummaryDto`: `ProgressPercentage`, `QuizzesTaken`, `AverageQuizScore`), Excel `:42`; Teacher jurnalı `index.html:1905`; Admin MVC Excel.
- **Həll planı:** `GET /api/student/my-grades/courses` (yeni, `StudentGradeService`): hər yazılmış kurs üçün `ProgressPercentage` + hər quiz üçün ən yaxşı `ScorePercentage`/`IsPassed` (`QuizAttempts` üzərindən, `AsNoTracking` + `Select`); "Qiymətlərim"-ə "Kurslar" bölməsi; integration test. Risk: kohort Yekun bal məntiqinə toxunmamaq.

### F7 — Reytinq və rəy (❌, Kritik) — **YENİLƏMƏ: tamamlandı**
> Audit sonrası həyata keçirildi: `IReviewService`/`ReviewService` (yazılma yoxlaması: `Enrollment` və ya aktiv `CohortEnrollment`; bir kurs bir rəy, silinmiş rəy bərpa olunur), `UpsertReviewRequestValidator` (1–5, ≤1000), `ReviewsController` (5 endpoint), rəy yoxdursa orta `0.0` (`CourseService.cs:244,710`), portal kurs detal modalında ulduz formu, siyahı, "Daha çox", silmə təsdiqi, kataloq kartında orta reytinq, AZ/EN/RU, seed 4 rəy, testlər `ReviewServiceTests.cs` (10) və `ReviewsIntegrationTests.cs` (2). Mövcud unikal indeks `(StudentId, CourseId)` istifadə olunur — miqrasiya lazım olmadı. Aşağıdakı mətn ilkin audit vəziyyətidir.
- Var: `Review` entity (`StudentId, CourseId, Rating=5, Comment`), `CourseSummaryDto.AverageRating/ReviewCount` (`DTOs/Courses ...:27-28,55-56`), sıralama `CourseService.cs:161`, orta `:244`.
- Yoxdur: controller endpoint, servis metodu, validator, unikal indeks yoxlaması `(StudentId, CourseId)` (yoxla), portal UI (reytinq heç yerdə göstərilmir — `averageRating` portalda tapılmadı), moderasiya, seed, test. Canlı: kataloqda `averageRating=5, reviewCount=0`; kurs detalında `reviews` siyahısı yoxdur.
- **Həll planı:** `IReviewService` + `ReviewService` (yalnız `Enrollment` olan tələbə, bir kurs bir rəy, upsert/silmə), `CreateReviewValidator` (1–5, mətn ≤1000); `ReviewsController`: `GET /api/courses/{id}/reviews` (paged), `POST/PUT /api/courses/{id}/reviews/my`, `DELETE` (müəllif/Admin); lazım olarsa unikal indeks miqrasiyası; kurs detal modalına ulduzlar + rəy formu + siyahı, kartda orta reytinq; rəy yoxdursa 0/"Hələ rəy yoxdur"; seed 3–5 rəy; unit + integration testlər (yazılmamış → 403, dublikat → update). Risk: miqrasiya, `AverageRating` default dəyişikliyi kataloq sıralamasına təsir edir.

### F8 — Sertifikat (✅, F5-dən asılı)
- **a)** Self-paced: `GenerateCertificateAsync` (`CertificateService.cs:68`) — `IsCompleted` və ya `ProgressPercentage ≥ 99` (`:146`); tələbə modalda istəyəndə yaradılır (avtomatik fon prosesi yoxdur). Kohort: `ICertificateEligibilityPolicy` (`:95-121`, Diploma/Attendance/Pending), toplu `IssueCohortCertificatesAsync` (`:516`).
- **b)** PDF: `GET /api/courses/{id}/certificate/download` (`CertificatesController.cs:44`), `GET /api/certificates/{id}/download` (`:59`); UI `index.html:10903`, dashboard "Sertifikat" `openCertificateModal`.
- **c)** Doğrulama: `GET /api/certificates/verify/{code}` (`:75`), `verify.html` (etibarlı `:113`, ləğv `:189`), QR kod (QRCoder); verify linkləri `index.html:1273, 2450`. "Linki kopyala"/sosial paylaşma düyməsi yoxdur.
- **d)** Məzmun: ad, kurs, tarix, unikal kod, QR (QuestPDF generator; testlər `GamificationAndCertificateTests.cs:12,38,64`). Ləğv: `POST /api/certificates/{code}/revoke` (`:132`) + Admin MVC.
- **Həll planı (kiçik):** modalda "Doğrulama linkini kopyala" (`navigator.clipboard`) və LinkedIn paylaşma linki; F5 düzəlişi ilə 100% əlçatan olur.

### D1–D4
- **D1:** mətn + video eyni dərsdə olanda mətn göstərilmir (`index.html:3250` yalnız `!activeLesson.videoUrl` şablonundadır). Həll: pleyerin alt tablarına "Dərs mətni" tabı (S). Resurslar — F2(d).
- **D2:** `DeliveryMode` (SelfPaced/Cohort), kataloq kateqoriya filtri və axtarış/sıralama (`CoursesController.cs:33`, `CourseService.cs:161`).
- **D3 seed:** var — 3 kurs, modullar/dərslər, 4 quiz + suallar, 9 quiz cəhdi, 3 sertifikat, kohortlar, canlı dərslər, elanlar. Yoxdur — rəylər (0), `LessonProgress` (0, tərəqqi `Enrollment.ProgressPercentage` ilə 2 yerdə verilir), `LessonResource` (0). Video ID-lərinin 6/7-si əlçatmaz (əvvəlki oEmbed auditi).
- **D4 testlər (nümunə):** F1 `Stage12RegisterAndProfileIntegrationTests.cs:46,78`; F2 `Batch1SecurityIntegrationTests.cs:35`, `Stage11FixesIntegrationTests.cs:62` (reorder testi yoxdur); F3 `PhaseAIntegrationTests.cs:167`, `Stage11FixesIntegrationTests.cs:107`; F4 `Batch1SecurityAndIntegrityTests.cs:142` (auto-grading üçün birbaşa test zəif); F5 `LearningProgressAndExcelTests.cs:12` (yalnız validator); F6 `LearningProgressAndExcelTests.cs:152`, `PortalUiAndAttendanceTests.cs:647`; F7 — **yoxdur**; F8 `StageRequirementsTests.cs:494`, `GamificationAndCertificateTests.cs:12-64`.

## C) Demo yolu (yalnız işləyən hissələr)

| F | Ünvan | Hesab | Nə basılır | Nə görünməlidir |
|---|---|---|---|---|
| F1 | `/portal/register.html` | qonaq | Ad, e-poçt, parol → "Qeydiyyatdan keç" | Tələbə hesabı yaranır, tələbə paneli açılır |
| F1 | `/portal/index.html` | student@ / teacher@ / instructor@ | Ayrı brauzerlərdə daxil olun | Hər rol fərqli sidebar və panel görür (Mənim dərslərim / Müəllim kabineti / Instructor paneli) |
| F2 | `/portal/index.html` → Instructor paneli | instructor@ | "Yeni kurs" → formu doldur → yarat; "Modullar və Dərslər" | Yeni kurs siyahıda; kurrikulum sıra nömrələri ilə görünür |
| F2 | `localhost:5089/Courses` → Details | admin@ | Modul və dərs əlavə et (OrderIndex ilə) | Modul/dərs sıra ilə əlavə olunur |
| F3 | Kataloq | student@ (və ya yeni tələbə) | Pulsuz kursda "Qeydiyyatdan keç" | Kurs "Mənim dərslərim"ə düşür, dərslər açılır |
| F4 | Müəllim kabineti → Quizlər | teacher@ | "Yeni quiz" → dərs seç, sual, düzgün variant → saxla | Quiz siyahıda; tələbə dərsində "Test" tabında görünür |
| F4 | Pleyer → "Test & Sokratik İpucu" | student@ | Quizi həll et → göndər | Bal %, keçdi/kəsildi, sual-sual baxış |
| F5 | Pleyer | student@ | Video sonuna qədər (və ya Development-də "90% simulyasiya") | Dərs ✓, kart faizi artır; "Davam et" ilk tamamlanmamış dərsi açır |
| F6 | Müəllim kabineti → Jurnal | teacher@ | Kohort seç | Tələbələr, tərəqqi %, quiz ortalaması; Excel export |
| F8 | Dashboard → tamamlanmış kurs → "Sertifikat" | 100%-li tələbə | "PDF endir" | QR-lı PDF; `verify.html?code=...` "Etibarlıdır" |

F7 üçün demo yolu yoxdur.

## D) Prioritetli backlog

| # | Maddə | Ciddilik/Ölçü | Asılılıq | Risk |
|---|---|---|---|---|
| 1 | F5: pleyerdə "Dərsi tamamla" düyməsi (`toggle-complete`) | Kritik / S | — | Az; XP-nin iki dəfə verilməsini yoxla |
| 2 | F7: Review servis + endpoint + UI + seed + testlər; rəy yoxdursa orta 0 | Kritik / L | Miqrasiya (unikal indeks, yoxla) | Kataloq sıralaması dəyişir; yeni cədvəl indeksi |
| 3 | F2: portal kurrikulum CRUD (modul/dərs) Instructor üçün | Kritik / L | Mövcud API | Böyük `index.html`, i18n simmetriyası |
| 4 | F2: drag-and-drop sıralama (HTML5 native) → reorder API | Kritik / M | #3 | Sahiblik yoxlaması; reorder testi yoxdur |
| 5 | D3: seed video linkləri (6/7 əlçatmaz) — real ID lazımdır | Orta / S | İstifadəçidən linklər | Demo pleyeri fallback göstərir |
| 6 | F6: tələbə jurnalına kurs üzrə quiz balları + tamamlanma % | Orta / M | — | Kohort Yekun bal məntiqinə toxunmamaq |
| 7 | D1: mətn + video eyni dərsdə ("Dərs mətni" tabı) | Orta / S | — | Az |
| 8 | F1: Instructor qeydiyyatı (rol seçimi, ideal halda admin təsdiqi) | Orta / M | Təhlükəsizlik qərarı | Mövcud "yalnız Student" testlərini dəyişdirmək |
| 9 | D1/F2: yüklənə bilən resurslar (upload + siyahı + yükləmə) | Orta / L | Fayl saxlama, validasiya | Fayl təhlükəsizliyi (ölçü/tip) |
| 10 | F4: quiz redaktə/silmə UI; Instructor üçün qurucu | Kiçik / M | — | Cəhdi olan quizi redaktə qaydası |
| 11 | F5: video saniyəsini saxla və bərpa et | Kiçik / M | #1 | Tez-tez PUT sorğuları |
| 12 | F8/F3: "Linki kopyala/paylaş"; tələbə özü yazılmanı ləğv | Kiçik / S | — | Az |

Əlavə (kod deyil): lokal bazada AI kursu `Draft` statusundadır — yazılmış tələbə onu aça bilmir (Admin paneldən dərc edin).

## E) Əmin olmadıqlarım / yoxlaya bilmədiklərim
- `Review` üçün `(StudentId, CourseId)` unikal indeksi bazada varmı — `AppDbContext`-də yoxlanmadı (yoxla).
- Instructor rolunun quiz qurucusuna (`CanManageQuiz` policy) çıxışı və portalda giriş nöqtəsi — policy rolları dəqiqləşdirilmədi (yoxla).
- Sertifikat PDF-də sahələrin dəqiq siyahısı (ad, kurs, tarix, kod) — kod səviyyəsində QR və testlərlə təsdiqləndi, PDF vizual açılmadı (yoxla).
- `toggle-complete` ilə tamamlanma `Enrollment.ProgressPercentage`-ı yenidən hesablayırmı — canlı cavab yalnız `isCompleted` göstərdi (yoxla).
- `simulateVideoProgress` (Development) və real istehsal (`isDevelopment=false`) davranışı — Production rejimində işə salınmadı.
- Canlı yoxlamalar: (1) `role=Instructor` qeydiyyatı → 400; (2) `toggle-complete` videosuz dərsdə → 200 (iki dəfə çağırılıb geri qaytarıldı); (3) kataloqda `averageRating=5, reviewCount=0`, kurs detalında `reviews` siyahısı yoxdur.
