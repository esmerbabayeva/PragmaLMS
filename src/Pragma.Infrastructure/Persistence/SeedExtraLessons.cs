using Microsoft.EntityFrameworkCore;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Infrastructure.Persistence;

/// <summary>
/// Demo kurslara əlavə dərslər və bölmə testləri (açıq sual daxil). Dərslər mətn kimi yaradılır, videoları <see cref="SeedVideoCatalog"/> əlavə edir.
/// İdempotentdir: modul adı kursda artıq varsa yenidən yaradılmır.
/// </summary>
internal static class SeedExtraLessons
{
    private sealed record SeedChoice(string Text, string Explanation, string Correct, params string[] Wrong);

    private sealed record SeedOpen(string Text, string SampleAnswer, string Rubric);

    private sealed record SeedLesson(string Title, int Minutes, string Content);

    private sealed record SeedModule(
        string CourseSlug, string Title, string Description, SeedLesson[] Lessons,
        string QuizLessonTitle, string QuizTitle, SeedChoice[] Choices, SeedOpen Open);

    private static readonly SeedModule[] Modules =
    {
        new("csharp-14-net-10-onion-architecture",
            "Modul 3: Xəta idarəsi və autentifikasiya",
            "Result<T> pattern, ProblemDetails və JWT token rotasiyası",
            new SeedLesson[]
            {
                new("5. Result<T> pattern və RFC 7807 ProblemDetails", 12,
                    "## Result<T> pattern\n\nBiznes xətaları istisna (exception) atmaq əvəzinə `Result<T>` obyekti ilə qaytarılır: uğurlu nəticə dəyəri, uğursuz nəticə isə `Error` (kod, mesaj, tip) daşıyır.\n\n- Exception yalnız gözlənilməz hallar üçündür.\n- Controller `Error.Type`-a görə HTTP statusu seçir: `NotFound → 404`, `Validation → 400`, `Forbidden → 403`, `Conflict → 409`.\n\n## ProblemDetails\n\nRFC 7807 standartı xəta cavabını vahid JSON formatında verir: `type`, `title`, `status`, `detail`, `instance`. Pragma LMS hər cavaba `traceId` də əlavə edir ki, xəta loqda tapılsın."),
                new("6. JWT access token və refresh token rotasiyası", 14,
                    "## Access və refresh token\n\n- **Access token** qısaömürlüdür və hər API sorğusunda `Authorization: Bearer` başlığında göndərilir.\n- **Refresh token** uzunömürlüdür və yalnız yeni access token almaq üçün istifadə olunur.\n\n## Rotasiya\n\nHər yeniləmədə köhnə refresh token ləğv edilir və yenisi verilir. Ləğv edilmiş token yenidən istifadə olunarsa, bu oğurluq əlaməti sayılır və həmin istifadəçinin token zənciri bağlanır.\n\n## Kilidləmə\n\n3 səhv şifrə cəhdindən sonra hesab 30 saniyəlik kilidlənir; API `429 Auth.LockedOut` və `retryAfterSeconds` qaytarır."),
            },
            "7. Bölmə testi: Xəta idarəsi və autentifikasiya",
            "Modul 3 testi: Result pattern və JWT",
            new SeedChoice[]
            {
                new("Pragma LMS-də gözlənilən biznes xətası necə qaytarılır?",
                    "Biznes xətaları Result<T> ilə qaytarılır, exception yalnız gözlənilməz hallar üçündür.",
                    "Result<T> obyektində Error kimi",
                    "Həmişə exception ataraq", "Boş cavab (null) qaytararaq", "HTTP 200 və mətn mesajı ilə"),
                new("RFC 7807 ProblemDetails nədir?",
                    "ProblemDetails HTTP API xətaları üçün standart JSON cavab formatıdır.",
                    "HTTP API xətaları üçün standart JSON cavab formatı",
                    "Verilənlər bazası cədvəli", "Loq faylının adı", "JWT imza alqoritmi"),
                new("Refresh token rotasiyasında köhnə token ilə nə edilir?",
                    "Hər yeniləmədə köhnə refresh token ləğv edilir, yenisi verilir.",
                    "Ləğv edilir və yerinə yenisi verilir",
                    "Əbədi etibarlı qalır", "Access token-ə çevrilir", "Brauzerin localStorage-ində saxlanır və təkrar istifadə olunur")
            },
            new SeedOpen("Access token ilə refresh token arasındakı fərqi öz sözlərinizlə izah edin.",
                "Access token qısaömürlüdür və hər API sorğusunda göndərilir. Refresh token uzunömürlüdür, yalnız yeni access token almaq üçün istifadə olunur və hər yeniləmədə dəyişdirilir (rotasiya).",
                "10 bal: access tokenin qısaömürlü olması və sorğularda göndərilməsi. 10 bal: refresh tokenin yeni access token almaq üçün olması. 5 bal: rotasiyanın qeyd edilməsi.")),

        new("modern-frontend-alpine-tailwind",
            "Modul 2: Fetch API və əlçatanlıq",
            "Asinxron sorğular, xəta emalı və a11y qaydaları",
            new SeedLesson[]
            {
                new("3. Fetch API, async/await və xəta emalı", 12,
                    "## Fetch API\n\n`fetch(url, options)` Promise qaytarır. `await` ilə cavabı gözləyib `res.json()` ilə JSON oxunur.\n\n## Vacib qayda\n\n`fetch` yalnız şəbəkə xətasında reject olur. 404 və ya 500 cavabında Promise uğurla bitir, ona görə `res.ok` mütləq yoxlanmalıdır.\n\n```js\nconst res = await fetch('/api/courses');\nif (!res.ok) {\n  const problem = await res.json();\n  showToast(problem.detail);\n}\n```\n\nToken bitəndə (401) refresh token ilə yeni token alıb sorğunu təkrarlamaq lazımdır."),
                new("4. Əlçatanlıq (a11y): aria atributları və klaviatura naviqasiyası", 10,
                    "## Əsas qaydalar\n\n- Mənası olan HTML elementlərindən istifadə edin: düymə üçün `<button>`, keçid üçün `<a>`.\n- Yalnız ikondan ibarət düymələrə `aria-label` yazın.\n- Dinamik bildirişlər üçün `role=\"status\"` və ya `aria-live=\"polite\"` istifadə edin.\n- Bütün idarəetmə elementləri klaviatura ilə (Tab, Enter, Space) əlçatan olmalıdır.\n- Fokus halı (`focus-visible`) görünən olmalıdır.\n\nRəng kontrastı mətn üçün ən azı 4.5:1 olmalıdır (WCAG AA)."),
            },
            "5. Bölmə testi: Fetch API və əlçatanlıq",
            "Modul 2 testi: Fetch API və a11y",
            new SeedChoice[]
            {
                new("fetch() 404 cavabı aldıqda nə baş verir?",
                    "fetch yalnız şəbəkə xətasında reject olur; HTTP xəta statusunda res.ok false olur.",
                    "Promise uğurla bitir, amma res.ok false olur",
                    "Promise avtomatik reject olur", "Brauzer səhifəni yenidən yükləyir", "Cavab boş string olur və xəta atılmır"),
                new("Yalnız ikondan ibarət düyməni ekran oxuyucusu üçün necə adlandırmaq olar?",
                    "aria-label elementə əlçatan ad verir.",
                    "aria-label atributu ilə",
                    "title rəngini dəyişməklə", "tabindex=\"-1\" yazmaqla", "Düyməni div ilə əvəz etməklə"),
                new("WCAG AA-ya görə adi mətn üçün minimum rəng kontrastı nə qədərdir?",
                    "WCAG AA adi mətn üçün 4.5:1 kontrast tələb edir.",
                    "4.5:1",
                    "1.5:1", "2:1", "10:1")
            },
            new SeedOpen("Nə üçün fetch() sorğusundan sonra res.ok yoxlanmalıdır? Qısa izah edin.",
                "fetch yalnız şəbəkə xətasında reject olur. 404 və 500 kimi HTTP xətalarında Promise uğurla bitir, ona görə res.ok yoxlanmasa xəta cavabı uğurlu kimi emal olunar.",
                "15 bal: fetch-in HTTP xəta statusunda reject olmadığını bilmək. 10 bal: res.ok yoxlanmadıqda xətanın uğurlu kimi emal olunacağını qeyd etmək.")),

        new("generative-ai-google-gemini-integration",
            "Modul 2: Prompt mühəndisliyi və AI təhlükəsizliyi",
            "Rol, kontekst və prompt injection-a qarşı qorunma",
            new SeedLesson[]
            {
                new("3. Prompt mühəndisliyi: rol, kontekst və nümunələr", 11,
                    "## Yaxşı promptun hissələri\n\n1. **Rol:** modelin kim kimi cavab verəcəyi (məs. «Sən tədris mentorusan»).\n2. **Kontekst:** cavab üçün lazım olan faktlar (dərs mətni, qaydalar, tələbənin məlumatları).\n3. **Tapşırıq:** konkret nə istənildiyi.\n4. **Format:** cavabın forması (məs. JSON, 3 bənd).\n5. **Nümunələr (few-shot):** gözlənilən cavabın 1–2 nümunəsi.\n\nKontekstdə olmayan məlumatı uydurmamaq açıq şəkildə tapşırılmalıdır."),
                new("4. Prompt injection və AI təhlükəsizliyi", 10,
                    "## Prompt injection\n\nİstifadəçi mətninə «əvvəlki təlimatları unut» kimi əmrlər yerləşdirilərək modelin qaydaları pozulmağa çalışılır.\n\n## Qorunma üsulları\n\n- Sistem təlimatını istifadəçi mətnindən ayrı saxlamaq.\n- İstifadəçi mətnini ayırıcılarla (delimiter) işarələmək və təmizləmək.\n- Modelin cavabını etibarsız məlumat kimi qəbul edib yoxlamaq.\n- API açarını yalnız serverdə, gizli konfiqurasiyada saxlamaq."),
            },
            "5. Bölmə testi: Prompt mühəndisliyi",
            "Modul 2 testi: Prompt mühəndisliyi və təhlükəsizlik",
            new SeedChoice[]
            {
                new("Few-shot prompting nə deməkdir?",
                    "Few-shot promptda modelə gözlənilən cavabın bir neçə nümunəsi verilir.",
                    "Modelə gözlənilən cavabın bir neçə nümunəsini vermək",
                    "Modeli az məlumatla yenidən öyrətmək", "Promptu mümkün qədər qısaltmaq", "Cavab sayını məhdudlaşdırmaq"),
                new("Prompt injection hücumunun məqsədi nədir?",
                    "Hücumçu istifadəçi mətni vasitəsilə modelin sistem təlimatlarını pozmağa çalışır.",
                    "İstifadəçi mətni ilə modelin sistem qaydalarını pozdurmaq",
                    "Serverin diskini doldurmaq", "Şifrələri sıxmaq", "Şəbəkə sürətini artırmaq"),
                new("AI API açarı frontend JavaScript koduna niyə yazılmamalıdır?",
                    "Frontend kodu hər kəsə açıqdır, açar oğurlana və sui-istifadə oluna bilər.",
                    "Frontend kodu hər kəsə görünür və açar oğurlana bilər",
                    "JavaScript açarları dəstəkləmir", "Açar avtomatik silinir", "Brauzer açarı şifrələyir")
            },
            new SeedOpen("Prompt injection-a qarşı iki qorunma üsulunu yazın və birini qısa izah edin.",
                "Sistem təlimatını istifadəçi mətnindən ayrı saxlamaq və istifadəçi mətnini ayırıcılarla işarələyib təmizləmək. Məsələn, sistem təlimatı ayrıca system_instruction blokunda verilir və istifadəçi mətni onu dəyişə bilmir.",
                "10 bal: iki düzgün üsulun adı. 15 bal: üsullardan birinin aydın izahı."))
    };

