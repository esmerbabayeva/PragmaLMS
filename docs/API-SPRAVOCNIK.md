# Pragma LMS — API Soraqçası (API Reference)

## Ümumi Məlumat
- **Autentifikasiya:** `Authorization: Bearer <accessToken>` (JWT Bearer). Refresh token rotation `/api/v1/auth/refresh` (və ya `/api/auth/refresh`) üzərindən `HttpOnly` cookie / body vasitəsilə işləyir.
- **Xəta Formatı:** Bütün 4xx/5xx xətalar RFC 7807 `ProblemDetails` (`status`, `title`, `detail`, `instance`, `traceId`) formatında qaytarılır.
- **İnteraktiv Sənəd:** Development mühitində `/scalar/v1` (Scalar OpenAPI).

---

## AccountController (`/api/v{version}/account`, `/api/account`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `me` | `[Authorize]` | Cari istifadəçinin profilini gətirir |
| PUT | `profile` | `[Authorize]` | Profil məlumatlarını yeniləyir |
| PUT | `email` | `[Authorize]` | E-poçt dəyişikliyi prosesini başladır |
| POST | `email/resend` | `[Authorize]` | E-poçt təsdiq kodunu yenidən göndərir |
| DELETE/POST | `email/pending` · `email/cancel` | `[Authorize]` | Gözləyən e-poçt dəyişikliyini ləğv edir |
| GET/POST | `confirm-email` | `[AllowAnonymous]` | E-poçt dəyişikliyini təsdiqləyir |
| PUT | `password` | `[Authorize]` | Şifrəni yeniləyir |
| GET | `preferences` | `[Authorize]` | Tema, dil və məxfilik ayarlarını gətirir |
| PUT | `preferences` | `[Authorize]` | Tema, dil və məxfilik ayarlarını yeniləyir |
| POST | `logout-all` | `[Authorize]` | Bütün cihazlardan çıxış edir |
| POST | `logout-other-devices` | `[Authorize]` | Digər cihazların sessiyasını bağlayır |
| GET | `users/{id}/public-profile` | `[AllowAnonymous]` | İstifadəçinin ictimai profilini gətirir |
| POST/DELETE | `avatar` | `[Authorize]` | Profil şəklini yükləyir / silir |

## AdminController (`/api/admin`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `users` | `CanManageUsers` (Admin) | İstifadəçilərin səhifələnmiş siyahısını gətirir |
| GET | `users/{id}` | `CanManageUsers` (Admin) | İstifadəçi detallarını gətirir |
| POST | `users/staff` | `CanManageUsers` (Admin) | Heyət (Müəllim/Instructor) yaradır |
| POST | `users/{id}/grant-pro` · `revoke-pro` | `CanManageUsers` (Admin) | İstifadəçiyə Pro abunəlik verir / ləğv edir |
| POST | `users/{id}/approve-instructor` | `CanManageUsers` (Admin) | Qeydiyyatla gələn müəllimi təsdiqləyir (AuditLog: InstructorApproved); təsdiq gözləməyən → 409 |
| POST/PUT/DELETE | `users` · `users/{id}` | `CanManageUsers` (Admin) | İstifadəçi yaradır / yeniləyir / silir |
| POST | `users/{id}/toggle-lock` | `CanManageUsers` (Admin) | İstifadəçi hesabını bloklayır / açır |
| POST | `users/{id}/reset-password` | `CanManageUsers` (Admin) | İstifadəçi şifrəsini sıfırlayır |
| PUT | `users/{id}/roles` | `CanManageRoles` (Admin) | İstifadəçi rollarını təyin edir |
| POST | `grades/adjust` | `CanAdjustGrades` (Admin) | Qiymət üzərində admin düzəlişi edir |
| GET | `statistics` · `statistics/export-excel` | `CanViewSystemStatistics` | Sistem statistikasını gətirir / Excel ixrac edir |
| GET | `audit-logs` | `CanViewAuditLogs` | Audit jurnalı qeydlərini gətirir |

## AiMentorController (`/api`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| POST | `ai/ask` | `[Authorize]` | Qlobal AI mentora sual göndərir |
| POST | `lessons/{id}/ai-ask` | `[Authorize]` | Dərs kontekstli AI mentora sual göndərir |
| GET | `quizzes/{quizId}/questions/{questionId}/hint` | `[Authorize]` | Quiz sualı üçün AI ipucu gətirir |

