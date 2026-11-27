# Pragma LMS — Tam API Endpoint Auditi (OpenAPI v1 / Scalar)

Bu sənəd sistemdəki bütün HTTP endpoint-lərini, marşrutları, metodları, icazə siyasətlərini və cavab kodlarını rəsmi OpenAPI v1 sənədləşməsi (docs/openapi-v1.json) əsasında əks etdirir.

## 📊 Ümumi Statistika
- **Unikal Marşrut (Path) Sayı:** 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1 1
- **Ümumi HTTP Əməliyyat (Endpoint) Sayı:** 188
- **OpenAPI Spesifikasiyası:** 3.0.1
- **İnteraktiv Sənədləşmə:** Scalar (/scalar/v1)

### Modullar üzrə Əməliyyat Sayı
| Modul / Tag | Endpoint Sayı |
| :--- | :--- |
| **Admin** | 11 |
| **AiMentor** | 3 |
| **Announcements** | 3 |
| **Auth** | 20 |
| **Categories** | 5 |
| **Certificates** | 9 |
| **Cohorts** | 30 |
| **Courses** | 17 |
| **Enrollments** | 6 |
| **Gamification** | 2 |
| **Gradebook** | 2 |
| **LessonQa** | 8 |
| **Lessons** | 4 |
| **LiveSession** | 1 |
| **LiveSessions** | 8 |
| **Modules** | 4 |
| **Notes** | 3 |
| **Notifications** | 4 |
| **Pragma.API** | 10 |
| **Progress** | 4 |
| **QuizAssignments** | 8 |
| **QuizTemplates** | 5 |
| **Quizzes** | 10 |
| **StudentGrades** | 2 |
| **Subscription** | 3 |
| **Teacher** | 6 |

---

