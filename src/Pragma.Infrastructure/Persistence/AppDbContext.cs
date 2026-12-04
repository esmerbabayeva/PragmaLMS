using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pragma.Application.Contracts;
using Pragma.Domain.Common;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;
using Pragma.Infrastructure.Persistence.Converters;

namespace Pragma.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IAppDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Module> Modules => Set<Module>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonResource> LessonResources => Set<LessonResource>();
    public DbSet<LessonNote> LessonNotes => Set<LessonNote>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<QuizAttemptAnswer> QuizAttemptAnswers => Set<QuizAttemptAnswer>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<LessonProgress> LessonProgresses => Set<LessonProgress>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<UserStreak> UserStreaks => Set<UserStreak>();
    public DbSet<UserBadge> UserBadges => Set<UserBadge>();
    public DbSet<AuthChallenge> AuthChallenges => Set<AuthChallenge>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Cohort> Cohorts => Set<Cohort>();
    public DbSet<CohortSchedule> CohortSchedules => Set<CohortSchedule>();
    public DbSet<CohortEnrollment> CohortEnrollments => Set<CohortEnrollment>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<CohortGradeEntry> CohortGradeEntries => Set<CohortGradeEntry>();
    public DbSet<CohortNote> CohortNotes => Set<CohortNote>();
    public DbSet<CourseTranslation> CourseTranslations => Set<CourseTranslation>();
    public DbSet<CategoryTranslation> CategoryTranslations => Set<CategoryTranslation>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<LessonQuestion> LessonQuestions => Set<LessonQuestion>();
    public DbSet<LessonAnswer> LessonAnswers => Set<LessonAnswer>();
    public DbSet<QuizTemplate> QuizTemplates => Set<QuizTemplate>();
    public DbSet<QuizAssignment> QuizAssignments => Set<QuizAssignment>();
    public DbSet<FinalSubmission> FinalSubmissions => Set<FinalSubmission>();
    public DbSet<LiveSession> LiveSessions => Set<LiveSession>();
    public DbSet<QuizSession> QuizSessions => Set<QuizSession>();
    public DbSet<ProPayment> ProPayments => Set<ProPayment>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // 1. Kurs konfiqurasiyası
        builder.Entity<Course>(entity =>
        {
            entity.HasIndex(c => c.Slug).IsUnique().HasFilter("[IsDeleted] = 0");
            entity.Property(c => c.Title).HasMaxLength(200).IsRequired();
            entity.Property(c => c.Price).HasPrecision(18, 2);

            entity.HasOne(c => c.Category)
                  .WithMany(cat => cat.Courses)
                  .HasForeignKey(c => c.CategoryId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(c => c.Modules)
                  .WithOne(m => m.Course)
                  .HasForeignKey(m => m.CourseId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // 2. Modul və Dərs konfiqurasiyası
        builder.Entity<Module>(entity =>
        {
            entity.Property(m => m.Title).HasMaxLength(200).IsRequired();

            entity.HasMany(m => m.Lessons)
                  .WithOne(l => l.Module)
                  .HasForeignKey(l => l.ModuleId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Lesson>(entity =>
        {
            entity.Property(l => l.Title).HasMaxLength(200).IsRequired();

            entity.HasOne(l => l.Quiz)
                  .WithOne(q => q.Lesson)
                  .HasForeignKey<Quiz>(q => q.LessonId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(l => l.Resources)
                  .WithOne(r => r.Lesson)
                  .HasForeignKey(r => r.LessonId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(l => l.Notes)
                  .WithOne(n => n.Lesson)
                  .HasForeignKey(n => n.LessonId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // 3. Quiz konfiqurasiyası
        builder.Entity<Quiz>(entity =>
        {
            entity.HasMany(q => q.Questions)
                  .WithOne(qu => qu.Quiz)
                  .HasForeignKey(qu => qu.QuizId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Question>(entity =>
        {
            entity.Property(qu => qu.Type).HasDefaultValue(QuestionType.SingleChoice).HasSentinel((QuestionType)0);
            entity.Property(qu => qu.SampleAnswer).HasMaxLength(4000);
            entity.Property(qu => qu.Rubric).HasMaxLength(4000);
            entity.HasMany(qu => qu.Options)
                  .WithOne(o => o.Question)
                  .HasForeignKey(o => o.QuestionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // 4. Kaskad qorunması
        builder.Entity<Enrollment>(entity =>
        {
            entity.HasIndex(e => new { e.StudentId, e.CourseId }).IsUnique().HasFilter("[IsDeleted] = 0");

            entity.HasOne(e => e.Course)
                  .WithMany(c => c.Enrollments)
                  .HasForeignKey(e => e.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.Property(e => e.MiniProjectGrade).HasPrecision(5, 2);
            entity.Property(e => e.FinalGrade).HasPrecision(5, 2);
        });

        builder.Entity<QuizAttempt>(entity =>
        {
            entity.HasIndex(qa => qa.Status);
            entity.HasOne(qa => qa.Quiz)
                  .WithMany(q => q.Attempts)
                  .HasForeignKey(qa => qa.QuizId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(qa => qa.Answers)
                  .WithOne(a => a.QuizAttempt)
                  .HasForeignKey(a => a.QuizAttemptId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // 3.1 QuizTemplate və QuizAssignment konfiqurasiyası (İki mərhələli Quiz Sistemi)
        builder.Entity<QuizTemplate>(entity =>
        {
            entity.HasIndex(t => t.TeacherId);
            entity.Property(t => t.Title).HasMaxLength(250).IsRequired();

            entity.HasOne(t => t.Course)
                  .WithMany()
                  .HasForeignKey(t => t.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(t => t.Assignments)
                  .WithOne(a => a.Template)
                  .HasForeignKey(a => a.TemplateId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<QuizAssignment>(entity =>
        {
            entity.HasIndex(a => a.TemplateId);
            entity.HasIndex(a => a.TeacherId);
            entity.HasIndex(a => a.CohortId);
            entity.HasIndex(a => a.CourseId);
            entity.Property(a => a.Title).HasMaxLength(250).IsRequired();

            entity.HasOne(a => a.Cohort)
                  .WithMany()
                  .HasForeignKey(a => a.CohortId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Course)
                  .WithMany()
                  .HasForeignKey(a => a.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Lesson)
                  .WithMany()
                  .HasForeignKey(a => a.LessonId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Quiz)
                  .WithMany()
                  .HasForeignKey(a => a.QuizId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(a => a.Attempts)
                  .WithOne(qa => qa.QuizAssignment)
                  .HasForeignKey(qa => qa.QuizAssignmentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // 3.2 FinalSubmission konfiqurasiyası (Final layihə link təhvili)
        builder.Entity<FinalSubmission>(entity =>
        {
            entity.HasIndex(s => new { s.CohortId, s.StudentId })
                  .IsUnique()
                  .HasFilter("[IsDeleted] = 0");

            entity.Property(s => s.Url).HasMaxLength(500).IsRequired();

            entity.HasOne(s => s.Cohort)
                  .WithMany()
                  .HasForeignKey(s => s.CohortId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Review>(entity =>
        {
            entity.HasIndex(r => new { r.StudentId, r.CourseId }).IsUnique();

            entity.HasOne(r => r.Course)
                  .WithMany(c => c.Reviews)
                  .HasForeignKey(r => r.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LessonProgress>(entity =>
        {
            entity.HasIndex(lp => new { lp.StudentId, lp.LessonId }).IsUnique().HasFilter("[IsDeleted] = 0");

            entity.HasOne(lp => lp.Lesson)
                  .WithMany(l => l.Progresses)
                  .HasForeignKey(lp => lp.LessonId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Certificate>(entity =>
        {
            entity.HasIndex(cert => cert.CertificateCode).IsUnique();
            entity.HasIndex(cert => cert.VerificationCode).IsUnique();

            entity.HasIndex(cert => new { cert.StudentId, cert.CohortId, cert.Type })
                  .IsUnique()
                  .HasFilter("[IsDeleted] = 0 AND [IsRevoked] = 0 AND [CohortId] IS NOT NULL");

            entity.HasIndex(cert => new { cert.StudentId, cert.CourseId })
                  .IsUnique()
                  .HasFilter("[IsDeleted] = 0 AND [IsRevoked] = 0 AND [CohortId] IS NULL");

            entity.HasOne(cert => cert.Course)
                  .WithMany(c => c.Certificates)
                  .HasForeignKey(cert => cert.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(cert => cert.Cohort)
                  .WithMany()
                  .HasForeignKey(cert => cert.CohortId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // 4.1 Cohort & Akademik Nüvə konfiqurasiyası
        builder.Entity<Cohort>(entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(150).IsRequired();
            entity.Property(c => c.QuizWeight).HasPrecision(5, 2);
            entity.Property(c => c.MiniProjectWeight).HasPrecision(5, 2);
            entity.Property(c => c.FinalWeight).HasPrecision(5, 2);

            entity.HasOne(c => c.Course)
                  .WithMany(crs => crs.Cohorts)
                  .HasForeignKey(c => c.CourseId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CohortSchedule>(entity =>
        {
            entity.Property(cs => cs.RoomOrMeetingUrl).HasMaxLength(300);

            entity.HasOne(cs => cs.Cohort)
                  .WithMany(c => c.Schedules)
                  .HasForeignKey(cs => cs.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CohortEnrollment>(entity =>
        {
            entity.HasIndex(ce => new { ce.CohortId, ce.StudentId }).IsUnique().HasFilter("[IsDeleted] = 0");
            entity.Property(ce => ce.OfficialFinalScore).HasPrecision(5, 2);
            entity.Property(ce => ce.FinalNotSubmitted).HasDefaultValue(false);

            entity.HasOne(ce => ce.Cohort)
                  .WithMany(c => c.Enrollments)
                  .HasForeignKey(ce => ce.CohortId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AttendanceRecord>(entity =>
        {
            entity.HasIndex(ar => new { ar.CohortId, ar.StudentId, ar.Date }).IsUnique().HasFilter("[IsDeleted] = 0");
            entity.Property(ar => ar.Note).HasMaxLength(250);

            entity.HasOne(ar => ar.Cohort)
                  .WithMany(c => c.AttendanceRecords)
                  .HasForeignKey(ar => ar.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CohortGradeEntry>(entity =>
        {
            entity.HasIndex(cge => new { cge.CohortId, cge.StudentId, cge.ComponentType }).IsUnique().HasFilter("[IsDeleted] = 0");
            entity.Property(cge => cge.Score).HasPrecision(5, 2);

            entity.HasOne(cge => cge.Cohort)
                  .WithMany(c => c.GradeEntries)
                  .HasForeignKey(cge => cge.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CohortNote>(entity =>
        {
            entity.Property(n => n.Text).HasMaxLength(2000).IsRequired();
            entity.HasIndex(n => new { n.CohortId, n.StudentId });
            entity.HasIndex(n => n.AuthorTeacherId);

            entity.HasOne(n => n.Cohort)
                  .WithMany(c => c.Notes)
                  .HasForeignKey(n => n.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Category>(entity =>
        {
            entity.HasIndex(c => c.Slug).IsUnique().HasFilter("[IsDeleted] = 0");
        });

        builder.Entity<CourseTranslation>(entity =>
        {
            entity.HasIndex(ct => new { ct.CourseId, ct.Language }).IsUnique();
            entity.Property(ct => ct.Language).HasMaxLength(10).IsRequired();
            entity.Property(ct => ct.Title).HasMaxLength(200).IsRequired();
            entity.Property(ct => ct.ShortDescription).HasMaxLength(500);

            entity.HasOne(ct => ct.Course)
                  .WithMany(c => c.Translations)
                  .HasForeignKey(ct => ct.CourseId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CategoryTranslation>(entity =>
        {
            entity.HasIndex(ct => new { ct.CategoryId, ct.Language }).IsUnique();
            entity.Property(ct => ct.Language).HasMaxLength(10).IsRequired();
            entity.Property(ct => ct.Name).HasMaxLength(100).IsRequired();
            entity.Property(ct => ct.Description).HasMaxLength(500);

            entity.HasOne(ct => ct.Category)
                  .WithMany(c => c.Translations)
                  .HasForeignKey(ct => ct.CategoryId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Notification>(entity =>
        {
            entity.Property(n => n.Title).HasMaxLength(200).IsRequired();
            entity.Property(n => n.Message).HasMaxLength(2000).IsRequired();
            entity.Property(n => n.TargetUrl).HasMaxLength(500);
            entity.HasIndex(n => new { n.UserId, n.IsRead });
            entity.HasIndex(n => n.CreatedAtUtc);
        });

        builder.Entity<Announcement>(entity =>
        {
            entity.Property(a => a.Title).HasMaxLength(200).IsRequired();
            entity.Property(a => a.Content).HasMaxLength(4000).IsRequired();
            entity.HasIndex(a => a.CohortId);
            entity.HasIndex(a => a.CreatedAtUtc);

            entity.HasOne(a => a.Cohort)
                  .WithMany()
                  .HasForeignKey(a => a.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LessonQuestion>(entity =>
        {
            entity.Property(q => q.Title).HasMaxLength(200).IsRequired();
            entity.Property(q => q.Content).HasMaxLength(4000).IsRequired();
            entity.HasIndex(q => q.LessonId);
            entity.HasIndex(q => q.StudentId);

            entity.HasOne(q => q.Lesson)
                  .WithMany()
                  .HasForeignKey(q => q.LessonId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(q => q.Answers)
                  .WithOne(a => a.Question)
                  .HasForeignKey(a => a.QuestionId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LessonAnswer>(entity =>
        {
            entity.Property(a => a.Content).HasMaxLength(4000).IsRequired();
            entity.HasIndex(a => a.QuestionId);
            entity.HasIndex(a => a.AuthorId);
        });

        builder.Entity<LiveSession>(entity =>
        {
            entity.Property(ls => ls.Title).HasMaxLength(200).IsRequired();
            entity.Property(ls => ls.RoomName).HasMaxLength(100);
            entity.Property(ls => ls.MeetingUrl).HasMaxLength(1000);
            entity.Property(ls => ls.RecordingId).HasMaxLength(100);
            entity.Property(ls => ls.RecordingUrl).HasMaxLength(1000);

            entity.HasOne(ls => ls.Cohort)
                  .WithMany(c => c.LiveSessions)
                  .HasForeignKey(ls => ls.CohortId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(ls => ls.CohortId);
            entity.HasIndex(ls => ls.ScheduledStartUtc);
            entity.HasIndex(ls => ls.CohortId)
                  .IsUnique()
                  .HasFilter("[Status] = 2 AND [IsDeleted] = 0")
                  .HasDatabaseName("IX_LiveSessions_CohortId_ActiveLive");
        });

        // 5. Global Query Filters (Soft delete)
        builder.Entity<Category>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Course>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CourseTranslation>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CategoryTranslation>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Module>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Lesson>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LessonResource>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LessonNote>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Quiz>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Question>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<AnswerOption>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<QuizAttempt>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<QuizAttemptAnswer>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Enrollment>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LessonProgress>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Review>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Certificate>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<UserStreak>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<UserBadge>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Cohort>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CohortSchedule>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CohortEnrollment>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<AttendanceRecord>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CohortGradeEntry>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<CohortNote>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Notification>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<Announcement>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LessonQuestion>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LessonAnswer>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<QuizTemplate>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<QuizAssignment>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<FinalSubmission>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<LiveSession>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<QuizSession>().HasQueryFilter(e => !e.IsDeleted);
        builder.Entity<ProPayment>().HasQueryFilter(e => !e.IsDeleted);

        builder.Entity<ProPayment>(entity =>
        {
            entity.Property(p => p.Amount).HasPrecision(18, 2);
            entity.Property(p => p.Currency).HasMaxLength(3).IsRequired();
            entity.Property(p => p.Provider).HasMaxLength(50).IsRequired();
            entity.Property(p => p.CardBrand).HasMaxLength(20);
            entity.Property(p => p.CardLast4).HasMaxLength(4);
            entity.Property(p => p.FailureCode).HasMaxLength(50);
            entity.Property(p => p.FailureMessage).HasMaxLength(300);
            entity.Property(p => p.ReceiptNumber).HasMaxLength(32);
            entity.HasIndex(p => p.ReceiptNumber).IsUnique().HasFilter("[ReceiptNumber] IS NOT NULL");
            entity.HasIndex(p => new { p.UserId, p.Status, p.CreatedAtUtc });
        });

        builder.Entity<QuizAttemptAnswer>(entity =>
        {
            entity.Property(a => a.TextAnswer).HasMaxLength(4000);
            entity.Property(a => a.ReviewerComment).HasMaxLength(2000);
            entity.Property(a => a.AiFeedback).HasMaxLength(2000);
        });

        builder.Entity<QuizSession>(entity =>
        {
            entity.HasIndex(s => new { s.StudentId, s.Status, s.ExpiresAtUtc });
            entity.HasIndex(s => s.QuizId);
            entity.HasIndex(s => s.QuizAssignmentId);
        });

        builder.Entity<AuthChallenge>(entity =>
        {
            entity.HasIndex(a => a.EmailNormalized);
            entity.HasIndex(a => a.ExpiresUtc);
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(r => r.TokenHash).IsUnique();
            entity.HasIndex(r => r.FamilyId);
            entity.HasIndex(r => r.UserId);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.Property(a => a.Action).HasMaxLength(100).IsRequired();
            entity.Property(a => a.EntityName).HasMaxLength(100).IsRequired();
            entity.Property(a => a.EntityId).HasMaxLength(100).IsRequired();
            entity.Property(a => a.UserEmail).HasMaxLength(256);
            entity.Property(a => a.IpAddress).HasMaxLength(64);
            entity.HasIndex(a => a.CreatedAtUtc);
            entity.HasIndex(a => a.UserId);
        });

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(u => u.PendingEmail).HasMaxLength(256);
            entity.Property(u => u.AvatarPath).HasMaxLength(256);
            entity.Property(u => u.DefaultPlaybackSpeed).HasPrecision(4, 2).HasDefaultValue(1.0m);
            entity.Property(u => u.DailyGoalMinutes).HasDefaultValue(30);
            entity.Property(u => u.NotifyAnnouncements).HasDefaultValue(true);
            entity.Property(u => u.NotifyGradesAndReviews).HasDefaultValue(true);
            entity.Property(u => u.AutoPlayNextLesson).HasDefaultValue(false);
            entity.Property(u => u.IsProfilePublic).HasDefaultValue(true);
            entity.Property(u => u.ShowProgressOnProfile).HasDefaultValue(true);
            entity.Property(u => u.AutoRenew).HasDefaultValue(false);
            entity.HasIndex(u => new { u.AutoRenew, u.ProExpiresAtUtc });
        });

        // 6. BaseEntity RowVersion (Optimistic Concurrency)
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                builder.Entity(entityType.ClrType).Property(nameof(BaseEntity.RowVersion)).IsRowVersion();
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker.Entries<BaseEntity>();

        foreach (var entry in entries)
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    break;
                case EntityState.Modified:
                    entry.Entity.MarkUpdated();
                    break;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