## AnnouncementsController (`/api/v1/announcements`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `` | `[Authorize]` | Elanların siyahısını (`cohortId` filtri ilə) gətirir |
| POST | `` | `Admin,Teacher,Instructor` | Yeni qlobal və ya kohort elanı yaradır |
| DELETE | `{id}` | `Admin,Teacher,Instructor` `(yoxla)` | Elanı silir |

## AuthController (`/api/v{version}/auth`, `/api/auth`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| POST | `register` | Anonim | Qeydiyyat: `role` = Student (defolt) və ya Instructor (admin təsdiqinə qədər kurs yarada bilmir); Teacher/Admin → 400 |
| POST | `login` | Anonim | E-poçt və şifrə ilə JWT + refresh token alır |
| POST | `google` · `google-login` | Anonim | Google Sign-In ID tokeni ilə daxil olur |
| POST | `passwordless/request` · `verify` | Anonim | E-poçtla şifrəsiz giriş kodu göndərir / doğrulayır |
| POST | `refresh` | Anonim | Refresh token ilə yeni access token alır |
| POST | `logout` | Anonim | Refresh tokeni ləğv edib çıxış edir |
| POST | `logout-all` | `[Authorize]` | Bütün aktiv refresh tokenləri bağlayır |
| GET | `me` | `[Authorize]` | Cari autentifikasiya olunmuş istifadəçini qaytarır |

## CategoriesController (`/api/categories`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `` · `{id}` | Anonim `(yoxla)` | Kateqoriya siyahısını / detalını (`lang` ilə) gətirir |
| POST | `` | `CanManageCourses` | Yeni kateqoriya yaradır |
| PUT/DELETE | `{id}` | `RequireAdmin` | Kateqoriyanı yeniləyir / silir |

## CertificatesController (`/api`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET/POST | `courses/{courseId}/certificate` | `RequireStudent` | Self-paced kurs sertifikatını yaradır / gətirir |
| GET | `courses/{courseId}/certificate/download` | `RequireStudent` | Kurs sertifikatını PDF olaraq endirir |
| GET | `certificates/{certificateId}/download` | `[Authorize]` | ID üzrə sertifikat PDF-ni endirir |
| GET | `certificates/verify/{code}` | `[AllowAnonymous]` | Sertifikatı unikal kodla ictimai doğrulayır |
| GET | `certificates/cohorts/{cohortId}/eligibility` | `CanManageCohorts` | Kohort tələbələrinin sertifikat uyğunluğunu gətirir |
| POST | `certificates/cohorts/{cohortId}/issue` | `CanManageCohorts` | Kohort üzrə sertifikatları toplu verir |
| GET | `certificates` | `RequireAdmin` | Bütün sertifikatların admin siyahısını gətirir |
| POST | `certificates/{code}/revoke` | `RequireAdmin` | Sertifikatı səbəb göstərərək ləğv edir |

## CohortsController (`/api/cohorts`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| POST/PUT/DELETE | `` · `{id}` | `CanManageCohorts` | Kohort yaradır / yeniləyir / silir |
| GET | `` · `{id}` | `[Authorize]` | Kohort siyahısını / detalını gətirir |
| POST/DELETE | `{id}/schedules` · `schedules/{scheduleId}` | `CanManageCohorts` | Kohort dərs cədvəli əlavə edir / silir |
| POST/DELETE | `{id}/students` · `students/{studentId}` | `CanManageCohorts` | Tələbəni kohorta əlavə edir / çıxarır |
| POST | `{id}/students/{studentId}/reinstate` | `CanManageCohorts` | `Dropped` tələbəni kohorta bərpa edir |
| GET | `{id}/students` | `[Authorize]` | Kohort tələbələrini gətirir |
| POST | `{id}/finish` | `CanManageCohorts` | Kohortu `Finished` statusuna keçirir |
| POST | `{id}/attendance` | `CanGradeStudents` | Toplu davamiyyət yazır |
| GET | `{id}/attendance` · `attendance/summary` · `attendance/students/{studentId}` | `[Authorize]` | Davamiyyət vərəqlərini və xülasəsini gətirir |
| POST | `{id}/grades` · `grades/bulk` | `CanGradeStudents` | Mini layihə / Final balı tək və ya toplu yazır |
| GET | `{id}/grades` · `grades/students/{studentId}` | `[Authorize]` | Kohort / tələbə qiymət xülasəsini gətirir |
| POST | `{id}/finalize` | `CanManageCohorts` | Kohort yekun qiymətlərini rəsmiləşdirir |
| GET/POST/PUT/DELETE | `{id}/students/{studentId}/notes` · `{id}/notes/{noteId}` | `CanGradeStudents` | Müəllim qeydlərini idarə edir |
| GET | `{id}/export-excel` | `CanViewResults` | Kohort jurnalını Excel (`.xlsx`) kimi ixrac edir |
| PUT | `{id}/final-deadline` | `Admin,Teacher,Instructor` | Final layihə son tarixini təyin edir |
| PUT/GET | `{id}/final-submission` | `Student` | Tələbə final layihəsini göndərir / görür |
| GET | `{id}/final-submissions` | `Admin,Teacher,Instructor` | Bütün final layihə təqdimatlarını gətirir |