## 📋 Bütün Endpoint-lərin Siyahısı
| # | Modul / Controller | Metod | Marşrut (Route) | Təsvir (Summary) | Təhlükəsizlik (Auth) | HTTP Status Kodları |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| 1 | Admin | `GET` | `/api/admin/audit-logs` | - | Bearer JWT | 200, 401, 403 |
| 2 | Admin | `POST` | `/api/admin/grades/adjust` | - | Bearer JWT | 200, 401, 403 |
| 3 | Admin | `GET` | `/api/admin/statistics` | - | Bearer JWT | 200, 401, 403 |
| 4 | Admin | `GET` | `/api/admin/statistics/export-excel` | - | Bearer JWT | 200, 401, 403 |
| 5 | Admin | `GET` | `/api/admin/users` | - | Bearer JWT | 200, 401, 403 |
| 6 | Admin | `POST` | `/api/admin/users` | - | Bearer JWT | 200, 401, 403 |
| 7 | Admin | `DELETE` | `/api/admin/users/{id}` | - | Bearer JWT | 200, 401, 403 |
| 8 | Admin | `PUT` | `/api/admin/users/{id}` | - | Bearer JWT | 200, 401, 403 |
| 9 | Admin | `POST` | `/api/admin/users/{id}/reset-password` | - | Bearer JWT | 200, 401, 403 |
| 10 | Admin | `PUT` | `/api/admin/users/{id}/roles` | - | Bearer JWT | 200, 401, 403 |
| 11 | Admin | `POST` | `/api/admin/users/{id}/toggle-lock` | - | Bearer JWT | 200, 401, 403 |
| 12 | AiMentor | `POST` | `/api/ai/ask` | - | Bearer JWT | 200, 401, 403 |
| 13 | AiMentor | `POST` | `/api/lessons/{id}/ai-ask` | - | Bearer JWT | 200, 401, 403 |
| 14 | AiMentor | `GET` | `/api/quizzes/{quizId}/questions/{questionId}/hint` | - | Bearer JWT | 200, 401, 403 |
| 15 | Announcements | `GET` | `/api/v1/announcements` | - | Bearer JWT | 200, 401, 403 |
| 16 | Announcements | `POST` | `/api/v1/announcements` | - | Bearer JWT | 200, 400, 403, 401 |
| 17 | Announcements | `DELETE` | `/api/v1/announcements/{id}` | - | Bearer JWT | 200, 403, 404, 401 |
| 18 | Auth | `POST` | `/api/auth/google` | - | Anonymous / None | 200 |
| 19 | Auth | `POST` | `/api/auth/google-login` | - | Anonymous / None | 200 |
| 20 | Auth | `POST` | `/api/auth/login` | - | Anonymous / None | 200 |
| 21 | Auth | `POST` | `/api/auth/logout` | - | Anonymous / None | 200 |
| 22 | Auth | `POST` | `/api/auth/logout-all` | - | Bearer JWT | 200, 401, 403 |
| 23 | Auth | `GET` | `/api/auth/me` | - | Bearer JWT | 200, 401, 403 |
| 24 | Auth | `POST` | `/api/auth/passwordless/request` | - | Anonymous / None | 200 |
| 25 | Auth | `POST` | `/api/auth/passwordless/verify` | - | Anonymous / None | 200 |
| 26 | Auth | `POST` | `/api/auth/refresh` | - | Anonymous / None | 200 |
| 27 | Auth | `POST` | `/api/auth/register` | - | Anonymous / None | 200 |
| 28 | Auth | `POST` | `/api/v1/auth/google` | - | Anonymous / None | 200 |
| 29 | Auth | `POST` | `/api/v1/auth/google-login` | - | Anonymous / None | 200 |
| 30 | Auth | `POST` | `/api/v1/auth/login` | - | Anonymous / None | 200 |
| 31 | Auth | `POST` | `/api/v1/auth/logout` | - | Anonymous / None | 200 |
| 32 | Auth | `POST` | `/api/v1/auth/logout-all` | - | Bearer JWT | 200, 401, 403 |
| 33 | Auth | `GET` | `/api/v1/auth/me` | - | Bearer JWT | 200, 401, 403 |
| 34 | Auth | `POST` | `/api/v1/auth/passwordless/request` | - | Anonymous / None | 200 |
| 35 | Auth | `POST` | `/api/v1/auth/passwordless/verify` | - | Anonymous / None | 200 |
| 36 | Auth | `POST` | `/api/v1/auth/refresh` | - | Anonymous / None | 200 |
| 37 | Auth | `POST` | `/api/v1/auth/register` | - | Anonymous / None | 200 |
| 38 | Categories | `GET` | `/api/categories` | - | Anonymous / None | 200 |
| 39 | Categories | `POST` | `/api/categories` | - | Bearer JWT | 200, 401, 403 |
| 40 | Categories | `DELETE` | `/api/categories/{id}` | - | Bearer JWT | 200, 401, 403 |
| 41 | Categories | `GET` | `/api/categories/{id}` | - | Anonymous / None | 200 |
| 42 | Categories | `PUT` | `/api/categories/{id}` | - | Bearer JWT | 200, 401, 403 |
| 43 | Certificates | `GET` | `/api/certificates` | - | Bearer JWT | 200, 401, 403 |
| 44 | Certificates | `GET` | `/api/certificates/{certificateId}/download` | - | Bearer JWT | 200, 401, 403 |
| 45 | Certificates | `POST` | `/api/certificates/{code}/revoke` | - | Bearer JWT | 200, 401, 403 |
| 46 | Certificates | `GET` | `/api/certificates/cohorts/{cohortId}/eligibility` | - | Bearer JWT | 200, 401, 403 |
| 47 | Certificates | `POST` | `/api/certificates/cohorts/{cohortId}/issue` | - | Bearer JWT | 200, 401, 403 |
| 48 | Certificates | `GET` | `/api/certificates/verify/{code}` | - | Anonymous / None | 200 |
| 49 | Certificates | `GET` | `/api/courses/{courseId}/certificate` | - | Bearer JWT | 200, 401, 403 |
| 50 | Certificates | `POST` | `/api/courses/{courseId}/certificate` | - | Bearer JWT | 200, 401, 403 |
| 51 | Certificates | `GET` | `/api/courses/{courseId}/certificate/download` | - | Bearer JWT | 200, 401, 403 |
| 52 | Cohorts | `GET` | `/api/cohorts` | - | Bearer JWT | 200, 401, 403 |
| 53 | Cohorts | `POST` | `/api/cohorts` | - | Bearer JWT | 200, 401, 403 |
| 54 | Cohorts | `DELETE` | `/api/cohorts/{id}` | - | Bearer JWT | 200, 401, 403 |
| 55 | Cohorts | `GET` | `/api/cohorts/{id}` | - | Bearer JWT | 200, 401, 403 |
| 56 | Cohorts | `PUT` | `/api/cohorts/{id}` | - | Bearer JWT | 200, 401, 403 |
| 57 | Cohorts | `GET` | `/api/cohorts/{id}/attendance` | - | Bearer JWT | 200, 401, 403 |
| 58 | Cohorts | `POST` | `/api/cohorts/{id}/attendance` | - | Bearer JWT | 200, 401, 403 |
| 59 | Cohorts | `GET` | `/api/cohorts/{id}/attendance/students/{studentId}` | - | Bearer JWT | 200, 401, 403 |
| 60 | Cohorts | `GET` | `/api/cohorts/{id}/attendance/summary` | - | Bearer JWT | 200, 401, 403 |
| 61 | Cohorts | `GET` | `/api/cohorts/{id}/export-excel` | - | Bearer JWT | 200, 401, 403 |
| 62 | Cohorts | `PUT` | `/api/cohorts/{id}/final-deadline` | - | Bearer JWT | 200, 401, 403 |
| 63 | Cohorts | `POST` | `/api/cohorts/{id}/finalize` | - | Bearer JWT | 200, 401, 403 |
| 64 | Cohorts | `GET` | `/api/cohorts/{id}/final-submission` | - | Bearer JWT | 200, 401, 403 |
| 65 | Cohorts | `PUT` | `/api/cohorts/{id}/final-submission` | - | Bearer JWT | 200, 401, 403 |
| 66 | Cohorts | `GET` | `/api/cohorts/{id}/final-submissions` | - | Bearer JWT | 200, 401, 403 |
| 67 | Cohorts | `POST` | `/api/cohorts/{id}/finish` | - | Bearer JWT | 200, 401, 403 |
| 68 | Cohorts | `GET` | `/api/cohorts/{id}/grades` | - | Bearer JWT | 200, 401, 403 |
| 69 | Cohorts | `POST` | `/api/cohorts/{id}/grades` | - | Bearer JWT | 200, 401, 403 |
| 70 | Cohorts | `POST` | `/api/cohorts/{id}/grades/bulk` | - | Bearer JWT | 200, 401, 403 |
| 71 | Cohorts | `GET` | `/api/cohorts/{id}/grades/students/{studentId}` | - | Bearer JWT | 200, 401, 403 |
| 72 | Cohorts | `DELETE` | `/api/cohorts/{id}/notes/{noteId}` | - | Bearer JWT | 200, 401, 403 |
| 73 | Cohorts | `PUT` | `/api/cohorts/{id}/notes/{noteId}` | - | Bearer JWT | 200, 401, 403 |
| 74 | Cohorts | `POST` | `/api/cohorts/{id}/schedules` | - | Bearer JWT | 200, 401, 403 |
| 75 | Cohorts | `DELETE` | `/api/cohorts/{id}/schedules/{scheduleId}` | - | Bearer JWT | 200, 401, 403 |
| 76 | Cohorts | `GET` | `/api/cohorts/{id}/students` | - | Bearer JWT | 200, 401, 403 |
| 77 | Cohorts | `POST` | `/api/cohorts/{id}/students` | - | Bearer JWT | 200, 401, 403 |
| 78 | Cohorts | `DELETE` | `/api/cohorts/{id}/students/{studentId}` | - | Bearer JWT | 200, 401, 403 |
| 79 | Cohorts | `GET` | `/api/cohorts/{id}/students/{studentId}/notes` | - | Bearer JWT | 200, 401, 403 |
| 80 | Cohorts | `POST` | `/api/cohorts/{id}/students/{studentId}/notes` | - | Bearer JWT | 200, 401, 403 |
| 81 | Cohorts | `POST` | `/api/cohorts/{id}/students/{studentId}/reinstate` | - | Bearer JWT | 200, 401, 403 |
| 82 | Courses | `GET` | `/api/courses` | - | Anonymous / None | 200 |
| 83 | Courses | `POST` | `/api/courses` | - | Bearer JWT | 200, 401, 403 |
| 84 | Courses | `DELETE` | `/api/courses/{id}` | - | Bearer JWT | 200, 401, 403 |
| 85 | Courses | `GET` | `/api/courses/{id}` | - | Anonymous / None | 200 |
| 86 | Courses | `PUT` | `/api/courses/{id}` | - | Bearer JWT | 200, 401, 403 |
| 87 | Courses | `POST` | `/api/courses/{id}/enroll` | - | Bearer JWT | 200, 401, 403 |
| 88 | Courses | `GET` | `/api/courses/{id}/enrollment-status` | - | Bearer JWT | 200, 401, 403 |
| 89 | Courses | `POST` | `/api/courses/{id}/modules` | - | Bearer JWT | 200, 401, 403 |
| 90 | Courses | `DELETE` | `/api/courses/{id}/modules/{moduleId}` | - | Bearer JWT | 200, 401, 403 |
| 91 | Courses | `PUT` | `/api/courses/{id}/modules/{moduleId}` | - | Bearer JWT | 200, 401, 403 |
| 92 | Courses | `POST` | `/api/courses/{id}/modules/{moduleId}/lessons` | - | Bearer JWT | 200, 401, 403 |
| 93 | Courses | `DELETE` | `/api/courses/{id}/modules/{moduleId}/lessons/{lessonId}` | - | Bearer JWT | 200, 401, 403 |
| 94 | Courses | `PUT` | `/api/courses/{id}/modules/{moduleId}/lessons/{lessonId}` | - | Bearer JWT | 200, 401, 403 |
| 95 | Courses | `PUT` | `/api/courses/{id}/modules/reorder` | - | Bearer JWT | 200, 401, 403 |
| 96 | Courses | `PUT` | `/api/courses/{id}/publish` | - | Bearer JWT | 200, 401, 403 |
| 97 | Courses | `PUT` | `/api/courses/{id}/unpublish` | - | Bearer JWT | 200, 401, 403 |
| 98 | Courses | `GET` | `/api/courses/by-slug/{slug}` | - | Anonymous / None | 200 |
| 99 | Enrollments | `GET` | `/api/courses/my-courses` | - | Bearer JWT | 200, 401, 403 |
| 100 | Enrollments | `POST` | `/api/enrollments` | - | Bearer JWT | 200, 401, 403 |
| 101 | Enrollments | `GET` | `/api/enrollments/check` | - | Bearer JWT | 200, 401, 403 |
| 102 | Enrollments | `POST` | `/api/enrollments/manage/add-student` | - | Bearer JWT | 200, 401, 403 |
| 103 | Enrollments | `POST` | `/api/enrollments/manage/remove-student` | - | Bearer JWT | 200, 401, 403 |
| 104 | Enrollments | `GET` | `/api/enrollments/my-courses` | - | Bearer JWT | 200, 401, 403 |
| 105 | Gamification | `GET` | `/api/gamification/leaderboard` | - | Anonymous / None | 200 |
| 106 | Gamification | `GET` | `/api/gamification/my-stats` | - | Bearer JWT | 200, 401, 403 |
| 107 | Gradebook | `GET` | `/api/courses/{id}/gradebook` | - | Bearer JWT | 200, 401, 403 |
| 108 | Gradebook | `GET` | `/api/courses/{id}/gradebook/export-excel` | - | Bearer JWT | 200, 401, 403 |
| 109 | LessonQa | `GET` | `/api/lessons/{lessonId}/questions` | - | Bearer JWT | 200, 403, 404, 401 |
| 110 | LessonQa | `POST` | `/api/lessons/{lessonId}/questions` | - | Bearer JWT | 200, 400, 403, 404, 401 |
| 111 | LessonQa | `POST` | `/api/questions/{questionId}/answers` | - | Bearer JWT | 200, 400, 403, 404, 401 |
| 112 | LessonQa | `PUT` | `/api/questions/{questionId}/resolve` | - | Bearer JWT | 200, 403, 404, 401 |
| 113 | LessonQa | `GET` | `/api/v1/lessons/{lessonId}/questions` | - | Bearer JWT | 200, 403, 404, 401 |
| 114 | LessonQa | `POST` | `/api/v1/lessons/{lessonId}/questions` | - | Bearer JWT | 200, 400, 403, 404, 401 |
| 115 | LessonQa | `POST` | `/api/v1/questions/{questionId}/answers` | - | Bearer JWT | 200, 400, 403, 404, 401 |
| 116 | LessonQa | `PUT` | `/api/v1/questions/{questionId}/resolve` | - | Bearer JWT | 200, 403, 404, 401 |
| 117 | Lessons | `DELETE` | `/api/lessons/{id}` | - | Bearer JWT | 200, 401, 403 |
| 118 | Lessons | `GET` | `/api/lessons/{id}` | - | Anonymous / None | 200 |
| 119 | Lessons | `PUT` | `/api/lessons/{id}` | - | Bearer JWT | 200, 401, 403 |
| 120 | Lessons | `POST` | `/api/modules/{moduleId}/lessons` | - | Bearer JWT | 200, 401, 403 |
| 121 | LiveSession | `GET` | `/api/lessons/{id}/live-session` | - | Bearer JWT | 200, 401, 403 |
| 122 | LiveSessions | `POST` | `/api/live-sessions` | - | Bearer JWT | 200, 401, 403 |
| 123 | LiveSessions | `GET` | `/api/live-sessions/{id}` | - | Bearer JWT | 200, 401, 403 |
| 124 | LiveSessions | `PUT` | `/api/live-sessions/{id}` | - | Bearer JWT | 200, 401, 403 |
| 125 | LiveSessions | `POST` | `/api/live-sessions/{id}/cancel` | - | Bearer JWT | 200, 401, 403 |
| 126 | LiveSessions | `POST` | `/api/live-sessions/{id}/join` | - | Bearer JWT | 200, 401, 403 |
| 127 | LiveSessions | `GET` | `/api/live-sessions/{id}/recording` | - | Bearer JWT | 200, 401, 403 |
| 128 | LiveSessions | `POST` | `/api/live-sessions/{id}/sync-recording` | - | Bearer JWT | 200, 401, 403 |
| 129 | LiveSessions | `GET` | `/api/live-sessions/cohort/{cohortId}` | - | Bearer JWT | 200, 401, 403 |
| 130 | Modules | `POST` | `/api/courses/{courseId}/modules` | - | Bearer JWT | 200, 401, 403 |
| 131 | Modules | `DELETE` | `/api/modules/{id}` | - | Bearer JWT | 200, 401, 403 |
| 132 | Modules | `PUT` | `/api/modules/{id}` | - | Bearer JWT | 200, 401, 403 |
| 133 | Modules | `PUT` | `/api/modules/{id}/lessons/reorder` | - | Bearer JWT | 200, 401, 403 |
| 134 | Notes | `GET` | `/api/lessons/{id}/notes` | - | Bearer JWT | 200, 401, 403 |
| 135 | Notes | `POST` | `/api/lessons/{id}/notes` | - | Bearer JWT | 200, 401, 403 |
| 136 | Notes | `DELETE` | `/api/notes/{id}` | - | Bearer JWT | 200, 401, 403 |
| 137 | Notifications | `GET` | `/api/v1/notifications` | - | Bearer JWT | 200, 401, 403 |
| 138 | Notifications | `POST` | `/api/v1/notifications/{id}/read` | - | Bearer JWT | 200, 404, 401, 403 |
| 139 | Notifications | `POST` | `/api/v1/notifications/read-all` | - | Bearer JWT | 200, 401, 403 |
| 140 | Notifications | `GET` | `/api/v1/notifications/unread-count` | - | Bearer JWT | 200, 401, 403 |
| 141 | Pragma.API | `GET` | `/` | - | Anonymous / None | 200 |
| 142 | Pragma.API | `GET` | `/api/config` | - | Anonymous / None | 200 |
| 143 | Pragma.API | `GET` | `/app` | - | Anonymous / None | 200 |
| 144 | Pragma.API | `GET` | `/auth/callback` | - | Anonymous / None | 200 |
| 145 | Pragma.API | `GET` | `/docs` | - | Anonymous / None | 200 |
| 146 | Pragma.API | `GET` | `/login` | - | Anonymous / None | 200 |
| 147 | Pragma.API | `GET` | `/portal` | - | Anonymous / None | 200 |
| 148 | Pragma.API | `GET` | `/scalar` | - | Anonymous / None | 200 |
| 149 | Pragma.API | `GET` | `/verify` | - | Anonymous / None | 200 |
| 150 | Pragma.API | `GET` | `/verify/{code}` | - | Anonymous / None | 200 |
| 151 | Progress | `GET` | `/api/courses/{id}/progress` | - | Bearer JWT | 200, 401, 403 |
| 152 | Progress | `GET` | `/api/courses/{id}/resume` | - | Bearer JWT | 200, 401, 403 |
| 153 | Progress | `POST` | `/api/lessons/{id}/toggle-complete` | - | Bearer JWT | 200, 401, 403 |
| 154 | Progress | `PUT` | `/api/lessons/{id}/video-position` | - | Bearer JWT | 200, 401, 403 |
| 155 | QuizAssignments | `GET` | `/api/quiz-assignments` | - | Bearer JWT | 200, 401, 403 |
| 156 | QuizAssignments | `POST` | `/api/quiz-assignments` | - | Bearer JWT | 200, 401, 403 |
| 157 | QuizAssignments | `DELETE` | `/api/quiz-assignments/{id}` | - | Bearer JWT | 200, 401, 403 |
| 158 | QuizAssignments | `GET` | `/api/quiz-assignments/{id}` | - | Bearer JWT | 200, 401, 403 |
| 159 | QuizAssignments | `POST` | `/api/quiz-assignments/{id}/submit` | - | Bearer JWT | 200, 401, 403 |
| 160 | QuizAssignments | `GET` | `/api/quiz-assignments/{id}/take` | - | Bearer JWT | 200, 401, 403 |
| 161 | QuizAssignments | `PUT` | `/api/quiz-assignments/{id}/toggle-active` | - | Bearer JWT | 200, 401, 403 |
| 162 | QuizAssignments | `GET` | `/api/quiz-assignments/my-assigned` | - | Bearer JWT | 200, 401, 403 |
| 163 | QuizTemplates | `GET` | `/api/quiz-templates` | - | Bearer JWT | 200, 401, 403 |
| 164 | QuizTemplates | `POST` | `/api/quiz-templates` | - | Bearer JWT | 200, 401, 403 |
| 165 | QuizTemplates | `DELETE` | `/api/quiz-templates/{id}` | - | Bearer JWT | 200, 401, 403 |
| 166 | QuizTemplates | `GET` | `/api/quiz-templates/{id}` | - | Bearer JWT | 200, 401, 403 |
| 167 | QuizTemplates | `PUT` | `/api/quiz-templates/{id}` | - | Bearer JWT | 200, 401, 403 |
| 168 | Quizzes | `GET` | `/api/lessons/{lessonId}/quiz` | - | Bearer JWT | 200, 401, 403 |
| 169 | Quizzes | `POST` | `/api/lessons/{lessonId}/quiz` | - | Bearer JWT | 200, 401, 403 |
| 170 | Quizzes | `POST` | `/api/quizzes` | - | Bearer JWT | 200, 401, 403 |
| 171 | Quizzes | `DELETE` | `/api/quizzes/{id}` | - | Bearer JWT | 200, 401, 403 |
| 172 | Quizzes | `GET` | `/api/quizzes/{id}` | - | Bearer JWT | 200, 401, 403 |
| 173 | Quizzes | `PUT` | `/api/quizzes/{id}` | - | Bearer JWT | 200, 401, 403 |
| 174 | Quizzes | `GET` | `/api/quizzes/{id}/for-taking` | - | Bearer JWT | 200, 401, 403 |
| 175 | Quizzes | `GET` | `/api/quizzes/{id}/manage` | - | Bearer JWT | 200, 401, 403 |
| 176 | Quizzes | `GET` | `/api/quizzes/{id}/my-attempts` | - | Bearer JWT | 200, 401, 403 |
| 177 | Quizzes | `POST` | `/api/quizzes/{id}/submit` | - | Bearer JWT | 200, 401, 403 |
| 178 | StudentGrades | `GET` | `/api/student/my-grades/cohorts` | - | Bearer JWT | 200, 401, 403 |
| 179 | StudentGrades | `GET` | `/api/student/my-grades/cohorts/{cohortId}` | - | Bearer JWT | 200, 401, 403 |
| 180 | Subscription | `POST` | `/api/subscription/cancel` | - | Bearer JWT | 200, 401, 403 |
| 181 | Subscription | `GET` | `/api/subscription/status` | - | Bearer JWT | 200, 401, 403 |
| 182 | Subscription | `POST` | `/api/subscription/upgrade` | - | Bearer JWT | 200, 401, 403 |
| 183 | Teacher | `POST` | `/api/teacher/grades` | - | Bearer JWT | 200, 401, 403 |
| 184 | Teacher | `GET` | `/api/teacher/groups` | - | Bearer JWT | 200, 401, 403 |
| 185 | Teacher | `GET` | `/api/teacher/groups/{groupId}/export-excel` | - | Bearer JWT | 200, 401, 403 |
| 186 | Teacher | `GET` | `/api/teacher/groups/{groupId}/gradebook` | - | Bearer JWT | 200, 401, 403 |
| 187 | Teacher | `GET` | `/api/teacher/groups/{groupId}/quizzes` | - | Bearer JWT | 200, 401, 403 |
| 188 | Teacher | `GET` | `/api/teacher/groups/{groupId}/students` | - | Bearer JWT | 200, 401, 403 |
