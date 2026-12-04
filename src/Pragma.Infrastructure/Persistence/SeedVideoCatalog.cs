using Microsoft.EntityFrameworkCore;
using Pragma.Domain.Enums;

namespace Pragma.Infrastructure.Persistence;

/// <summary>
/// Demo dərslərin və canlı dərs arxivlərinin yoxlanılmış YouTube videoları (embed icazəli, real müddət).
/// İdempotentdir: mövcud bazada köhnə və ya səhv linkləri də yeniləyir.
/// </summary>
public static class SeedVideoCatalog
{
    public sealed record LessonVideo(string CourseSlug, string LessonTitle, string YouTubeId, int DurationSeconds)
    {
        public string Url => ToWatchUrl(YouTubeId);
    }

    public sealed record RecordingVideo(string RoomName, string YouTubeId)
    {
        public string Url => ToWatchUrl(YouTubeId);
    }

    private const string OnionCourse = "csharp-14-net-10-onion-architecture";
    private const string FrontendCourse = "modern-frontend-alpine-tailwind";
    private const string AiCourse = "generative-ai-google-gemini-integration";

    public static readonly IReadOnlyList<LessonVideo> Lessons =
    [
        new(OnionCourse, "1. Onion Architecture qatları və asılılıqların idarəsi", "QkJUd8C7-_I", 591),
        new(OnionCourse, "2. .NET 10 Yenilikləri və Dependency Injection qaydaları", "QloQ5H4i9yA", 484),
        new(OnionCourse, "3. QuestPDF ilə A4 Sertifikat və ClosedXML ilə Excel", "3qEPv-67iRg", 1021),
        new(OnionCourse, "5. Result<T> pattern və RFC 7807 ProblemDetails", "Lxa0-IW84hs", 1478),
        new(OnionCourse, "6. JWT access token və refresh token rotasiyası", "uV3ntFQ9mus", 619),

        new(FrontendCourse, "1. Alpine.js 3 ilə deklarativ DOM manipulyasiyası", "a3Cso8JDUys", 966),
        new(FrontendCourse, "2. Tailwind CSS v3 ilə Dark & Light Mode Adaptasiyası", "NxIBnvb8B7Y", 418),
        new(FrontendCourse, "3. Fetch API, async/await və xəta emalı", "Yp9KIcSKTNo", 438),
        new(FrontendCourse, "4. Əlçatanlıq (a11y): aria atributları və klaviatura naviqasiyası", "VyWRmepESoQ", 1416),

        new(AiCourse, "1. Gemini API ilə dialoq mühərriki və RAG arxitekturası", "cnqpySN1f_E", 1575),
        new(AiCourse, "2. Sokratik Mentor və Tələbə Düşünmə Alqoritmləri", "hJP5GqnTrNo", 937),
        new(AiCourse, "3. Prompt mühəndisliyi: rol, kontekst və nümunələr", "kzfG8KJR_7I", 477),
        new(AiCourse, "4. Prompt injection və AI təhlükəsizliyi", "jrHRe9lSqqA", 657)
    ];

    public static readonly IReadOnlyList<RecordingVideo> Recordings =
    [
        new("pragma-cs2026-onion-intro", "yF9SwL0p0Y0"),
        new("pragma-cs2026-final-defense", "y9Z0XYAgJbA")
    ];

    public static async Task EnsureAsync(AppDbContext context, CancellationToken ct = default)
    {
        await ApplyLessonVideosAsync(context, ct);
        await ApplyRecordingVideosAsync(context, ct);
        await context.SaveChangesAsync(ct);
    }

    private static async Task ApplyLessonVideosAsync(AppDbContext context, CancellationToken ct)
    {
        var slugs = Lessons.Select(v => v.CourseSlug).Distinct().ToList();
        var titles = Lessons.Select(v => v.LessonTitle).ToList();
        var lessons = await context.Lessons
            .Include(l => l.Module!).ThenInclude(m => m.Course)
            .Where(l => slugs.Contains(l.Module!.Course!.Slug) && titles.Contains(l.Title))
            .ToListAsync(ct);

        foreach (var lesson in lessons)
        {
            var video = Lessons.FirstOrDefault(v => v.CourseSlug == lesson.Module!.Course!.Slug && v.LessonTitle == lesson.Title);
            if (video == null || (lesson.Type == LessonType.Video && lesson.VideoUrl == video.Url && lesson.DurationSeconds == video.DurationSeconds))
                continue;

            lesson.Type = LessonType.Video;
            lesson.VideoUrl = video.Url;
            lesson.DurationSeconds = video.DurationSeconds;
        }
    }

    private static async Task ApplyRecordingVideosAsync(AppDbContext context, CancellationToken ct)
    {
        var rooms = Recordings.Select(r => r.RoomName).ToList();
        var sessions = await context.LiveSessions.Where(s => s.RoomName != null && rooms.Contains(s.RoomName)).ToListAsync(ct);

        foreach (var session in sessions)
        {
            var url = Recordings.First(r => r.RoomName == session.RoomName).Url;
            if (session.RecordingUrl != url)
                session.RecordingUrl = url;
        }
    }

    private static string ToWatchUrl(string youTubeId) => $"https://www.youtube.com/watch?v={youTubeId}";
}
