using System.Globalization;
using System.Text;
using Pragma.Domain.Enums;

namespace Pragma.Application.DTOs.AiMentor;

public record AiScheduleSlot(DayOfWeek Day, TimeSpan Start, TimeSpan End);

public record AiCohortSnapshot(
    string CohortName,
    string CourseTitle,
    CohortStatus CohortStatus,
    CohortEnrollmentStatus EnrollmentStatus,
    IReadOnlyList<AiScheduleSlot> Schedule,
    int AbsentCount,
    int LateCount,
    int ExcusedCount,
    int EffectiveAbsences,
    int MaxAbsenceLimit,
    int LateToAbsenceRatio,
    decimal QuizWeight,
    decimal MiniProjectWeight,
    decimal FinalWeight,
    decimal? QuizAverage,
    decimal? MiniProjectScore,
    decimal? FinalScore,
    decimal? OfficialScore,
    bool IsProvisional,
    DateTime? NextLiveSessionUtc);

public record AiStudentContext(string? FullName, IReadOnlyList<AiCohortSnapshot> Cohorts)
{
    public static readonly AiStudentContext Empty = new(null, []);

    public bool IsEmpty => Cohorts.Count == 0;

    public string ToPromptText()
    {
        if (IsEmpty)
            return "Tələbənin aktiv qrupu yoxdur.";

        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(FullName))
            sb.Append("Tələbə: ").AppendLine(FullName);

        foreach (var c in Cohorts)
        {
            sb.Append("- Qrup: ").Append(c.CohortName).Append(" (kurs: ").Append(c.CourseTitle)
              .Append(", qrup statusu: ").Append(c.CohortStatus).Append(", tələbə statusu: ").Append(c.EnrollmentStatus).AppendLine(")");
            sb.Append("  Cədvəl (Bakı vaxtı): ").AppendLine(FormatSchedule(c.Schedule));
            if (c.NextLiveSessionUtc.HasValue)
                sb.Append("  Növbəti canlı dərs (UTC): ").AppendLine(c.NextLiveSessionUtc.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.Append("  Davamiyyət: qayıb ").Append(c.EffectiveAbsences).Append('/').Append(c.MaxAbsenceLimit)
              .Append(" (Absent ").Append(c.AbsentCount).Append(", Late ").Append(c.LateCount)
              .Append(" [hər ").Append(c.LateToAbsenceRatio).Append(" gecikmə = 1 qayıb], Excused ").Append(c.ExcusedCount).AppendLine(")");
            sb.Append("  Çəkilər: Quiz ").Append(Format(c.QuizWeight)).Append("%, Mini layihə ").Append(Format(c.MiniProjectWeight))
              .Append("%, Final ").Append(Format(c.FinalWeight)).AppendLine("%");
            sb.Append("  Ballar: Quiz ortalaması ").Append(Format(c.QuizAverage)).Append(", Mini layihə ").Append(Format(c.MiniProjectScore))
              .Append(", Final ").Append(Format(c.FinalScore)).Append(", Yekun bal ").Append(Format(c.OfficialScore))
              .AppendLine(c.IsProvisional ? " (müvəqqəti)" : " (rəsmi)");
        }

        return sb.ToString().TrimEnd();
    }

    private static string FormatSchedule(IReadOnlyList<AiScheduleSlot> slots) =>
        slots.Count == 0
            ? "təyin olunmayıb"
            : string.Join("; ", slots.Select(s => $"{s.Day} {s.Start:hh\\:mm}–{s.End:hh\\:mm}"));

    private static string Format(decimal? value) =>
        value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "qiymətləndirilməyib";
}
