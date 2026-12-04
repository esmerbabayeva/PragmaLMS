# Pragma LMS — Verilənlər Bazası Entity-Relationship Diaqramı (ERD)
**Code Academy Final Layihəsi #20 · SQL Server & EF Core 10**

Pragma LMS platformasının əsas verilənlər bazası strukturu, cədvəllər arasındakı əlaqələr və açarlar aşağıdakı Mermaid diaqramında əks olunub:

```mermaid
erDiagram
    APPLICATION_USER ||--o{ COHORT_ENROLLMENT : enrolls
    APPLICATION_USER ||--o{ ATTENDANCE_RECORD : attends
    APPLICATION_USER ||--o{ COHORT_GRADE_ENTRY : grades
    APPLICATION_USER ||--o{ CERTIFICATE : earns
    APPLICATION_USER ||--o{ QUIZ_ATTEMPT : submits
    APPLICATION_USER ||--o{ LESSON_PROGRESS : tracks
    APPLICATION_USER ||--o{ LESSON_NOTE : writes
    APPLICATION_USER ||--o{ REFRESH_TOKEN : owns

    COURSE ||--|{ MODULE : contains
    COURSE ||--o{ COHORT : instantiated_by
    COURSE ||--o{ CERTIFICATE : certifies
    CATEGORY ||--o{ COURSE : categorizes

    MODULE ||--|{ LESSON : contains

    LESSON ||--o| QUIZ : has
    LESSON ||--o{ LESSON_PROGRESS : logged_in
    LESSON ||--o{ LESSON_NOTE : annotated_with

    QUIZ ||--|{ QUIZ_QUESTION : contains
    QUIZ_QUESTION ||--|{ QUIZ_ANSWER : has_options
    QUIZ ||--o{ QUIZ_ATTEMPT : attempts

    COHORT ||--|{ COHORT_SCHEDULE : scheduled_on
    COHORT ||--|{ COHORT_ENROLLMENT : members
    COHORT ||--o{ ATTENDANCE_RECORD : registers
    COHORT ||--o{ COHORT_GRADE_ENTRY : stores
    COHORT ||--o{ LIVE_SESSION : hosts
    COHORT ||--o{ FINAL_SUBMISSION : collects
    COHORT ||--o{ CERTIFICATE : produces

    APPLICATION_USER {
        uuid Id PK
        string Email UK
        string FirstName
        string LastName
        string FullName
        bool IsPro
        datetime ProExpiresAtUtc
        bool IsActive
        bool IsDeleted
        binary RowVersion
    }

    COURSE {
        uuid Id PK
        string Title
        string Slug UK
        string Description
        uuid CategoryId FK
        uuid InstructorId FK
        int DeliveryMode "0:SelfPaced, 1:Cohort"
        bool IsPro
        bool IsPublished
        bool IsDeleted
    }

    COHORT {
        uuid Id PK
        string Name
        uuid CourseId FK
        uuid TeacherId FK
        datetime StartDate
        datetime EndDate
        datetime FinalDeadlineUtc
        double TotalHours
        double CompletedHours
        decimal QuizWeight "Default 30"
        decimal MiniProjectWeight "Default 30"
        decimal FinalWeight "Default 40"
        int MaxAbsenceLimit "Default 6"
        int LateToAbsenceRatio "Default 3"
        int Status "0:Planned, 1:Active, 2:Finished"
        bool IsDeleted
    }

    COHORT_ENROLLMENT {
        uuid Id PK
        uuid CohortId FK
        uuid StudentId FK
        int Status "0:Enrolled, 1:Completed, 2:Dropped"
        datetime EnrolledAtUtc
        datetime DroppedAtUtc
        string DroppedReason
    }

    ATTENDANCE_RECORD {
        uuid Id PK
        uuid CohortId FK
        uuid StudentId FK
        date Date
        int Status "0:Present, 1:Absent, 2:Excused, 3:Late"
        uuid RecordedByUserId FK
        string Note
        datetime CreatedUtc
    }

    COHORT_GRADE_ENTRY {
        uuid Id PK
        uuid CohortId FK
        uuid StudentId FK
        int ComponentType "1:MiniProject, 2:Final"
        decimal Score "0.0 - 100.0"
        uuid GradedByTeacherId FK
        datetime GradedAtUtc
        string Notes
    }

    CERTIFICATE {
        uuid Id PK
        uuid StudentId FK
        uuid CourseId FK
        uuid CohortId FK
        int Type "0:Completion, 1:Diploma, 2:Attendance"
        string CertificateCode UK
        string VerificationCode
        string StudentFullName
        string CourseTitle
        double GradePercentage
        datetime IssuedAtUtc
        bool IsRevoked
        string RevocationReason
    }

    LIVE_SESSION {
        uuid Id PK
        uuid CohortId FK
        string Title
        datetime ScheduledStartUtc
        int DurationMinutes
        int Status "0:Scheduled, 1:InProgress, 2:Ended, 3:Cancelled"
        string RoomName
        string MeetingUrl
        string RecordingUrl
    }

    REFRESH_TOKEN {
        uuid Id PK
        uuid UserId FK
        string TokenHash UK
        datetime ExpiresUtc
        bool IsRevoked
        string ReplacedByTokenHash
        datetime CreatedUtc
    }
```

---

## 📌 Əsas İndekslər və Məhdudiyyətlər (Indexes & Constraints)
1. **Unikal İndekslər:**
   - `ApplicationUser`: `Email` (Unikal)
   - `Course`: `Slug` (Unikal)
   - `Certificate`: `CertificateCode` (Unikal)
   - `AttendanceRecord`: `(CohortId, StudentId, Date)` (Unikal kompozit indeks)
   - `CohortGradeEntry`: `(CohortId, StudentId, ComponentType)` (Unikal kompozit indeks)
2. **Qlobal Sorğu Filtrləri (Soft Delete):**
   - Hər bir `BaseEntity` törəməsində `IsDeleted == false` avtomatik filtr kimi tətbiq olunur.
3. **Optimistik Kilidləmə:**
   - Bütün əsas cədvəllərdə `RowVersion (byte[])` concurrency token kimi təyin edilmişdir.
