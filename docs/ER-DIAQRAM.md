# Pragma LMS — Verilənlər Bazası ER Diaqramı

```mermaid
erDiagram
    Category ||--o{ Course : has
    Course ||--o{ Module : contains
    Module ||--o{ Lesson : contains
    Lesson ||--o| Quiz : has
    Course ||--o{ Enrollment : has
    Course ||--o{ Cohort : runs
    Course ||--o{ Certificate : issues

    Cohort ||--o{ CohortEnrollment : enrolls
    Cohort ||--o{ AttendanceRecord : tracks
    Cohort ||--o{ CohortGradeEntry : records
    Cohort ||--o{ LiveSession : hosts
    Cohort ||--o{ Announcement : targets
    Cohort ||--o{ Certificate : awards

    Category {
        Guid Id PK
        string Name
        string Slug
        int SortOrder
        bool IsDeleted
    }

    Course {
        Guid Id PK
        string Title
        string Slug
        CourseLevel Level
        CourseStatus Status
        DeliveryMode DeliveryMode
        bool IsPro
        Guid InstructorId
        Guid CategoryId FK
    }

    Module {
        Guid Id PK
        string Title
        int OrderIndex
        Guid CourseId FK
    }

    Lesson {
        Guid Id PK
        string Title
        LessonType Type
        int OrderIndex
        bool IsPreview
        Guid ModuleId FK
    }

    Quiz {
        Guid Id PK
        string Title
        int PassingScorePercentage
        int MaxAttempts
        Guid LessonId FK
    }

    Enrollment {
        Guid Id PK
        Guid StudentId
        Guid CourseId FK
        double ProgressPercentage
        bool IsCompleted
    }

    Cohort {
        Guid Id PK
        string Name
        Guid CourseId FK
        Guid TeacherId
        CohortStatus Status
        decimal QuizWeight
        decimal MiniProjectWeight
        decimal FinalWeight
        int MaxAbsenceLimit
    }

    CohortEnrollment {
        Guid Id PK
        Guid CohortId FK
        Guid StudentId
        CohortEnrollmentStatus Status
        decimal OfficialFinalScore
        bool IsProvisional
    }

    AttendanceRecord {
        Guid Id PK
        Guid CohortId FK
        Guid StudentId
        DateOnly Date
        AttendanceStatus Status
    }

    CohortGradeEntry {
        Guid Id PK
        Guid CohortId FK
        Guid StudentId
        GradeComponentType ComponentType
        decimal Score
    }

    LiveSession {
        Guid Id PK
        Guid CohortId FK
        string Title
        DateTime ScheduledStartUtc
        int DurationMinutes
        LiveSessionStatus Status
        bool IsInstant
        DateTime StartedAtUtc
        DateTime EndedAtUtc
        DateTime LastHeartbeatUtc
        string RoomName
        string MeetingUrl
        string RecordingId
        string RecordingUrl
    }

    Certificate {
        Guid Id PK
        Guid StudentId
        Guid CourseId FK
        Guid CohortId FK
        CertificateType Type
        string CertificateCode
        string VerificationCode
        bool IsRevoked
    }

    Announcement {
        Guid Id PK
        string Title
        Guid AuthorId
        Guid CohortId FK
        bool IsPinned
    }

    Notification {
        Guid Id PK
        Guid UserId
        string Title
        NotificationType Type
        bool IsRead
    }

    AuditLog {
        Guid Id PK
        Guid UserId
        string Action
        string EntityName
        string EntityId
    }
```
