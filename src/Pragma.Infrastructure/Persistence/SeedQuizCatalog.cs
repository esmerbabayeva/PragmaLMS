using Microsoft.EntityFrameworkCore;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Infrastructure.Persistence;

/// <summary>
/// Demo kurslar üçün hazır quizlər: hər 2-3 dərsdən sonra keçid balı 60%, cəhd limiti olmayan bölmə testi.
/// İdempotentdir: dərsin artıq quizi varsa yeni quiz yaradılmır.
/// </summary>
internal static class SeedQuizCatalog
{
    public const int GatePassingScore = 60;
    public const int UnlimitedAttempts = 0;

    private sealed record SeedQuestion(string Text, string Explanation, string Correct, params string[] Wrong);

    private sealed record SeedQuiz(string CourseSlug, string LessonTitle, string Title, string Description, SeedQuestion[] Questions);

    private static readonly SeedQuiz[] Quizzes =
    {
        // C# kursunda 3 dərsdən sonra mövcud yekun quiz (4-cü dərs) bölmə testi rolunu oynayır; kohort yekun ballarını dəyişməmək üçün əlavə quiz yoxdur.
        new("modern-frontend-alpine-tailwind",
            "2. Tailwind CSS v3 ilə Dark & Light Mode Adaptasiyası",
            "Modul 1 testi: Alpine.js və Tailwind CSS",
            "Alpine.js reaktivliyi və Tailwind CSS üzrə bölmə testi. Keçid balı 60%.",
            new SeedQuestion[]
            {
                new("Alpine.js-də komponentin reaktiv vəziyyəti (state) hansı direktivlə təyin olunur?",
                    "x-data komponentin sərhədini və reaktiv məlumatını müəyyən edir.",
                    "x-data",
                    "x-bind", "x-show", "x-for"),
                new("x-show ilə x-if arasındakı əsas fərq nədir?",
                    "x-show elementi DOM-da saxlayıb display ilə gizlədir; x-if isə şərt yalan olanda elementi DOM-dan tamamilə çıxarır.",
                    "x-show elementi DOM-da saxlayıb CSS ilə gizlədir, x-if isə elementi DOM-dan çıxarır",
                    "Heç bir fərq yoxdur", "x-if yalnız siyahılar üçündür", "x-show yalnız formalarda işləyir"),
                new("Alpine.js-də x-for direktivi hansı element üzərində yazılmalıdır?",
                    "x-for və x-if direktivləri <template> elementi üzərində istifadə olunur.",
                    "<template> elementi üzərində",
                    "<body> elementi üzərində", "Yalnız <ul> elementi üzərində", "<script> elementi üzərində"),
                new("Tailwind CSS-də tünd rejim üçün üslub necə yazılır?",
                    "dark: prefiksi yalnız tünd rejim aktiv olanda tətbiq olunan sinifləri bildirir.",
                    "dark: prefiksi ilə, məsələn dark:bg-neutral-900",
                    "night: prefiksi ilə", "Ayrı CSS faylı yazmaqla", "Tailwind tünd rejimi dəstəkləmir"),
                new("Tailwind-də md:grid-cols-2 sinfi nə edir?",
                    "Responsiv prefikslər mobil-öncə işləyir: md: orta ekran ölçüsündən başlayaraq tətbiq olunur.",
                    "Orta (md) ekran ölçüsündən başlayaraq şəbəkəni 2 sütuna bölür",
                    "Yalnız mobil ekranda 2 sütun göstərir", "Elementin genişliyini 2 piksel edir", "Şəbəkəni gizlədir")
            }),
        new("generative-ai-google-gemini-integration",
            "2. Sokratik Mentor və Tələbə Düşünmə Alqoritmləri",
            "Modul 1 testi: Gemini API və Sokratik mentor",
            "Generativ AI, RAG və Sokratik tədris üzrə bölmə testi. Keçid balı 60%.",
            new SeedQuestion[]
            {
                new("RAG (Retrieval-Augmented Generation) yanaşmasının əsas ideyası nədir?",
                    "Model cavab yaratmazdan əvvəl xarici mənbədən uyğun məlumat tapılır və kontekst kimi modelə verilir.",
                    "Cavab yaratmazdan əvvəl uyğun məlumatı tapıb modelə kontekst kimi vermək",
                    "Modeli hər sorğuda yenidən öyrətmək", "Cavabları yalnız təsadüfi seçmək", "İnternet bağlantısını söndürmək"),
                new("Sokratik tədris metodunda mentor tələbəyə necə kömək edir?",
                    "Sokratik metod hazır cavab əvəzinə yönləndirici suallarla tələbənin özünün nəticəyə gəlməsini təmin edir.",
                    "Hazır cavab vermək əvəzinə istiqamətləndirici suallar və ipucları ilə düşündürür",
                    "Tapşırığın tam həllini dərhal yazır", "Tələbənin suallarını cavabsız qoyur", "Yalnız qiymət verir"),
                new("LLM-in uydurma məlumat yaratmasını (hallucination) azaltmağın effektiv yollarından biri hansıdır?",
                    "Cavabı etibarlı kontekstə əsaslandırmaq və kontekstdə olmayan məlumatı uydurmamağı tapşırmaq riski azaldır.",
                    "Cavabı etibarlı kontekstə (məs. dərs materialına) əsaslandırmaq",
                    "Daha uzun cavab tələb etmək", "Temperaturu maksimuma qaldırmaq", "Sistem təlimatını tamamilə silmək"),
                new("Gemini API açarı layihədə harada saxlanmalıdır?",
                    "Sirlər kodda və ya repoda saxlanmır; user-secrets və ya mühit dəyişənləri istifadə olunur.",
                    "Gizli konfiqurasiyada (user-secrets və ya mühit dəyişəni)",
                    "appsettings.json faylında, repoda", "Frontend JavaScript kodunda", "README faylında"),
                new("Sistem təlimatının (system prompt) rolu nədir?",
                    "System prompt modelin rolunu, davranışını və cavab sərhədlərini bütün söhbət üçün müəyyən edir.",
                    "Modelin rolunu, davranışını və cavab sərhədlərini müəyyən etmək",
                    "Şəkilləri sıxmaq", "Verilənlər bazası cədvəli yaratmaq", "İstifadəçinin şifrəsini saxlamaq")
            })
    };