## CoursesController (`/api/courses`), ModulesController (`/api/modules`), LessonsController (`/api/lessons`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `api/courses` · `{id}` · `by-slug/{slug}` | Anonim `(yoxla)` | Kurs kataloqunu və kurs detalını (`lang` ilə) gətirir |
| POST/PUT/DELETE | `api/courses` · `publish` · `unpublish` | `CanManageCourses` | Kurs yaradır, redaktə/silir, dərc edir / qaralamaya salır |
| POST/PUT/DELETE | `api/courses/{id}/modules...` · `api/modules...` | `CanManageCourses` | Modul və dərs CRUD + sıralama (`reorder`) |
| GET | `api/lessons/{id}` | Anonim / `[Authorize]` `(yoxla)` | Dərs detalını gətirir |
| POST/PUT/DELETE | `api/modules/{moduleId}/lessons` · `api/lessons/{id}` | `CanManageCourses` | Dərs yaradır / yeniləyir / silir |
| GET/POST | `api/courses/{id}/enrollment-status` · `enroll` | `[Authorize]` / `CanViewOwnCourses` | Kurs qeydiyyat statusunu yoxlayır / yazılır |

## EnrollmentsController (`/api/enrollments`), ProgressController (`/api`), NotesController (`/api`), LessonQaController (`/api`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| POST/GET | `api/enrollments` · `my-courses` · `check` | `[Authorize]` / `CanViewOwnCourses` | Kursa yazılma, öz kursları və qeydiyyat yoxlanışı |
| POST | `api/enrollments/manage/add-student` · `remove-student` | `CanManageEnrollments` | Tələbəni kursa əlavə edir / çıxarır |
| PUT/POST/GET | `api/lessons/{id}/video-position` · `toggle-complete` · `courses/{id}/resume` · `progress` | `CanTrackProgress` | Video mövqeyi, tamamlama və kurs irəliləyişi |
| POST/GET/DELETE | `api/lessons/{id}/notes` · `api/notes/{id}` | `[Authorize]` | Tələbə dərs qeydlərini idarə edir |
| GET/POST/PUT | `api/v1/lessons/{lessonId}/questions` · `questions/{questionId}/answers` · `resolve` | `[Authorize]` | Dərs üzrə Q&A sual-cavab və həll statusu |

## GamificationController (`/api/gamification`), NotificationsController (`/api/v1/notifications`), SubscriptionController (`/api/subscription`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `api/gamification/my-stats` | `RequireStudent` | Tələbənin XP, streak və nişan statistikası |
| GET | `api/gamification/leaderboard` | `[AllowAnonymous]` | Açıq profilli liderlər cədvəlini gətirir |
| GET/POST | `api/v1/notifications` · `unread-count` · `{id}/read` · `read-all` | `[Authorize]` | Bildirişləri gətirir və oxunmuş kimi işarələyir |
| GET/POST | `api/subscription/status` · `upgrade` · `cancel` | `[Authorize]` | Pro abunəlik statusu, yeniləmə və ləğv |

## GroupsController (`/api/groups`), LiveSessionsController (`/api/live-sessions`), LiveSessionController (`/api`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `api/groups/my` | `[Authorize]` | İstifadəçinin roluna uyğun qrup kartlarını gətirir |
| GET | `api/groups/{cohortId}` | `[Authorize]` | Qrup detalı, iştirakçılar, canlı vəziyyət və dərslər |
| GET | `api/live-sessions/my` · `cohort/{cohortId}` · `{id}` | `[Authorize]` | Tələbənin aktiv / kohortun canlı dərslərini gətirir |
| POST/PUT/DELETE | `api/live-sessions` · `{id}` · `{id}/cancel` | `Admin,Teacher,Instructor` | Planlı canlı dərs yaradır / yeniləyir / ləğv edir / silir |
| POST | `api/live-sessions/groups/{cohortId}/start-now` | `Admin,Teacher,Instructor` | Qrup üçün ani canlı dərs başladır (idempotent) |
| POST | `api/live-sessions/{id}/start` · `heartbeat` · `end` | `Admin,Teacher,Instructor` | Planlı dərsi başladır / heartbeat yeniləyir / bitirir |
| GET | `api/live-sessions/groups/{cohortId}/live-status` | `[Authorize]` | Qrupun cari canlı vəziyyətini yoxlayır |
| POST/GET | `api/live-sessions/{id}/join` · `sync-recording` · `recording` | `[Authorize]` / Staff | Dərsə qoşulur (token), qeydi sinxronlaşdırır / izləyir |
| GET | `api/lessons/{id}/live-session` | `[Authorize]` | Köhnə dərs əsaslı Jitsi otaq linkini qaytarır |

