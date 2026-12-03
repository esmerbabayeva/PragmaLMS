using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pragma.Application.Common;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Pragma.Infrastructure.Identity;

namespace Pragma.Infrastructure.Persistence;

/// <summary>
/// Mərhələ 6: Pragma LMS üçün zəngin və realistik ilkin verilənlər bazası təminatçısı (Production-grade Data Seeder).
/// </summary>
public static partial class PragmaDbSeeder
{
    private static readonly SemaphoreSlim SeedLock = new(1, 1);

    public static async Task SeedAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ILogger logger,
        IConfiguration? configuration = null,
        IHostEnvironment? environment = null)
    {
        await SeedLock.WaitAsync();
        try
        {
            await context.Database.EnsureCreatedAsync();

            // (a) Mütləq lazım olan hissə: Rollar, AuditLogs və konfiqurasiya olunmuş Admin hesabı (bütün mühitlərdə)
            await SeedEssentialAsync(context, userManager, roleManager, logger, configuration, environment);

            // (b) Demo məlumatlar üçün qərar:
            // "Seed:DemoData" konfiqurasiyada varsa, ona üstünlük verilir.
            // Əks halda, Development və Testing mühitlərində default = true, digər mühitlərdə (məs. Production) default = false.
            var envName = environment?.EnvironmentName ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            var isProd = string.Equals(envName, "Production", StringComparison.OrdinalIgnoreCase);
            var isDevOrTest = string.Equals(envName, "Development", StringComparison.OrdinalIgnoreCase)
                           || string.Equals(envName, "Testing", StringComparison.OrdinalIgnoreCase);

            bool seedDemo;
            if (isProd)
            {
                // Təhlükəsizlik: Production mühitində demo istifadəçilər və nümunə məlumatlar qətiyyən doldurulmur!
                seedDemo = false;
            }
            else if (configuration != null && bool.TryParse(configuration["Seed:DemoData"], out var configSeedDemo))
            {
                seedDemo = configSeedDemo;
            }
            else
            {
                seedDemo = isDevOrTest;
            }

            if (!seedDemo)
            {
                logger.LogInformation("PragmaDbSeeder: Demo məlumatlar doldurulmadı (Seed:DemoData = false və ya mühit {Environment} deyil).", envName);
                return;
            }

            // (b) Demo məlumatlar (demo istifadəçilər, nümunə kurslar, modullar, quizlər, kohortlar və s.)
            await SeedDemoAsync(context, userManager, logger, configuration);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PragmaDbSeeder: Məlumatlar doldurularkən xəta baş verdi: {Message}", ex.Message);
        }
        finally
        {
            SeedLock.Release();
        }
    }

    private static async Task SeedEssentialAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        ILogger logger,
        IConfiguration? configuration,
        IHostEnvironment? environment)
    {
        // Relational bazalar üçün AuditLogs cədvəlinin mövcudluğunu təmin etmək
        if (context.Database.IsRelational())
        {
            await context.Database.ExecuteSqlRawAsync(@"
                IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'AuditLogs')
                BEGIN
                    CREATE TABLE [AuditLogs] (
                        [Id] UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
                        [UserId] UNIQUEIDENTIFIER NULL,
                        [UserEmail] NVARCHAR(256) NULL,
                        [Action] NVARCHAR(100) NOT NULL,
                        [EntityName] NVARCHAR(100) NOT NULL,
                        [EntityId] NVARCHAR(100) NOT NULL,
                        [Details] NVARCHAR(MAX) NOT NULL,
                        [IpAddress] NVARCHAR(64) NULL,
                        [CreatedAtUtc] DATETIME2 NOT NULL,
                        [UpdatedAtUtc] DATETIME2 NULL,
                        [IsDeleted] BIT NOT NULL DEFAULT 0,
                        [RowVersion] ROWVERSION NOT NULL
                    );
                    CREATE INDEX [IX_AuditLogs_CreatedAtUtc] ON [AuditLogs] ([CreatedAtUtc]);
                    CREATE INDEX [IX_AuditLogs_UserId] ON [AuditLogs] ([UserId]);
                END
            ");
        }

        // 1. Rolların yaradılması (bütün mühitlərdə)
        string[] roles = [UserRoles.Admin, UserRoles.Instructor, UserRoles.Teacher, UserRoles.Student, UserRoles.Moderator];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new ApplicationRole(role));
            }
        }

        var envName = environment?.EnvironmentName ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        var isProd = string.Equals(envName, "Production", StringComparison.OrdinalIgnoreCase);

        // 2. Opsional ilkin Admin bootstrap (yalnız sistemdə heç bir Admin yoxdursa bir dəfə yaradılır)
        var existingAdmins = await userManager.GetUsersInRoleAsync(UserRoles.Admin);
        var hasActiveAdmin = existingAdmins?.Any(u => !u.IsDeleted) == true;

        if (!hasActiveAdmin)
        {
            var bootstrapEmail = FirstNonEmpty(
                configuration?["Bootstrap:AdminEmail"],
                configuration?["BOOTSTRAP_ADMIN_EMAIL"],
                Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_EMAIL"));
            var bootstrapPassword = FirstNonEmpty(
                configuration?["Bootstrap:AdminPassword"],
                configuration?["BOOTSTRAP_ADMIN_PASSWORD"],
                Environment.GetEnvironmentVariable("BOOTSTRAP_ADMIN_PASSWORD"));

            if (!string.IsNullOrWhiteSpace(bootstrapEmail) && !string.IsNullOrWhiteSpace(bootstrapPassword))
            {
                if (bootstrapPassword.Length < 12 || PasswordPolicy.Validate(bootstrapPassword).Count > 0)
                {
                    logger.LogError("PragmaDbSeeder: Bootstrap Admin parolu minimum 12 simvol olmalı və şifrə siyasətinə cavab verməlidir. İlkin Admin yaradılmadı.");
                }
                else
                {
                    var cleanBootstrapEmail = bootstrapEmail.Trim().ToLowerInvariant();
                    await EnsureUserAsync(userManager, cleanBootstrapEmail, bootstrapPassword, "System", "Admin", UserRoles.Admin);
                    logger.LogInformation("PragmaDbSeeder: İlkin Admin hesabı ({AdminEmail}) bootstrap konfiqurasiyası ilə yaradıldı.", cleanBootstrapEmail);
                }
            }
            else if (isProd)
            {
                logger.LogInformation("PragmaDbSeeder: Production mühitində ilkin Admin bootstrap dəyişənləri təyin edilməyib; hesab yaradılmadı.");
            }
        }
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static async Task SeedDemoAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        ILogger logger,
        IConfiguration? configuration = null)
    {
        var adminPass = configuration?["Seed:AdminPassword"] ?? Environment.GetEnvironmentVariable("SEED_ADMIN_PASSWORD");
        var defaultPass = configuration?["Seed:DefaultPassword"] ?? Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD");

        if (string.IsNullOrWhiteSpace(adminPass) || string.IsNullOrWhiteSpace(defaultPass))
        {
            logger.LogWarning("PragmaDbSeeder XƏBƏRDARLIQ: 'Seed:AdminPassword' və/və ya 'Seed:DefaultPassword' təyin edilməyib. İlk işə salma üçün 'scripts/setup-dev.ps1' skriptini icra edin və ya 'dotnet user-secrets set \"Seed:AdminPassword\" \"<parol>\" --project src/Pragma.API' əmrindən istifadə edin. Tətbiq təhlükəsiz rejimdə davam edir (demo istifadəçilər yaradılmadı).");
            return;
        }

        // 2. İstifadəçilərin yaradılması (Admin, Müəllimlər və Tələbələr)
        var adminUser = await EnsureUserAsync(userManager, "admin@pragma.edu.az", adminPass, "Pragma", "SuperAdmin", UserRoles.Admin, logger);
        var teacherUser = await EnsureUserAsync(userManager, "teacher@pragma.edu.az", defaultPass, "Rəşad", "Əliyev", UserRoles.Teacher, logger);
        var instructorUser = await EnsureUserAsync(userManager, "instructor@pragma.edu.az", defaultPass, "Kənan", "Məmmədov", UserRoles.Instructor, logger);

        if (string.IsNullOrEmpty(teacherUser.SecurityStamp) || string.IsNullOrEmpty(instructorUser.SecurityStamp))
        {
            logger.LogError("PragmaDbSeeder: Demo müəllim/instructor hesabları yaradıla bilmədi (Seed:DefaultPassword şifrə siyasətinə uyğun deyil). Demo seeding dayandırıldı.");
            return;
        }

        if (await userManager.IsInRoleAsync(teacherUser, UserRoles.Instructor))
        {
            await userManager.RemoveFromRoleAsync(teacherUser, UserRoles.Instructor);
        }
        if (!await userManager.IsInRoleAsync(teacherUser, UserRoles.Teacher))
        {
            await userManager.AddToRoleAsync(teacherUser, UserRoles.Teacher);
        }

        if (await userManager.IsInRoleAsync(instructorUser, UserRoles.Teacher))
        {
            await userManager.RemoveFromRoleAsync(instructorUser, UserRoles.Teacher);
        }
        if (!await userManager.IsInRoleAsync(instructorUser, UserRoles.Instructor))
        {
            await userManager.AddToRoleAsync(instructorUser, UserRoles.Instructor);
        }

        // Remove any streaks/badges attached to non-student accounts (Admin, Instructor, Teacher)
        var nonStudentUserIds = new[] { adminUser.Id, teacherUser.Id, instructorUser.Id };
        var nonStudentStreaks = await context.UserStreaks.Where(s => nonStudentUserIds.Contains(s.UserId)).ToListAsync();
        if (nonStudentStreaks.Count > 0)
        {
            context.UserStreaks.RemoveRange(nonStudentStreaks);
        }
        var nonStudentBadges = await context.UserBadges.Where(b => nonStudentUserIds.Contains(b.UserId)).ToListAsync();
        if (nonStudentBadges.Count > 0)
        {
            context.UserBadges.RemoveRange(nonStudentBadges);
        }

        await RenameLegacyStudentAccountsAsync(userManager);

        var studentAytac = await EnsureUserAsync(userManager, DemoStudentEmail, defaultPass, "Aytac", "Fətəliyeva", UserRoles.Student, logger);
        var studentLeyla = await EnsureUserAsync(userManager, "leyla@pragma.edu.az", defaultPass, "Leyla", "Qasımova", UserRoles.Student, logger);
        var studentAli = await EnsureUserAsync(userManager, "ali@pragma.edu.az", defaultPass, "Əli", "Məmmədov", UserRoles.Student, logger);

            if (!studentAytac.IsPro)
            {
                studentAytac.IsPro = true;
                studentAytac.ProExpiresAtUtc = DateTime.UtcNow.AddMonths(12);
                await userManager.UpdateAsync(studentAytac);
            }

            // 3. Kateqoriyaların yaradılması
            var backendCat = await EnsureCategoryAsync(context, "Backend Proqramlaşdırma", "backend-proqramlasdirma", "C#, .NET 10, SQL Server və mikroservis arxitekturaları", "code-bracket", 1);
            var frontendCat = await EnsureCategoryAsync(context, "Frontend & UI/UX", "frontend-ui-ux", "HTML5, Tailwind CSS, Alpine.js və müasir veb texnologiyaları", "paint-brush", 2);
            var aiCat = await EnsureCategoryAsync(context, "Süni İntellekt & Data", "suni-intellekt-data", "Google Gemini AI, LLM-lər və böyük məlumat analitikası", "sparkles", 3);
            var devopsCat = await EnsureCategoryAsync(context, "Kiber Təhlükəsizlik & DevOps", "kiber-tehlukesizlik-devops", "Docker, Kubernetes, CI/CD və təhlükəsizlik qaydaları", "shield-check", 4);

            await context.SaveChangesAsync();

            // 4. Kursların, Modulların, Dərslərin və Quizlərin yaradılması
            var course1 = await EnsureCourseAsync(
                context,
                title: "C# 14 və .NET 10 ilə Müasir Onion Architecture",
                slug: "csharp-14-net-10-onion-architecture",
                shortDesc: "Clean Architecture, DDD, CQRS prinsipləri və SQL Server ilə irimiqyaslı tədris idarəetmə sistemi (LMS) hazırlığı.",
                desc: "Bu kursda siz .NET 10 ekosisteminin ən qabaqcıl texnologiyaları ilə tanış olacaq, Onion Architecture, JWT təhlükəsizliyi, QuestPDF və ClosedXML hesabat modullarını sıfırdan quraşdıracaqsınız.",
                thumbUrl: "https://images.unsplash.com/photo-1517694712202-14dd9538aa97?w=800&q=80",
                price: 0m,
                isFree: true,
                level: CourseLevel.Beginner,
                instructorId: instructorUser.Id,
                categoryId: backendCat.Id,
                deliveryMode: DeliveryMode.Cohort,
                isPro: false
            );

            var course2 = await EnsureCourseAsync(
                context,
                title: "Müasir Frontend: Alpine.js, Tailwind CSS & Reaktiv UI",
                slug: "modern-frontend-alpine-tailwind",
                shortDesc: "Müasir SPA dizaynı, komponent arxitekturası, reaktiv vəziyyət idarəsi və YouTube API inteqrasiyası.",
                desc: "Heavyweight SPA framework-lərinə alternativ olaraq minimalist, lakin güclü Alpine.js 3 və Tailwind CSS dizayn sistemi ilə Dark/Light rejimli interfeyslərin qurulması.",
                thumbUrl: "https://images.unsplash.com/photo-1507238691740-187a5b1d37b8?w=800&q=80",
                price: 0m,
                isFree: true,
                level: CourseLevel.Intermediate,
                instructorId: teacherUser.Id,
                categoryId: frontendCat.Id
            );

            var course3 = await EnsureCourseAsync(
                context,
                title: "Generative AI & LLM İnteqrasiyası: Google Gemini API",
                slug: "generative-ai-google-gemini-integration",
                shortDesc: "Google Gemini API, Sokratik Tədris metodları, Prompt Mühəndisliyi və LMS daxilində RAG sisteminin qurulması.",
                desc: "Süni intellekt köməkçisi və Sokratik bələdçi vasitəsilə tələbələrin suallarını dərhal və pedaqoji prinsiplərə uyğun cavablandıran ağıllı mentor modulu.",
                thumbUrl: "https://images.unsplash.com/photo-1618005182384-a83a8bd57fbe?w=800&q=80",
                price: 49.99m,
                isFree: false,
                level: CourseLevel.Advanced,
                instructorId: instructorUser.Id,
                categoryId: aiCat.Id,
                deliveryMode: DeliveryMode.SelfPaced,
                isPro: true
            );

            await context.SaveChangesAsync();

            // 5. Kurs 1 üçün Modullar, Dərslər və Quiz
            Lesson? quizLesson = null;
            if (!await context.Modules.AnyAsync(m => m.CourseId == course1.Id))
            {
                var mod1 = new Module
                {
                    CourseId = course1.Id,
                    Title = "Modul 1: Giriş və Arxitektura Əsasları",
                    Description = "Onion və Clean Architecture prinsiplərinin müqayisəsi",
                    OrderIndex = 1
                };

                var lesson1 = new Lesson
                {
                    Title = "1. Onion Architecture qatları və asılılıqların idarəsi",
                    OrderIndex = 1,
                    Type = LessonType.Video,
                    IsPreview = true,
                    Content = "Onion Architecture qatları: Domain, Application, Infrastructure və Presentation (API)."
                };

                var lesson2 = new Lesson
                {
                    Title = "2. .NET 10 Yenilikləri və Dependency Injection qaydaları",
                    OrderIndex = 2,
                    Type = LessonType.Video,
                    IsPreview = false,
                    Content = "Dependency Injection ilə servislərin qeydiyyatı və zəncirvari zənglər."
                };

                mod1.Lessons.Add(lesson1);
                mod1.Lessons.Add(lesson2);

                var mod2 = new Module
                {
                    CourseId = course1.Id,
                    Title = "Modul 2: Hesabat və İmtahan Modulu",
                    Description = "QuestPDF və ClosedXML hesabatları, eləcə də arxitektura testi",
                    OrderIndex = 2
                };

                var lesson3 = new Lesson
                {
                    Title = "3. QuestPDF ilə A4 Sertifikat və ClosedXML ilə Excel",
                    OrderIndex = 1,
                    Type = LessonType.Video,
                    IsPreview = false,
                    Content = "Rəsmi sənəd şablonlarının tətbiqi və dinamik QR kod generasiyası."
                };

                quizLesson = new Lesson
                {
                    Title = "4. Bilik Yoxlama Sınağı: Onion Architecture & Clean Code",
                    OrderIndex = 2,
                    Type = LessonType.Markdown,
                    DurationSeconds = 900,
                    IsPreview = false,
                    Content = "Kurs üzrə əldə etdiyiniz bilikləri yoxlamaq üçün yekun arxitektura testi."
                };

                mod2.Lessons.Add(lesson3);
                mod2.Lessons.Add(quizLesson);

                context.Modules.AddRange(mod1, mod2);
                await context.SaveChangesAsync();

                // Quiz və Sualların doldurulması
                var quiz = new Quiz
                {
                    LessonId = quizLesson.Id,
                    Title = "Onion Architecture & Clean Code Yekun Sınağı",
                    Description = "Arxitektura, Dependency Injection və C# prinsipləri üzrə bilik testi.",
                    PassingScorePercentage = 70,
                    TimeLimitMinutes = 15,
                    MaxAttempts = 3
                };

                var q1 = new Question
                {
                    Text = "Onion Architecture-də Domain qatı hansı asılılığa malik olmalıdır?",
                    Points = 25,
                    OrderIndex = 1,
                    Explanation = "Təmiz arxitektura qaydasına görə Domain ən daxili dairədir və kənar heç bir framework və ya layihədən asılı olmamalıdır (Zero External Dependencies)."
                };
                q1.Options.Add(new AnswerOption { Text = "Heç bir xarici layihədən və ya framework-dən asılı olmamalıdır (Zero Dependencies).", IsCorrect = true });
                q1.Options.Add(new AnswerOption { Text = "Birbaşa Entity Framework və SQL Server-dən asılı olmalıdır.", IsCorrect = false });
                q1.Options.Add(new AnswerOption { Text = "Presentation qatına birbaşa asılılıq yaratmalıdır.", IsCorrect = false });
                q1.Options.Add(new AnswerOption { Text = "Yalnız ASP.NET Core Web API paketlərinə asılı olmalıdır.", IsCorrect = false });

                var q2 = new Question
                {
                    Text = "Dependency Injection konteynerində AddScoped yaşam dövrü necə işləyir?",
                    Points = 25,
                    OrderIndex = 2,
                    Explanation = "Scoped servislər cari HTTP request boyunca tək nüsxədə (instance) saxlanılır və request bitdikdə təmizlənir."
                };
                q2.Options.Add(new AnswerOption { Text = "Hər bir HTTP sorğusu üçün bir dəfə yaradılır və sorğu boyu eyni nüsxə istifadə olunur.", IsCorrect = true });
                q2.Options.Add(new AnswerOption { Text = "Hər dəfə servis istənildikdə yeni bir nüsxə yaradılır.", IsCorrect = false });
                q2.Options.Add(new AnswerOption { Text = "Tətbiq işə düşəndə bircə dəfə yaradılır və bütün istifadəçilər üçün ortaq qalır.", IsCorrect = false });
                q2.Options.Add(new AnswerOption { Text = "Yalnız statik metodlar tərəfindən çağırıla bilər.", IsCorrect = false });

                var q3 = new Question
                {
                    Text = "Entity Framework Core-da AsNoTracking() metodunun əsas məqsədi nədir?",
                    Points = 25,
                    OrderIndex = 3,
                    Explanation = "AsNoTracking() dəyişikliklərin izlənməsini (Change Tracking) söndürür, bu da yalnız oxuma məqsədli sorğularda yaddaş və CPU qənaəti təmin edir."
                };
                q3.Options.Add(new AnswerOption { Text = "Yalnız oxuma (Read-Only) sorğularında Change Tracker yükünü aradan qaldıraraq sürətə qənaət etmək.", IsCorrect = true });
                q3.Options.Add(new AnswerOption { Text = "Məlumatları verilənlər bazasından avtomatik silmək.", IsCorrect = false });
                q3.Options.Add(new AnswerOption { Text = "Bütün cədvəli tranzaksiya daxilində bloklamaq.", IsCorrect = false });
                q3.Options.Add(new AnswerOption { Text = "Yalnız yazma (Insert/Update) əməliyyatlarını sürətləndirmək.", IsCorrect = false });

                var q4 = new Question
                {
                    Text = "HybridCache kitabxanasının ən böyük üstünlüyü nədir?",
                    Points = 25,
                    OrderIndex = 4,
                    Explanation = "HybridCache iki səviyyəli keş (L1 Memory + L2 Distributed) və Cache Stampede probleminə qarşı avtomatik daxili kilidləmə mexanizminə malikdir."
                };
                q4.Options.Add(new AnswerOption { Text = "İki səviyyəli keş (L1 Memory + L2 Distributed) və Cache Stampede probleminə qarşı daxili kilidləmə təmin etməsi.", IsCorrect = true });
                q4.Options.Add(new AnswerOption { Text = "Yalnız lokal fayl sistemində keş saxlaması.", IsCorrect = false });
                q4.Options.Add(new AnswerOption { Text = "Bütün verilənlər bazasını tək bir keş faylına çevirməsi.", IsCorrect = false });
                q4.Options.Add(new AnswerOption { Text = "Heç bir asılılıq inyeksiyası tələb etməməsi.", IsCorrect = false });

                quiz.Questions.Add(q1);
                quiz.Questions.Add(q2);
                quiz.Questions.Add(q3);
                quiz.Questions.Add(q4);

                context.Quizzes.Add(quiz);
                await context.SaveChangesAsync();

                // Aytac Fətəliyevanın bu kviz üzrə 100%-lik cəhdinin qeydə alınması
                var attempt = new QuizAttempt
                {
                    StudentId = studentAytac.Id,
                    QuizId = quiz.Id,
                    AttemptNumber = 1,
                    TotalQuestions = 4,
                    CorrectAnswers = 4,
                    EarnedPoints = 100,
                    TotalPoints = 100,
                    ScorePercentage = 100.0,
                    IsPassed = true,
                    Status = QuizAttemptStatus.Completed,
                    StartedAtUtc = DateTime.UtcNow.AddDays(-1),
                    CompletedAtUtc = DateTime.UtcNow.AddDays(-1).AddMinutes(12)
                };
                context.QuizAttempts.Add(attempt);

                if (!await context.QuizAttempts.AnyAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentLeyla.Id))
                {
                    context.QuizAttempts.Add(new QuizAttempt
                    {
                        StudentId = studentLeyla.Id,
                        QuizId = quiz.Id,
                        AttemptNumber = 1,
                        TotalQuestions = 4,
                        CorrectAnswers = 2,
                        EarnedPoints = 60,
                        TotalPoints = 100,
                        ScorePercentage = 60.0,
                        IsPassed = false,
                        Status = QuizAttemptStatus.Completed,
                        StartedAtUtc = DateTime.UtcNow.AddDays(-2),
                        CompletedAtUtc = DateTime.UtcNow.AddDays(-2).AddMinutes(10)
                    });
                }

                if (!await context.QuizAttempts.AnyAsync(qa => qa.QuizId == quiz.Id && qa.StudentId == studentAli.Id))
                {
                    context.QuizAttempts.Add(new QuizAttempt
                    {
                        StudentId = studentAli.Id,
                        QuizId = quiz.Id,
                        AttemptNumber = 1,
                        TotalQuestions = 4,
                        CorrectAnswers = 1,
                        EarnedPoints = 40,
                        TotalPoints = 100,
                        ScorePercentage = 40.0,
                        IsPassed = false,
                        Status = QuizAttemptStatus.Completed,
                        StartedAtUtc = DateTime.UtcNow.AddDays(-5),
                        CompletedAtUtc = DateTime.UtcNow.AddDays(-5).AddMinutes(8)
                    });
                }

                await context.SaveChangesAsync();
            }

            // 6. Kurs 2 üçün Modul və Dərslər
            if (!await context.Modules.AnyAsync(m => m.CourseId == course2.Id))
            {
                var mod = new Module
                {
                    CourseId = course2.Id,
                    Title = "Modul 1: Alpine.js Reaktivliyi və Tailwind CSS",
                    Description = "Deklarativ DOM manipulyasiyası və dizayn sistemi",
                    OrderIndex = 1
                };

                mod.Lessons.Add(new Lesson
                {
                    Title = "1. Alpine.js 3 ilə deklarativ DOM manipulyasiyası",
                    OrderIndex = 1,
                    Type = LessonType.Video,
                    IsPreview = true,
                    Content = "x-data, x-init, x-show və x-model direktivləri ilə tək səhifəlik reaktiv təcrübə."
                });

                mod.Lessons.Add(new Lesson
                {
                    Title = "2. Tailwind CSS v3 ilə Dark & Light Mode Adaptasiyası",
                    OrderIndex = 2,
                    Type = LessonType.Video,
                    IsPreview = false,
                    Content = "Tailwind darkMode: 'class' konfiqurasiyası və FOUC qarşısının alınması."
                });

                context.Modules.Add(mod);
                await context.SaveChangesAsync();
            }

            // 7. Kurs 3 üçün Modul və Dərslər
            if (!await context.Modules.AnyAsync(m => m.CourseId == course3.Id))
            {
                var mod = new Module
                {
                    CourseId = course3.Id,
                    Title = "Modul 1: Google Gemini API və Sokratik Tədris",
                    Description = "Süni intellekt köməkçisi və RAG arxitekturası",
                    OrderIndex = 1
                };

                mod.Lessons.Add(new Lesson
                {
                    Title = "1. Gemini API ilə dialoq mühərriki və RAG arxitekturası",
                    OrderIndex = 1,
                    Type = LessonType.Video,
                    IsPreview = true,
                    Content = "Google Gemini API vasitəsilə dərslik kontekstinin LLM-ə ötürülməsi."
                });

                mod.Lessons.Add(new Lesson
                {
                    Title = "2. Sokratik Mentor və Tələbə Düşünmə Alqoritmləri",
                    OrderIndex = 2,
                    Type = LessonType.Video,
                    IsPreview = false,
                    Content = "Birbaşa cavab vermək əvəzinə tələbəyə istiqamətləndirici ipucu vermək sənəti."
                });

                context.Modules.Add(mod);
                await context.SaveChangesAsync();
            }

            // 8. Tələbələrin Qeydiyyatları (Enrollments)
            await EnsureEnrollmentAsync(context, course1.Id, studentAytac.Id, 100.0, true);
            await EnsureEnrollmentAsync(context, course2.Id, studentAytac.Id, 45.0, false);
            await EnsureEnrollmentAsync(context, course1.Id, studentLeyla.Id, 85.0, false);
            await EnsureEnrollmentAsync(context, course2.Id, studentLeyla.Id, 100.0, true);
            await EnsureEnrollmentAsync(context, course1.Id, studentAli.Id, 40.0, false);
            await context.SaveChangesAsync();

            // 8.1 Hər 2-3 dərsdən sonra bölmə quizi (keçid 60%, limitsiz cəhd) və demo tərəqqisinə uyğun keçilmiş cəhdlər
            await SeedExtraLessons.EnsureAsync(context);
            await SeedExtraLessons.MarkCompletedForFinishedEnrollmentsAsync(context, new[] { studentAytac.Id, studentLeyla.Id, studentAli.Id });
            await SeedQuizCatalog.EnsureAsync(context);
            await SeedQuizCatalog.EnsureDemoAttemptsAsync(context, new[] { studentAytac.Id, studentLeyla.Id, studentAli.Id });
            await EnsureCourseQuizAttemptsAsync(context, course1.Id, studentLeyla.Id, scorePercentage: 60);

            // 9. Dərs Qeydləri (Smart Timestamp Notes)
            var firstLesson = await context.Lessons.FirstOrDefaultAsync(l => l.Module!.CourseId == course1.Id);
            if (firstLesson != null)
            {
                if (!await context.LessonNotes.AnyAsync(n => n.StudentId == studentAytac.Id && n.LessonId == firstLesson.Id))
                {
                    context.LessonNotes.AddRange(
                        new LessonNote
                        {
                            LessonId = firstLesson.Id,
                            StudentId = studentAytac.Id,
                            PositionSeconds = 45,
                            NoteText = "Domain qatı heç bir xarici paketdən asılı olmamalıdır (POCO qaydası)."
                        },
                        new LessonNote
                        {
                            LessonId = firstLesson.Id,
                            StudentId = studentAytac.Id,
                            PositionSeconds = 125,
                            NoteText = "Dependency Inversion prinsipinə görə yüksək səviyyəli modullar aşağı səviyyəli modullardan asılı olmamalıdır."
                        }
                    );
                }
            }

            // 10. Qamifikasiya: Streaks və XP
            await EnsureUserStreakAsync(context, studentLeyla.Id, streak: 7, longest: 7, xp: 210);
            await EnsureUserStreakAsync(context, studentAytac.Id, streak: 5, longest: 5, xp: 140);
            await EnsureUserStreakAsync(context, studentAli.Id, streak: 3, longest: 3, xp: 75);

            // 11. Qamifikasiya: Nailiyyət Nişanları (Badges)
            await EnsureUserBadgeAsync(context, studentAytac.Id, "FIRST_LESSON", "İlk Addım", "İlk dərsi uğurla tamamladınız", "rocket-launch");
            await EnsureUserBadgeAsync(context, studentAytac.Id, "QUIZ_MASTER", "Quiz Ustası", "Arxitektura sınağını 100% nəticə ilə keçdiniz", "trophy");
            await EnsureUserBadgeAsync(context, studentAytac.Id, "GRADUATE", "Rəsmi Məzun", "Kursu 100% bitirib təsdiqli diplom qazandınız", "academic-cap");

            await EnsureUserBadgeAsync(context, studentLeyla.Id, "FIRST_LESSON", "İlk Addım", "İlk dərsi uğurla tamamladınız", "rocket-launch");
            await EnsureUserBadgeAsync(context, studentLeyla.Id, "STREAK_7", "7 Gün Fasiləsiz", "7 gün ardıcıl olaraq dərs oxudunuz", "fire");

            await EnsureUserBadgeAsync(context, studentAli.Id, "FIRST_LESSON", "İlk Addım", "İlk dərsi uğurla tamamladınız", "rocket-launch");

            // 12. Rəsmi Sertifikat (Aytac Fətəliyeva üçün - 100% bitirdiyi üçün)
            const string certCode = "PRAGMA-2026-CSHR-7X9B1";
            if (!await context.Certificates.AnyAsync(c => c.CertificateCode == certCode))
            {
                context.Certificates.Add(new Certificate
                {
                    StudentId = studentAytac.Id,
                    CourseId = course1.Id,
                    Type = Domain.Enums.CertificateType.Diploma,
                    CertificateCode = certCode,
                    VerificationCode = "c9a4498e6490439b8dc2edaaf6d5115d8ac43586",
                    StudentFullName = DemoStudentFullName,
                    CourseTitle = course1.Title,
                    GradePercentage = 100.0,
                    IssuedAtUtc = DateTime.UtcNow.AddDays(-1)
                });
            }

            // 13. Kohortların və Dərs Cədvəllərinin Seeding-i (Stage 2)
            await SeedCohortsAsync(context, teacherUser, instructorUser, studentAytac, studentLeyla, studentAli, course2, course1);
            await SyncDemoStudentCertificatesAsync(context, studentAytac.Id);
            await SeedLiveDemoAsync(context, userManager, defaultPass, course1, logger);

            // 13.1 Elanların Seeding-i (Mərhələ 4 / Demo)
            await SeedAnnouncementsAsync(context, adminUser, teacherUser, course2, course1);

            // 13.2 Kurs reytinqləri və rəyləri (F7) — aytac@ Frontend kursuna demo zamanı özü rəy yazır
            await SeedReviewsAsync(context, new[]
            {
                (course1.Id, studentAytac.Id, 5, "Onion Architecture mövzusu çox aydın izah olunub, praktiki tapşırıqlar real layihəyə hazırlayır."),
                (course1.Id, studentLeyla.Id, 4, "Dərslər strukturlu və ardıcıldır. QuestPDF hissəsinə bir az daha çox nümunə əlavə oluna bilər."),
                (course1.Id, studentAli.Id, 4, "DI və qatların ayrılması bölməsi mənim üçün ən faydalı hissə oldu."),
                (course2.Id, studentLeyla.Id, 5, "Alpine.js və Tailwind ilə qısa müddətdə tam interfeys qurmağı öyrəndim.")
            });

            // 13.25 Əlavə real adlı demo tələbələr (kurs tərəqqisi, XP, rəylər)
            await SeedRosterStudentsAsync(context, userManager, defaultPass, new[] { course1, course2, course3 }, logger);

            // 13.3 Dərs videoları və canlı dərs arxivləri (yoxlanılmış YouTube linkləri)
            await SeedVideoCatalog.EnsureAsync(context);

            // 14. Çoxdilli tərcümələrin doldurulması (Kateqoriyalar və Kurslar üçün AZ, EN, RU)
            await SeedMultilingualTranslationsAsync(context);

            await context.SaveChangesAsync();
            logger.LogInformation("PragmaDbSeeder: Verilənlər bazası bütün zəngin məlumatlarla (3 kurs, 5 istifadəçi, quiz, streak, sertifikat) uğurla təmin edildi.");
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string firstName,
        string lastName,
        string role,
        ILogger? logger = null)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user == null)
        {
            user = new ApplicationUser
            {
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                UserName = email,
                EmailConfirmed = true,
                ThemePreference = "system"
            };

            var createRes = await userManager.CreateAsync(user, password);
            if (!createRes.Succeeded)
            {
                logger?.LogError("PragmaDbSeeder: {Email} yaradıla bilmədi (şifrə siyasətini yoxlayın): {Errors}",
                    email, string.Join("; ", createRes.Errors.Select(e => e.Description)));
                return user;
            }
        }
        else
        {
            if (user.FirstName != firstName || user.LastName != lastName || !string.Equals(user.ThemePreference, "system", StringComparison.Ordinal))
            {
                user.FirstName = firstName;
                user.LastName = lastName;
                user.ThemePreference = "system";
                await userManager.UpdateAsync(user);
            }

            if (!await userManager.CheckPasswordAsync(user, password))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
                var resetRes = await userManager.ResetPasswordAsync(user, resetToken, password);
                if (!resetRes.Succeeded)
                {
                    logger?.LogWarning("PragmaDbSeeder: {Email} şifrəsi yenilənə bilmədi: {Errors}",
                        email, string.Join("; ", resetRes.Errors.Select(e => e.Description)));
                }
                else
                {
                    await userManager.ResetAccessFailedCountAsync(user);
                    await userManager.SetLockoutEndDateAsync(user, null);
                }
            }
            else if (string.Equals(role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)
                     && (user.AccessFailedCount > 0 || user.LockoutEnd.HasValue))
            {
                await userManager.ResetAccessFailedCountAsync(user);
                await userManager.SetLockoutEndDateAsync(user, null);
            }
        }

        if (!await userManager.IsInRoleAsync(user, role))
        {
            await userManager.AddToRoleAsync(user, role);
        }
        return user;
    }

    private static async Task<Category> EnsureCategoryAsync(
        AppDbContext context,
        string name,
        string slug,
        string description,
        string iconName,
        int sortOrder)
    {
        var category = await context.Categories.FirstOrDefaultAsync(c => c.Slug == slug);
        if (category == null)
        {
            category = new Category
            {
                Name = name,
                Slug = slug,
                Description = description,
                IconName = iconName,
                SortOrder = sortOrder
            };
            context.Categories.Add(category);
        }
        return category;
    }

    private static async Task<Course> EnsureCourseAsync(
        AppDbContext context,
        string title,
        string slug,
        string shortDesc,
        string desc,
        string thumbUrl,
        decimal price,
        bool isFree,
        CourseLevel level,
        Guid instructorId,
        Guid categoryId,
        DeliveryMode deliveryMode = DeliveryMode.SelfPaced,
        bool isPro = false)
    {
        var course = await context.Courses.FirstOrDefaultAsync(c => c.Slug == slug);
        if (course == null)
        {
            course = new Course
            {
                Title = title,
                Slug = slug,
                ShortDescription = shortDesc,
                Description = desc,
                ThumbnailUrl = thumbUrl,
                Price = price,
                IsFree = isFree,
                IsPro = isPro,
                Level = level,
                Status = CourseStatus.Published,
                DeliveryMode = deliveryMode,
                InstructorId = instructorId,
                CategoryId = categoryId,
                ApprovedAtUtc = DateTime.UtcNow
            };
            context.Courses.Add(course);
        }
        else
        {
            course.DeliveryMode = deliveryMode;
            course.IsPro = isPro;
            if (course.InstructorId != instructorId)
            {
                course.InstructorId = instructorId;
            }
        }
        return course;
    }

    private static async Task EnsureEnrollmentAsync(
        AppDbContext context,
        Guid courseId,
        Guid studentId,
        double progressPercentage,
        bool isCompleted)
    {
        var enrollment = await context.Enrollments.FirstOrDefaultAsync(e => e.CourseId == courseId && e.StudentId == studentId);
        if (enrollment == null)
        {
            enrollment = new Enrollment
            {
                CourseId = courseId,
                StudentId = studentId,
                EnrolledAtUtc = DateTime.UtcNow.AddDays(-3)
            };
            context.Enrollments.Add(enrollment);
        }

        var lessonIds = await context.Lessons
            .Where(l => l.Module!.CourseId == courseId)
            .OrderBy(l => l.Module!.OrderIndex)
            .ThenBy(l => l.OrderIndex)
            .Select(l => l.Id)
            .ToListAsync();

        if (lessonIds.Count == 0)
        {
            enrollment.ProgressPercentage = progressPercentage;
            enrollment.IsCompleted = isCompleted;
            return;
        }

        // Real tərəqqi (LessonProgress) varsa toxunmuruq: faiz LearningProgressService tərəfindən idarə olunur
        var hasLessonProgress = await context.LessonProgresses
            .IgnoreQueryFilters()
            .AnyAsync(p => p.StudentId == studentId && lessonIds.Contains(p.LessonId));
        if (hasLessonProgress)
        {
            return;
        }

        // Demo faizini real tamamlanmış dərs sətirləri ilə təmsil edirik ki, "Dərsi tamamla" faizi sıfırlamasın
        var completedCount = isCompleted
            ? lessonIds.Count
            : Math.Min(lessonIds.Count - 1, (int)Math.Round(lessonIds.Count * progressPercentage / 100.0, MidpointRounding.AwayFromZero));
        foreach (var lessonId in lessonIds.Take(Math.Max(0, completedCount)))
        {
            context.LessonProgresses.Add(new LessonProgress
            {
                StudentId = studentId,
                LessonId = lessonId,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
        }

        enrollment.ProgressPercentage = Math.Round((double)Math.Max(0, completedCount) / lessonIds.Count * 100.0, 1);
        enrollment.IsCompleted = enrollment.ProgressPercentage >= 100.0;
        enrollment.CompletedAtUtc = enrollment.IsCompleted ? enrollment.CompletedAtUtc ?? DateTime.UtcNow : null;
    }

    private static async Task EnsureUserStreakAsync(
        AppDbContext context,
        Guid userId,
        int streak,
        int longest,
        int xp)
    {
        var userStreak = await context.UserStreaks.FirstOrDefaultAsync(s => s.UserId == userId);
        if (userStreak == null)
        {
            context.UserStreaks.Add(new UserStreak
            {
                UserId = userId,
                CurrentStreak = streak,
                LongestStreak = longest,
                TotalXp = xp,
                LastActivityDateUtc = DateTime.UtcNow
            });
        }
        else
        {
            userStreak.CurrentStreak = streak;
            userStreak.LongestStreak = longest;
            userStreak.TotalXp = xp;
            userStreak.LastActivityDateUtc = DateTime.UtcNow;
        }
    }

    private static async Task EnsureUserBadgeAsync(
        AppDbContext context,
        Guid userId,
        string code,
        string name,
        string description,
        string icon)
    {
        var exists = await context.UserBadges.AnyAsync(b => b.UserId == userId && b.BadgeCode == code);
        if (!exists)
        {
            context.UserBadges.Add(new UserBadge
            {
                UserId = userId,
                BadgeCode = code,
                BadgeName = name,
                Description = description,
                IconName = icon,
                AwardedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
        }
    }

    private static async Task SeedMultilingualTranslationsAsync(AppDbContext context)
    {
        // 1. Kategoriyalar üzrə tərcümələr
        var allCategories = await context.Categories.ToListAsync();
        foreach (var cat in allCategories)
        {
            // Mövcud məlumatı az kimi miqrasiya et
            await EnsureCategoryTranslationAsync(context, cat.Id, "az", cat.Name, cat.Description);

            if (cat.Slug.Equals("frontend-ui-ux", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCategoryTranslationAsync(context, cat.Id, "en", "Frontend & UI/UX", "HTML5, Tailwind CSS, Alpine.js and modern web technologies");
                await EnsureCategoryTranslationAsync(context, cat.Id, "ru", "Фронтенд и UI/UX", "HTML5, Tailwind CSS, Alpine.js и современные веб-технологии");
            }
            else if (cat.Slug.Equals("backend-proqramlasdirma", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCategoryTranslationAsync(context, cat.Id, "en", "Backend Development", "C#, .NET 10, SQL Server and microservices architecture");
                await EnsureCategoryTranslationAsync(context, cat.Id, "ru", "Бэкенд разработка", "C#, .NET 10, SQL Server и микросервисная архитектура");
            }
            else if (cat.Slug.Equals("suni-intellekt-data", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCategoryTranslationAsync(context, cat.Id, "en", "Artificial Intelligence & Data", "Google Gemini AI, LLMs and big data analytics");
                await EnsureCategoryTranslationAsync(context, cat.Id, "ru", "Искусственный интеллект и Данные", "Google Gemini AI, LLM и аналитика больших данных");
            }
            else if (cat.Slug.Equals("kiber-tehlukesizlik-devops", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCategoryTranslationAsync(context, cat.Id, "en", "Cybersecurity & DevOps", "Docker, Kubernetes, CI/CD and cloud security");
                await EnsureCategoryTranslationAsync(context, cat.Id, "ru", "Кибербезопасность и DevOps", "Docker, Kubernetes, CI/CD и облачная безопасность");
            }
        }

        // 2. Kurslar üzrə tərcümələr
        var allCourses = await context.Courses.ToListAsync();
        foreach (var c in allCourses)
        {
            if (!c.Slug.Equals("lkjhgfd", StringComparison.OrdinalIgnoreCase))
            {
                // Mövcud məlumatı az kimi miqrasiya et
                await EnsureCourseTranslationAsync(context, c.Id, "az", c.Title, c.ShortDescription, c.Description);
            }

            if (c.Slug.Equals("csharp-14-net-10-onion-architecture", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCourseTranslationAsync(context, c.Id, "en",
                    "Modern Onion Architecture with C# 14 & .NET 10",
                    "Clean Architecture, DDD, CQRS principles and enterprise LMS platform development with SQL Server.",
                    "In this course, you will explore the advanced capabilities of the .NET 10 ecosystem, mastering Onion Architecture, JWT security, QuestPDF and ClosedXML report generation from scratch.");

                await EnsureCourseTranslationAsync(context, c.Id, "ru",
                    "Современная Onion-архитектура с C# 14 и .NET 10",
                    "Принципы Clean Architecture, DDD, CQRS и разработка масштабной LMS платформы с SQL Server.",
                    "В этом курсе вы изучите самые передовые технологии экосистемы .NET 10, построив с нуля Onion Architecture, авторизацию JWT, генерацию отчетов QuestPDF и ClosedXML.");
            }
            else if (c.Slug.Equals("modern-frontend-alpine-tailwind", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCourseTranslationAsync(context, c.Id, "en",
                    "Modern Frontend: Alpine.js, Tailwind CSS & Reactive UI",
                    "Modern SPA design, component architecture, reactive state management, and YouTube API integration.",
                    "Build sleek, responsive Dark/Light mode interfaces using lightweight yet powerful Alpine.js 3 and Tailwind CSS as a modern alternative to heavyweight frameworks.");

                await EnsureCourseTranslationAsync(context, c.Id, "ru",
                    "Современный фронтенд: Alpine.js, Tailwind CSS и реактивный UI",
                    "Современный SPA дизайн, компонентная архитектура, реактивное состояние и интеграция с YouTube API.",
                    "Создание интерфейсов с поддержкой темной и светлой тем на базе легких и мощных Alpine.js 3 и Tailwind CSS в качестве практичной альтернативы тяжелым SPA-фреймворкам.");
            }
            else if (c.Slug.Equals("generative-ai-google-gemini-integration", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCourseTranslationAsync(context, c.Id, "en",
                    "Generative AI & LLM Integration: Google Gemini API",
                    "Google Gemini API, Socratic teaching methods, Prompt Engineering, and in-LMS RAG pipeline construction.",
                    "Build an intelligent mentor module that answers student inquiries instantly and adheres to pedagogical principles using Google Gemini AI and Socratic guidance.");

                await EnsureCourseTranslationAsync(context, c.Id, "ru",
                    "Генеративный ИИ и интеграция LLM: Google Gemini API",
                    "Google Gemini API, Сократовские методы обучения, Prompt Engineering и построение RAG-системы в LMS.",
                    "Умный модуль ИИ-ментора на базе Google Gemini API для мгновенных и педагогически выверенных ответов на вопросы студентов.");
            }
            else if (c.Slug.Equals("net-10-ve-clean-architecture", StringComparison.OrdinalIgnoreCase))
            {
                await EnsureCourseTranslationAsync(context, c.Id, "en",
                    ".NET 10 & Clean Architecture",
                    "Enterprise backend development, Clean Architecture patterns, EF Core 10, and high performance APIs.",
                    "A comprehensive guide to developing resilient enterprise backends with .NET 10, adhering to Clean Architecture principles, automated testing, and scalable data layers.");

                await EnsureCourseTranslationAsync(context, c.Id, "ru",
                    ".NET 10 и Clean Architecture",
                    "Корпоративная разработка бэкенда, паттерны Clean Architecture, EF Core 10 и высокопроизводительные API.",
                    "Полное руководство по разработке надежного бэкенда на .NET 10 с соблюдением принципов чистой архитектуры, автоматизированным тестированием и масштабируемым доступом к данным.");
            }
            else if (c.Slug.Equals("lkjhgfd", StringComparison.OrdinalIgnoreCase))
            {
                // Also update the AZ translation for lkjhgfd with realistic title
                await EnsureCourseTranslationAsync(context, c.Id, "az",
                    "DevOps və Bulud İnfrastrukturu Ustad Dərsi",
                    "Docker ilə konteynerləşdirmə, Kubernetes orkestrasiyası, CI/CD avtomatlaşdırma boru xətləri və infrastruktur kod kimi.",
                    "Peşəkar DevOps təcrübələri, konteyner təhlükəsizliyi, avtomatlaşdırılmış yerləşdirmə və miqyaslanan istehsal infrastrukturu.");

                await EnsureCourseTranslationAsync(context, c.Id, "en",
                    "DevOps & Cloud Infrastructure Masterclass",
                    "Containerization with Docker, Kubernetes orchestration, CI/CD automation pipelines, and infrastructure as code.",
                    "Learn professional DevOps practices, container security, automated deployments, and scalable production infrastructure.");

                await EnsureCourseTranslationAsync(context, c.Id, "ru",
                    "Мастер-класс по DevOps и облачной инфраструктуре",
                    "Контейнеризация с Docker, оркестрация в Kubernetes, CI/CD пайплайны и инфраструктура как код.",
                    "Изучите современные практики DevOps, безопасность контейнеров, автоматизированное развертывание и масштабируемую продакшн-инфраструктуру.");
            }
        }
    }

    private static async Task EnsureCategoryTranslationAsync(
        AppDbContext context,
        Guid categoryId,
        string language,
        string name,
        string? description)
    {
        var normLang = language.Trim().ToLowerInvariant();
        var trans = context.CategoryTranslations.Local.FirstOrDefault(t => t.CategoryId == categoryId && t.Language == normLang)
            ?? await context.CategoryTranslations.FirstOrDefaultAsync(t => t.CategoryId == categoryId && t.Language == normLang);
        if (trans == null)
        {
            context.CategoryTranslations.Add(new CategoryTranslation
            {
                CategoryId = categoryId,
                Language = normLang,
                Name = name,
                Description = description
            });
        }
        else
        {
            trans.Name = name;
            trans.Description = description;
        }
    }

    private static async Task EnsureCourseTranslationAsync(
        AppDbContext context,
        Guid courseId,
        string language,
        string title,
        string? shortDesc,
        string? desc)
    {
        var normLang = language.Trim().ToLowerInvariant();
        var trans = context.CourseTranslations.Local.FirstOrDefault(t => t.CourseId == courseId && t.Language == normLang)
            ?? await context.CourseTranslations.FirstOrDefaultAsync(t => t.CourseId == courseId && t.Language == normLang);
        if (trans == null)
        {
            context.CourseTranslations.Add(new CourseTranslation
            {
                CourseId = courseId,
                Language = normLang,
                Title = title,
                ShortDescription = shortDesc,
                Description = desc
            });
        }
        else
        {
            trans.Title = title;
            trans.ShortDescription = shortDesc;
            trans.Description = desc;
        }
    }

    // Rəsmi Yekun balda cəhd edilməmiş quiz 0 sayılır; demo tələbəsinin kursdakı hər quiz üzrə cəhdi olmalıdır.
    private static async Task EnsureCourseQuizAttemptsAsync(AppDbContext context, Guid courseId, Guid studentId, double scorePercentage)
    {
        var quizzes = await context.Quizzes
            .Where(q => q.Lesson != null && q.Lesson.Module != null && q.Lesson.Module.CourseId == courseId)
            .Where(q => !context.QuizAttempts.Any(a => a.QuizId == q.Id && a.StudentId == studentId))
            .Select(q => new { q.Id, Count = q.Questions.Count, Points = q.Questions.Sum(x => x.Points) })
            .ToListAsync();
        if (quizzes.Count == 0)
            return;

        foreach (var quiz in quizzes)
        {
            context.QuizAttempts.Add(new QuizAttempt
            {
                StudentId = studentId,
                QuizId = quiz.Id,
                AttemptNumber = 1,
                TotalQuestions = quiz.Count,
                CorrectAnswers = (int)Math.Floor(quiz.Count * scorePercentage / 100),
                EarnedPoints = (int)Math.Round(quiz.Points * scorePercentage / 100, MidpointRounding.AwayFromZero),
                TotalPoints = quiz.Points,
                ScorePercentage = scorePercentage,
                IsPassed = scorePercentage >= SeedQuizCatalog.GatePassingScore,
                Status = QuizAttemptStatus.Completed,
                StartedAtUtc = DateTime.UtcNow.AddDays(-3),
                CompletedAtUtc = DateTime.UtcNow.AddDays(-3).AddMinutes(14)
            });
        }

        await context.SaveChangesAsync();
    }

    private static async Task SeedCohortsAsync(
        AppDbContext context,
        ApplicationUser teacherUser,
        ApplicationUser instructorUser,
        ApplicationUser studentAytac,
        ApplicationUser studentLeyla,
        ApplicationUser studentAli,
        Course courseFrontend,
        Course courseBackend)
    {
        // 1. FE-101: Müasir Frontend
        var cohortFe = await context.Cohorts
            .Include(c => c.Schedules)
            .Include(c => c.Enrollments)
            .FirstOrDefaultAsync(c => c.CourseId == courseFrontend.Id && c.Name == "FE-101: Müasir Frontend");

        if (cohortFe == null)
        {
            cohortFe = new Cohort
            {
                Name = "FE-101: Müasir Frontend",
                CourseId = courseFrontend.Id,
                TeacherId = teacherUser.Id,
                StartDate = DateTime.UtcNow.AddMonths(-1),
                EndDate = DateTime.UtcNow.AddMonths(2),
                TotalHours = 80.0,
                CompletedHours = 24.0,
                QuizWeight = 30m,
                MiniProjectWeight = 30m,
                FinalWeight = 40m,
                MaxAbsenceLimit = 6,
                LateToAbsenceRatio = 3,
                Status = CohortStatus.Active
            };
            context.Cohorts.Add(cohortFe);
            await context.SaveChangesAsync();

            // Schedules (I, III, V günləri: Mon, Wed, Fri)
            context.CohortSchedules.AddRange(
                new CohortSchedule { CohortId = cohortFe.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 204 / Google Meet" },
                new CohortSchedule { CohortId = cohortFe.Id, DayOfWeek = DayOfWeek.Wednesday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 204 / Google Meet" },
                new CohortSchedule { CohortId = cohortFe.Id, DayOfWeek = DayOfWeek.Friday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 204 / Google Meet" }
            );

            // Enrollments
            context.CohortEnrollments.AddRange(
                new CohortEnrollment { CohortId = cohortFe.Id, StudentId = studentAytac.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddMonths(-1) },
                new CohortEnrollment { CohortId = cohortFe.Id, StudentId = studentLeyla.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddMonths(-1) },
                new CohortEnrollment { CohortId = cohortFe.Id, StudentId = studentAli.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddMonths(-1) }
            );

            await context.SaveChangesAsync();

            // Attendance records for recent schedule day
            var pastDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2));
            while (pastDate.DayOfWeek != DayOfWeek.Monday && pastDate.DayOfWeek != DayOfWeek.Wednesday && pastDate.DayOfWeek != DayOfWeek.Friday)
            {
                pastDate = pastDate.AddDays(-1);
            }

            context.AttendanceRecords.AddRange(
                new AttendanceRecord { CohortId = cohortFe.Id, StudentId = studentAytac.Id, Date = pastDate, Status = AttendanceStatus.Present, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFe.Id, StudentId = studentLeyla.Id, Date = pastDate, Status = AttendanceStatus.Present, RecordedByUserId = teacherUser.Id }
            );

            await context.SaveChangesAsync();
        }
        else
        {
            // Mövcud bazada FE-101 tələbə qeydiyyatlarını (aytac@, leyla@, ali@) idempotent tamamla
            var feStudentIds = new[] { studentAytac.Id, studentLeyla.Id, studentAli.Id };
            var existingFeStudents = cohortFe.Enrollments.Where(e => !e.IsDeleted).Select(e => e.StudentId).ToHashSet();
            var addedFe = false;
            foreach (var sid in feStudentIds)
            {
                if (!existingFeStudents.Contains(sid))
                {
                    context.CohortEnrollments.Add(new CohortEnrollment
                    {
                        CohortId = cohortFe.Id,
                        StudentId = sid,
                        Status = CohortEnrollmentStatus.Enrolled,
                        EnrolledAtUtc = DateTime.UtcNow.AddDays(-7)
                    });
                    addedFe = true;
                }
            }
            if (addedFe)
            {
                await context.SaveChangesAsync();
            }
        }

        // FE-101 aktiv kohortu üçün mini layihə qiymət nümunəsi
        if (!await context.CohortGradeEntries.AnyAsync(g => g.CohortId == cohortFe.Id))
        {
            context.CohortGradeEntries.AddRange(
                new CohortGradeEntry
                {
                    CohortId = cohortFe.Id,
                    StudentId = studentAytac.Id,
                    ComponentType = GradeComponentType.MiniProject,
                    Score = 92.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-3),
                    Notes = "Reaktiv komponentlər və Dark/Light tema səliqəli qurulub."
                },
                new CohortGradeEntry
                {
                    CohortId = cohortFe.Id,
                    StudentId = studentLeyla.Id,
                    ComponentType = GradeComponentType.MiniProject,
                    Score = 86.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-3),
                    Notes = "Tailwind UI düzülüşü yaxşıdır, validasiya mesajları əlavə olunub."
                }
            );
            await context.SaveChangesAsync();
        }

        // FE-101, BE-102, BE-201 (Instructor) üçün gələcək planlı dərslər və köhnə dərslərin Ended edilməsi
        await EnsureCohortSeedSessionsAsync(context, cohortFe.Id, new[]
        {
            ("Reaktiv UI və Alpine.js praktiki seminarı", "pragma-fe101-reactive-ui", 1),
            ("Tailwind CSS komponent arxitekturası və mobil uyğunluq", "pragma-fe101-tailwind-ui", 3)
        });

        // 2. BE-102: .NET 10 Clean Architecture
        var cohortBe = await context.Cohorts
            .Include(c => c.Schedules)
            .Include(c => c.Enrollments)
            .FirstOrDefaultAsync(c => c.CourseId == courseBackend.Id && c.Name == "BE-102: .NET 10 Clean Architecture");

        if (cohortBe == null)
        {
            cohortBe = new Cohort
            {
                Name = "BE-102: .NET 10 Clean Architecture",
                CourseId = courseBackend.Id,
                TeacherId = teacherUser.Id,
                StartDate = DateTime.UtcNow.AddDays(-14),
                EndDate = DateTime.UtcNow.AddMonths(3),
                TotalHours = 100.0,
                CompletedHours = 12.0,
                QuizWeight = 30m,
                MiniProjectWeight = 30m,
                FinalWeight = 40m,
                MaxAbsenceLimit = 6,
                LateToAbsenceRatio = 3,
                Status = CohortStatus.Active
            };
            context.Cohorts.Add(cohortBe);
            await context.SaveChangesAsync();

            // Schedules (II, IV, VI günləri: Tue, Thu, Sat)
            context.CohortSchedules.AddRange(
                new CohortSchedule { CohortId = cohortBe.Id, DayOfWeek = DayOfWeek.Tuesday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 305 / Jitsi" },
                new CohortSchedule { CohortId = cohortBe.Id, DayOfWeek = DayOfWeek.Thursday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 305 / Jitsi" },
                new CohortSchedule { CohortId = cohortBe.Id, DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeSpan(11, 0, 0), EndTime = new TimeSpan(13, 0, 0), RoomOrMeetingUrl = "Otaq 305 / Jitsi" }
            );

            // Enrollments
            context.CohortEnrollments.AddRange(
                new CohortEnrollment { CohortId = cohortBe.Id, StudentId = studentAytac.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddDays(-14) },
                new CohortEnrollment { CohortId = cohortBe.Id, StudentId = studentLeyla.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddDays(-14) }
            );

            await context.SaveChangesAsync();
        }

        await EnsureCohortSeedSessionsAsync(context, cohortBe.Id, new[]
        {
            ("Clean Architecture və CQRS sual-cavab seminarı", "pragma-be102-clean-arch", 2),
            ("EF Core 10 performans və indeksləmə praktikası", "pragma-be102-efcore", 4)
        });

        // 2.5 BE-201: Enterprise .NET & Mikroservislər (Instructor kohortu - aytac@ burada yoxdur)
        var cohortInstructor = await context.Cohorts
            .Include(c => c.Enrollments)
            .FirstOrDefaultAsync(c => c.CourseId == courseBackend.Id && c.Name == "BE-201: Enterprise .NET & Mikroservislər");

        if (cohortInstructor == null)
        {
            cohortInstructor = new Cohort
            {
                Name = "BE-201: Enterprise .NET & Mikroservislər",
                CourseId = courseBackend.Id,
                TeacherId = instructorUser.Id,
                StartDate = DateTime.UtcNow.AddDays(-10),
                EndDate = DateTime.UtcNow.AddMonths(3),
                TotalHours = 90.0,
                CompletedHours = 10.0,
                QuizWeight = 30m,
                MiniProjectWeight = 30m,
                FinalWeight = 40m,
                MaxAbsenceLimit = 6,
                LateToAbsenceRatio = 3,
                Status = CohortStatus.Active
            };
            context.Cohorts.Add(cohortInstructor);
            await context.SaveChangesAsync();

            context.CohortSchedules.AddRange(
                new CohortSchedule { CohortId = cohortInstructor.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(20, 0, 0), EndTime = new TimeSpan(22, 0, 0), RoomOrMeetingUrl = "Otaq 308" },
                new CohortSchedule { CohortId = cohortInstructor.Id, DayOfWeek = DayOfWeek.Thursday, StartTime = new TimeSpan(20, 0, 0), EndTime = new TimeSpan(22, 0, 0), RoomOrMeetingUrl = "Otaq 308" }
            );

            context.CohortEnrollments.Add(
                new CohortEnrollment { CohortId = cohortInstructor.Id, StudentId = studentLeyla.Id, Status = CohortEnrollmentStatus.Enrolled, EnrolledAtUtc = DateTime.UtcNow.AddDays(-10) }
            );
            await context.SaveChangesAsync();
        }

        await EnsureCohortSeedSessionsAsync(context, cohortInstructor.Id, new[]
        {
            ("Mikroservis arxitekturası və API Gateway seminarı", "pragma-be201-microservices", 2),
            ("Observability, OpenTelemetry və Docker deploy", "pragma-be201-observability", 5)
        });

        // 3. CS-2026-FINAL: Code Academy Final Layihə Kohortu (Finished)
        var cohortFinal = await context.Cohorts
            .Include(c => c.Schedules)
            .Include(c => c.Enrollments)
            .FirstOrDefaultAsync(c => c.CourseId == courseBackend.Id && c.Name == "CS-2026-FINAL");

        if (cohortFinal == null)
        {
            cohortFinal = new Cohort
            {
                Name = "CS-2026-FINAL",
                CourseId = courseBackend.Id,
                TeacherId = teacherUser.Id,
                StartDate = DateTime.UtcNow.AddMonths(-3),
                EndDate = DateTime.UtcNow.AddDays(-7),
                FinalDeadlineUtc = DateTime.UtcNow.AddDays(-7),
                TotalHours = 120.0,
                CompletedHours = 120.0,
                QuizWeight = 30m,
                MiniProjectWeight = 30m,
                FinalWeight = 40m,
                MaxAbsenceLimit = 6,
                LateToAbsenceRatio = 3,
                Status = CohortStatus.Finished
            };
            context.Cohorts.Add(cohortFinal);
            await context.SaveChangesAsync();

            // Schedules (I, III, V günləri: Mon, Wed, Fri)
            context.CohortSchedules.AddRange(
                new CohortSchedule { CohortId = cohortFinal.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 401 / Google Meet" },
                new CohortSchedule { CohortId = cohortFinal.Id, DayOfWeek = DayOfWeek.Wednesday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 401 / Google Meet" },
                new CohortSchedule { CohortId = cohortFinal.Id, DayOfWeek = DayOfWeek.Friday, StartTime = new TimeSpan(19, 0, 0), EndTime = new TimeSpan(21, 0, 0), RoomOrMeetingUrl = "Otaq 401 / Google Meet" }
            );

            // Enrollments (Aytac: Completed/Diploma 90.5, Leyla: Completed/Attendance 61.5, Ali: Dropped 7 absences)
            context.CohortEnrollments.AddRange(
                new CohortEnrollment
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAytac.Id,
                    Status = CohortEnrollmentStatus.Completed,
                    OfficialFinalScore = 90.5m,
                    IsProvisional = false,
                    HasAbsenceWarning = false,
                    FinalNotSubmitted = false,
                    EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3),
                    CompletedAtUtc = DateTime.UtcNow.AddDays(-7)
                },
                new CohortEnrollment
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentLeyla.Id,
                    Status = CohortEnrollmentStatus.Completed,
                    OfficialFinalScore = 61.5m,
                    IsProvisional = false,
                    HasAbsenceWarning = false,
                    FinalNotSubmitted = false,
                    EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3),
                    CompletedAtUtc = DateTime.UtcNow.AddDays(-7)
                },
                new CohortEnrollment
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAli.Id,
                    Status = CohortEnrollmentStatus.Dropped,
                    OfficialFinalScore = 40.0m,
                    IsProvisional = false,
                    HasAbsenceWarning = true,
                    FinalNotSubmitted = true,
                    EnrolledAtUtc = DateTime.UtcNow.AddMonths(-3),
                    DroppedAtUtc = DateTime.UtcNow.AddDays(-10),
                    DroppedReason = "Davamiyyət limitini (6 qayıb) aşdığı üçün qrupdan xaric edildi."
                }
            );

            await context.SaveChangesAsync();

            // Final Submissions
            context.FinalSubmissions.AddRange(
                new FinalSubmission
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAytac.Id,
                    Url = "https://github.com/aytac-fataliyeva/pragma-lms-final",
                    SubmittedAtUtc = DateTime.UtcNow.AddDays(-10)
                },
                new FinalSubmission
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentLeyla.Id,
                    Url = "https://github.com/leyla/pragma-lms-final",
                    SubmittedAtUtc = DateTime.UtcNow.AddDays(-10)
                }
            );

            // Cohort Grade Entries (30/30/40)
            context.CohortGradeEntries.AddRange(
                new CohortGradeEntry
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAytac.Id,
                    ComponentType = GradeComponentType.MiniProject,
                    Score = 85.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-15),
                    Notes = "Əla arxitektura strukturu və DDD prinsipləri."
                },
                new CohortGradeEntry
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAytac.Id,
                    ComponentType = GradeComponentType.Final,
                    Score = 95.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-7),
                    Notes = "Möhtəşəm Code Academy final layihəsi."
                },
                new CohortGradeEntry
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentLeyla.Id,
                    ComponentType = GradeComponentType.MiniProject,
                    Score = 65.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-15),
                    Notes = "Yaxşı nəticə, lakin validasiyalar gücləndirilməlidir."
                },
                new CohortGradeEntry
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentLeyla.Id,
                    ComponentType = GradeComponentType.Final,
                    Score = 60.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-7),
                    Notes = "Tələblər yerinə yetirildi, lakin bəzi testlər çatışmır."
                },
                new CohortGradeEntry
                {
                    CohortId = cohortFinal.Id,
                    StudentId = studentAli.Id,
                    ComponentType = GradeComponentType.MiniProject,
                    Score = 40.0m,
                    GradedByTeacherId = teacherUser.Id,
                    GradedAtUtc = DateTime.UtcNow.AddDays(-15),
                    Notes = "Yarımçıq icra."
                }
            );

            // Attendance records:
            // Aytac: 1 Absent, 2 Late => total absence = 1 + 2/3 = 1 (limit 6)
            // Leyla: 2 Absent, 3 Late => total absence = 2 + 3/3 = 3 (limit 6)
            // Ali: 5 Absent, 6 Late => total absence = 5 + 6/3 = 7 (limit 6 aşıldı -> Dropped!)
            context.AttendanceRecords.AddRange(
                // Aytac
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAytac.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-20)), Status = AttendanceStatus.Present, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAytac.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-18)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAytac.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-16)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAytac.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-14)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },

                // Leyla
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-20)), Status = AttendanceStatus.Present, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-18)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-16)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-14)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-12)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentLeyla.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },

                // Ali (5 absent, 6 late)
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-28)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-26)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-24)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-22)), Status = AttendanceStatus.Absent, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-20)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-18)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-16)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-14)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-12)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id },
                new AttendanceRecord { CohortId = cohortFinal.Id, StudentId = studentAli.Id, Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)), Status = AttendanceStatus.Late, RecordedByUserId = teacherUser.Id }
            );

            // Certificates for CS-2026-FINAL:
            // Aytac: Diploma (93.5 >= 70)
            const string diplomaCode = "PRAGMA-DIPLOMA-2026";
            if (!await context.Certificates.AnyAsync(c => c.CertificateCode == diplomaCode))
            {
                context.Certificates.Add(new Certificate
                {
                    StudentId = studentAytac.Id,
                    CourseId = courseBackend.Id,
                    CohortId = cohortFinal.Id,
                    Type = CertificateType.Diploma,
                    CertificateCode = diplomaCode,
                    VerificationCode = DemoDiplomaVerificationCode,
                    StudentFullName = DemoStudentFullName,
                    CourseTitle = courseBackend.Title,
                    GradePercentage = 93.5,
                    IssuedAtUtc = DateTime.UtcNow.AddDays(-7)
                });
            }

            // Leyla: Attendance (61.5 < 70)
            const string attendCode = "PRAGMA-ATTEND-2026";
            if (!await context.Certificates.AnyAsync(c => c.CertificateCode == attendCode))
            {
                context.Certificates.Add(new Certificate
                {
                    StudentId = studentLeyla.Id,
                    CourseId = courseBackend.Id,
                    CohortId = cohortFinal.Id,
                    Type = CertificateType.Attendance,
                    CertificateCode = attendCode,
                    VerificationCode = "attend-leyla-2026-verified",
                    StudentFullName = "Leyla Qasımova",
                    CourseTitle = courseBackend.Title,
                    GradePercentage = 61.5,
                    IssuedAtUtc = DateTime.UtcNow.AddDays(-7)
                });
            }

            // Live Sessions for CS-2026-FINAL (Video arxivləri ilə)
            context.LiveSessions.AddRange(
                new LiveSession
                {
                    CohortId = cohortFinal.Id,
                    Title = "Onion Architecture və Clean Code seminarı",
                    ScheduledStartUtc = DateTime.UtcNow.AddMonths(-2),
                    DurationMinutes = 90,
                    Status = LiveSessionStatus.Ended,
                    RoomName = "pragma-cs2026-onion-intro",
                },
                new LiveSession
                {
                    CohortId = cohortFinal.Id,
                    Title = "Final layihə təqdimatı və kod analizi",
                    ScheduledStartUtc = DateTime.UtcNow.AddDays(-10),
                    DurationMinutes = 120,
                    Status = LiveSessionStatus.Ended,
                    RoomName = "pragma-cs2026-final-defense",
                }
            );

            await context.SaveChangesAsync();
        }

        await EnsureCohortSeedSessionsAsync(context, cohortFinal.Id, Array.Empty<(string Title, string RoomName, int DaysAhead)>());
    }

    public const string LiveDemoTeacherEmail = "live.teacher@pragma.edu.az";
    public const string LiveDemoStudentEmail = "xanimana@pragma.edu.az";
    public const string LiveDemoCohortName = "LIVE-DEMO: Canlı dərs yoxlaması";
    public const string LiveDemoRoomName = "pragma-live-demo";
    public static readonly TimeSpan LiveDemoLeadTime = TimeSpan.FromMinutes(10);

    private static async Task SeedLiveDemoAsync(
        AppDbContext context,
        UserManager<ApplicationUser> userManager,
        string defaultPassword,
        Course cohortCourse,
        ILogger logger)
    {
        var teacher = await EnsureUserAsync(userManager, LiveDemoTeacherEmail, defaultPassword, "Müəllim", string.Empty, UserRoles.Teacher, logger);
        var student = await EnsureUserAsync(userManager, LiveDemoStudentEmail, defaultPassword, "Xanımana", "Babayeva", UserRoles.Student, logger);
        if (string.IsNullOrEmpty(teacher.SecurityStamp) || string.IsNullOrEmpty(student.SecurityStamp))
        {
            logger.LogError("PragmaDbSeeder: canlı dərs demo hesabları yaradıla bilmədi.");
            return;
        }

        var now = DateTime.UtcNow;
        var cohort = await context.Cohorts.FirstOrDefaultAsync(c => c.Name == LiveDemoCohortName);
        if (cohort == null)
        {
            cohort = new Cohort
            {
                Name = LiveDemoCohortName,
                CourseId = cohortCourse.Id,
                TeacherId = teacher.Id,
                StartDate = now.AddDays(-7),
                EndDate = now.AddMonths(2),
                TotalHours = 40.0,
                Status = CohortStatus.Active
            };
            context.Cohorts.Add(cohort);
        }
        else
        {
            cohort.TeacherId = teacher.Id;
            cohort.Status = CohortStatus.Active;
            cohort.MarkUpdated();
        }
        await context.SaveChangesAsync();

        if (!await context.CohortEnrollments.AnyAsync(e => e.CohortId == cohort.Id && e.StudentId == student.Id))
            context.CohortEnrollments.Add(new CohortEnrollment { CohortId = cohort.Id, StudentId = student.Id, Status = CohortEnrollmentStatus.Enrolled });
        if (!await context.Enrollments.AnyAsync(e => e.CourseId == cohortCourse.Id && e.StudentId == student.Id))
            context.Enrollments.Add(new Enrollment { CourseId = cohortCourse.Id, StudentId = student.Id });

        var start = now.Add(LiveDemoLeadTime);
        var bakuStart = TimeZoneInfo.ConvertTimeFromUtc(start, FinalDeadlineHelper.BakuTimeZone);
        var schedule = await context.CohortSchedules.FirstOrDefaultAsync(s => s.CohortId == cohort.Id);
        if (schedule == null)
        {
            schedule = new CohortSchedule { CohortId = cohort.Id, RoomOrMeetingUrl = $"https://meet.jit.si/{LiveDemoRoomName}" };
            context.CohortSchedules.Add(schedule);
        }
        schedule.DayOfWeek = bakuStart.DayOfWeek;
        schedule.StartTime = new TimeSpan(bakuStart.Hour, bakuStart.Minute, 0);
        var endTime = schedule.StartTime.Add(TimeSpan.FromMinutes(90));
        schedule.EndTime = endTime.TotalHours < 24 ? endTime : new TimeSpan(23, 59, 0);

        var session = await context.LiveSessions.FirstOrDefaultAsync(s => s.CohortId == cohort.Id && s.RoomName == LiveDemoRoomName);
        if (session == null)
        {
            session = new LiveSession { CohortId = cohort.Id, RoomName = LiveDemoRoomName };
            context.LiveSessions.Add(session);
        }
        session.Title = "Canlı dərs demo: Jitsi + davamiyyət";
        session.ScheduledStartUtc = start;
        session.DurationMinutes = 90;
        session.Status = LiveSessionStatus.Scheduled;
        session.IsInstant = false;
        session.StartedAtUtc = null;
        session.EndedAtUtc = null;
        session.LastHeartbeatUtc = null;
        session.MeetingUrl = $"https://meet.jit.si/{LiveDemoRoomName}";
        session.MarkUpdated();

        await context.SaveChangesAsync();
    }

    private static async Task EnsureCohortSeedSessionsAsync(
        AppDbContext context,
        Guid cohortId,
        IReadOnlyList<(string Title, string RoomName, int DaysAhead)> desiredFutureSessions)
    {
        var now = DateTime.UtcNow;
        var existingSessions = await context.LiveSessions
            .Where(ls => ls.CohortId == cohortId && !ls.IsDeleted)
            .ToListAsync();

        var changed = false;

        // Keçmişdə qalmış köhnə Scheduled seed dərslərini Ended et
        foreach (var s in existingSessions)
        {
            if (s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc < now)
            {
                s.Status = LiveSessionStatus.Ended;
                s.EndedAtUtc ??= s.ScheduledStartUtc.AddMinutes(s.DurationMinutes > 0 ? s.DurationMinutes : 90);
                changed = true;
            }
        }

        // Yalnız aktiv kohortlar üçün 1-2 gələcək planlı dərs təmin et (heç vaxt Live yaratma)
        if (desiredFutureSessions.Count > 0)
        {
            var futureCount = existingSessions.Count(s => s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc > now);
            foreach (var (title, roomName, daysAhead) in desiredFutureSessions)
            {
                if (futureCount >= 2) break;
                if (existingSessions.Any(s => s.Title == title && s.Status == LiveSessionStatus.Scheduled && s.ScheduledStartUtc > now))
                {
                    continue;
                }
                context.LiveSessions.Add(new LiveSession
                {
                    CohortId = cohortId,
                    Title = title,
                    ScheduledStartUtc = now.AddDays(daysAhead),
                    DurationMinutes = 90,
                    Status = LiveSessionStatus.Scheduled,
                    RoomName = roomName,
                    MeetingUrl = $"https://meet.jit.si/{roomName}"
                });
                futureCount++;
                changed = true;
            }
        }

        if (changed)
        {
            await context.SaveChangesAsync();
        }
    }

    private static async Task SeedReviewsAsync(
        AppDbContext context,
        IReadOnlyList<(Guid CourseId, Guid StudentId, int Rating, string Comment)> reviews)
    {
        var added = false;
        foreach (var (courseId, studentId, rating, comment) in reviews)
        {
            var exists = await context.Reviews
                .IgnoreQueryFilters()
                .AnyAsync(r => r.CourseId == courseId && r.StudentId == studentId);
            if (exists) continue;

            context.Reviews.Add(new Review { CourseId = courseId, StudentId = studentId, Rating = rating, Comment = comment });
            added = true;
        }

        if (added)
        {
            await context.SaveChangesAsync();
        }
    }

    private static async Task SeedAnnouncementsAsync(
        AppDbContext context,
        ApplicationUser adminUser,
        ApplicationUser teacherUser,
        Course courseFrontend,
        Course courseBackend)
    {
        var cohortFe = await context.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CourseId == courseFrontend.Id && c.Name == "FE-101: Müasir Frontend");
        var cohortBe = await context.Cohorts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CourseId == courseBackend.Id && c.Name == "BE-102: .NET 10 Clean Architecture");

        var globalAuthorId = await context.Users.AnyAsync(u => u.Id == adminUser.Id)
            ? adminUser.Id
            : teacherUser.Id;
        if (!await context.Users.AnyAsync(u => u.Id == globalAuthorId))
        {
            return;
        }

        var seeds = new List<(string Title, string Content, Guid AuthorId, Guid? CohortId, bool IsPinned)>
        {
            (
                "Final Layihə Müdafiəsi və Təqvim Yeniliyi",
                "Hörmətli tələbələr, Code Academy Final Layihə müdafiəsi 30 Noyabr tarixində keçiriləcək. Xahiş edirik final təqdimat linklərinizi vaxtında göndərin.",
                globalAuthorId,
                null,
                true
            )
        };

        if (cohortFe != null)
        {
            seeds.Add((
                "FE-101: Sabahkı Canlı Seminar Xatırlatması",
                "Reaktiv UI və Alpine.js praktik seminarı cədvələ uyğun saat 19:00-da başlayacaq. Canlı dərs bölməsindən qoşula bilərsiniz.",
                teacherUser.Id,
                cohortFe.Id,
                false
            ));
        }

        if (cohortBe != null)
        {
            seeds.Add((
                "BE-102: Mini Layihə Yoxlaması",
                "Onion Architecture və FluentValidation tapşırıqlarının yoxlanılması bu həftə tamamlanacaq.",
                teacherUser.Id,
                cohortBe.Id,
                false
            ));
        }

        var added = false;
        foreach (var s in seeds)
        {
            var exists = await context.Announcements.AnyAsync(a => a.Title == s.Title && a.CohortId == s.CohortId);
            if (!exists)
            {
                context.Announcements.Add(new Announcement
                {
                    Title = s.Title,
                    Content = s.Content,
                    AuthorId = s.AuthorId,
                    CohortId = s.CohortId,
                    IsPinned = s.IsPinned
                });
                added = true;
            }
        }

        if (added)
        {
            await context.SaveChangesAsync();
        }
    }
}