    public static async Task EnsureAsync(AppDbContext context, CancellationToken ct = default)
    {
        foreach (var seed in Quizzes)
        {
            var lesson = await context.Lessons
                .Include(l => l.Quiz)
                .FirstOrDefaultAsync(l => l.Title == seed.LessonTitle && l.Module != null && l.Module.Course != null && l.Module.Course.Slug == seed.CourseSlug, ct);
            if (lesson == null || lesson.Quiz != null)
                continue;

            var quiz = new Quiz
            {
                LessonId = lesson.Id,
                Title = seed.Title,
                Description = seed.Description,
                PassingScorePercentage = GatePassingScore,
                TimeLimitMinutes = 15,
                MaxAttempts = UnlimitedAttempts
            };

            var points = 100 / seed.Questions.Length;
            for (var i = 0; i < seed.Questions.Length; i++)
            {
                var sq = seed.Questions[i];
                var question = new Question { Text = sq.Text, Points = points, OrderIndex = i + 1, Explanation = sq.Explanation };
                var options = sq.Wrong.Select(w => new AnswerOption { Text = w, IsCorrect = false }).ToList();
                options.Insert(i % (options.Count + 1), new AnswerOption { Text = sq.Correct, IsCorrect = true });
                foreach (var option in options)
                    question.Options.Add(option);
                quiz.Questions.Add(question);
            }

            context.Quizzes.Add(quiz);
        }

        // Mövcud yekun quiz də eyni ardıcıl irəliləmə qaydasına uyğunlaşdırılır
        var legacy = await context.Quizzes.Where(q => q.Title == "Onion Architecture & Clean Code Yekun Sınağı").ToListAsync(ct);
        foreach (var quiz in legacy.Where(q => q.PassingScorePercentage != GatePassingScore || q.MaxAttempts != UnlimitedAttempts))
        {
            quiz.PassingScorePercentage = GatePassingScore;
            quiz.MaxAttempts = UnlimitedAttempts;
        }

        await context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Demo tələbələrin seed ilə tamamlanmış quiz dərsləri üçün keçilmiş cəhd yaradır ki, kilid qaydası demo tərəqqisi ilə uyğun olsun.
    /// Yalnız göstərilən demo hesablarına tətbiq olunur; real istifadəçilərin məlumatına toxunmur.
    /// </summary>
    public static async Task EnsureDemoAttemptsAsync(AppDbContext context, IReadOnlyCollection<Guid> demoStudentIds, CancellationToken ct = default)
    {
        var missing = await context.LessonProgresses
            .Where(p => p.IsCompleted && !p.IsDeleted && demoStudentIds.Contains(p.StudentId))
            .Join(context.Quizzes.Where(q => !q.IsDeleted), p => p.LessonId, q => q.LessonId, (p, q) => new { p.StudentId, QuizId = q.Id })
            .Where(x => !context.QuizAttempts.Any(a => a.QuizId == x.QuizId && a.StudentId == x.StudentId && a.IsPassed))
            .ToListAsync(ct);
        if (missing.Count == 0)
            return;

        var quizIds = missing.Select(m => m.QuizId).Distinct().ToList();
        var totals = await context.Quizzes
            .Where(q => quizIds.Contains(q.Id))
            .Select(q => new { q.Id, Count = q.Questions.Count, Points = q.Questions.Sum(x => x.Points) })
            .ToDictionaryAsync(q => q.Id, ct);

        foreach (var m in missing)
        {
            var total = totals[m.QuizId];
            context.QuizAttempts.Add(new QuizAttempt
            {
                StudentId = m.StudentId,
                QuizId = m.QuizId,
                AttemptNumber = 1,
                TotalQuestions = total.Count,
                CorrectAnswers = total.Count,
                EarnedPoints = total.Points,
                TotalPoints = total.Points,
                ScorePercentage = 100,
                IsPassed = true,
                Status = QuizAttemptStatus.Completed,
                StartedAtUtc = DateTime.UtcNow.AddDays(-2),
                CompletedAtUtc = DateTime.UtcNow.AddDays(-2)
            });
        }

        await context.SaveChangesAsync(ct);
    }
}