## ReviewsController (`/api/courses/{courseId}/reviews`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `api/courses/{courseId}/reviews?page&pageSize` | `[AllowAnonymous]` | Kurs rəyləri, ən yenidən (PagedResult, pageSize ≤ 100) |
| GET | `api/courses/{courseId}/reviews/summary` | `[AllowAnonymous]` | Orta reytinq, say, 1–5 paylanması, `canReview`, `myReview` |
| PUT | `api/courses/{courseId}/reviews/my` | `[Authorize]` (yalnız yazılmış tələbə) | Rəy yaradır/yeniləyir (1–5 ulduz, mətn ≤ 1000), bir kurs bir rəy |
| DELETE | `api/courses/{courseId}/reviews/my` | `[Authorize]` | Öz rəyini silir (soft delete) |
| DELETE | `api/courses/{courseId}/reviews/{reviewId}` | `Admin` | Moderasiya: rəyi silir |

## QuizzesController (`/api/quizzes`), QuizTemplatesController (`/api/quiz-templates`), QuizAssignmentsController (`/api/quiz-assignments`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| POST/GET/PUT/DELETE | `api/lessons/{lessonId}/quiz` · `api/quizzes/{id}` | `CanManageQuiz` / `CanTakeQuiz` | Quiz CRUD, quiz açma, göndərmə (`submit`) və cəhdlər |
> **Ardıcıl irəliləmə (quiz kilidi):** quizi olan dərsdən sonrakı dərslər tələbə quizi keçid balı ilə (seed: 60%) keçənə qədər kilidlidir — `GET api/lessons/{id}`, `video-position`, `toggle-complete`, quiz açma/göndərmə `403 Lesson.Locked` qaytarır; quiz dərsini `toggle-complete` ilə tamamlamaq `409 Lesson.QuizRequired`, quiz keçiləndə dərs avtomatik tamamlanır. `MaxAttempts = 0` limitsiz cəhd deməkdir. `GET courses/{id}/progress` cavabına `lockedLessonIds`, `unlockHint`, `allQuizzesPassed` əlavə olunub; self-paced sertifikat bütün quizlər keçilmədən verilmir (`Certificate.QuizzesRequired`). Qayda yalnız Student roluna tətbiq olunur.
| POST/GET/PUT/DELETE | `api/quiz-templates` · `{id}` | `CanManageQuiz` | Quiz şablonlarının idarə olunması |
| POST/GET/PUT/DELETE | `api/quiz-assignments` · `my-assigned` · `{id}/take` · `submit` | `CanManageQuiz` / `CanTakeQuiz` | Kohortlara quiz təyinatı və tələbənin imtahan verməsi |

## GradebookController (`/api/courses/{id}/gradebook`), StudentGradesController (`/api/student/my-grades`), TeacherController (`/api/teacher`)
| Metod | Route | İcazə | Təyinat |
| :--- | :--- | :--- | :--- |
| GET | `api/courses/{id}/gradebook` · `export-excel` | `CanViewResults` | Kurs üzrə qiymət cədvəli və Excel ixracı |
| GET | `api/student/my-grades/cohorts` · `cohorts/{cohortId}` | `CanViewOwnGrades` | Tələbənin öz kohortları və yekun bal detalları |
| GET | `api/student/my-grades/courses` | `CanViewOwnGrades` | Qiymət jurnalı: hər kurs üzrə tamamlanma faizi və hər quiz üzrə ən yaxşı nəticə, cəhd sayı, status |
| GET/POST | `api/teacher/groups` · `students` · `grades` · `quizzes` · `gradebook` · `export-excel` | `CanViewGroups` / `CanGradeStudents` / `CanViewResults` | Müəllimin qrup idarəetməsi, qiymət və Excel ixracı |