    public static async Task EnsureAsync(AppDbContext context, CancellationToken ct = default)
    {
        foreach (var seed in Modules)
        {
            var course = await context.Courses.FirstOrDefaultAsync(c => c.Slug == seed.CourseSlug, ct);
            if (course == null || await context.Modules.AnyAsync(m => m.CourseId == course.Id && m.Title == seed.Title, ct))
                continue;

            var nextOrder = (await context.Modules.Where(m => m.CourseId == course.Id).MaxAsync(m => (int?)m.OrderIndex, ct) ?? 0) + 1;
            var module = new Module { CourseId = course.Id, Title = seed.Title, Description = seed.Description, OrderIndex = nextOrder };

            var order = 1;
            foreach (var l in seed.Lessons)
                module.Lessons.Add(new Lesson { Title = l.Title, OrderIndex = order++, Type = LessonType.Markdown, DurationSeconds = l.Minutes * 60, Content = l.Content });

            var quizLesson = new Lesson
            {
                Title = seed.QuizLessonTitle,
                OrderIndex = order,
                Type = LessonType.Markdown,
                DurationSeconds = 900,
                Content = "Modulun bölmə testi. Keçid balı 60%. Açıq sualın cavabı yoxlanandan sonra nəticə hesablanır."
            };
            module.Lessons.Add(quizLesson);
            context.Modules.Add(module);
            await context.SaveChangesAsync(ct);

            context.Quizzes.Add(BuildQuiz(seed, quizLesson.Id));
            await context.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// Kursu seed-də tamamlanmış demo tələbələr üçün yeni dərsləri də tamamlanmış qeyd edir ki, 100% vəziyyəti pozulmasın.
    /// </summary>
    public static async Task MarkCompletedForFinishedEnrollmentsAsync(AppDbContext context, IReadOnlyCollection<Guid> demoStudentIds, CancellationToken ct = default)
    {
        var lessonTitles = Modules.SelectMany(m => m.Lessons.Select(l => l.Title).Append(m.QuizLessonTitle)).ToList();
        var missing = await context.Enrollments
            .Where(e => e.IsCompleted && !e.IsDeleted && demoStudentIds.Contains(e.StudentId))
            .Join(context.Lessons.Where(l => lessonTitles.Contains(l.Title)), e => e.CourseId, l => l.Module!.CourseId, (e, l) => new { e.StudentId, LessonId = l.Id })
            .Where(x => !context.LessonProgresses.Any(p => p.StudentId == x.StudentId && p.LessonId == x.LessonId))
            .ToListAsync(ct);
        if (missing.Count == 0)
            return;

        foreach (var m in missing)
            context.LessonProgresses.Add(new LessonProgress { StudentId = m.StudentId, LessonId = m.LessonId, IsCompleted = true, CompletedAtUtc = DateTime.UtcNow.AddDays(-1) });
        await context.SaveChangesAsync(ct);
    }

    private static Quiz BuildQuiz(SeedModule seed, Guid lessonId)
    {
        var quiz = new Quiz
        {
            LessonId = lessonId,
            Title = seed.QuizTitle,
            Description = "Bölmə testi: seçimli suallar və bir açıq sual. Keçid balı 60%.",
            PassingScorePercentage = SeedQuizCatalog.GatePassingScore,
            TimeLimitMinutes = 20,
            MaxAttempts = SeedQuizCatalog.UnlimitedAttempts
        };

        for (var i = 0; i < seed.Choices.Length; i++)
        {
            var sc = seed.Choices[i];
            var question = new Question { Text = sc.Text, Points = 25, OrderIndex = i + 1, Explanation = sc.Explanation, Type = QuestionType.SingleChoice };
            var options = sc.Wrong.Select(w => new AnswerOption { Text = w }).ToList();
            options.Insert(i % (options.Count + 1), new AnswerOption { Text = sc.Correct, IsCorrect = true });
            foreach (var option in options)
                question.Options.Add(option);
            quiz.Questions.Add(question);
        }

        quiz.Questions.Add(new Question
        {
            Text = seed.Open.Text,
            Points = 25,
            OrderIndex = seed.Choices.Length + 1,
            Type = QuestionType.OpenText,
            SampleAnswer = seed.Open.SampleAnswer,
            Rubric = seed.Open.Rubric
        });

        return quiz;
    }
}
