using Pragma.Application.Contracts;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;

namespace Pragma.Application.Services;

public class CertificateEligibilityPolicy : ICertificateEligibilityPolicy
{
    public const double SelfPacedCompletionThreshold = 99.0;
    public const string LessonsRequiredCode = "Certificate.NotEligible";
    public const string QuizzesRequiredCode = "Certificate.QuizzesRequired";

    public SelfPacedEligibilityEvaluation EvaluateSelfPaced(
        double progressPercentage,
        bool isEnrollmentCompleted,
        int passedQuizzes,
        int totalQuizzes)
    {
        if (!isEnrollmentCompleted && progressPercentage < SelfPacedCompletionThreshold)
            return new SelfPacedEligibilityEvaluation(CertificateEligibilityResult.Pending, LessonsRequiredCode,
                "Sertifikat əldə etmək üçün bütün dərsləri 100% tamamlamalısınız.");

        if (passedQuizzes < totalQuizzes)
            return new SelfPacedEligibilityEvaluation(CertificateEligibilityResult.Pending, QuizzesRequiredCode,
                $"Sertifikat üçün kursdakı bütün quizləri keçid balı ilə keçməlisiniz ({passedQuizzes}/{totalQuizzes}).");

        return new SelfPacedEligibilityEvaluation(CertificateEligibilityResult.Diploma, null,
            "Bütün dərslər tamamlanıb və bütün quizlər keçilib: kurs tamamlama sertifikatı verilir.");
    }

    public CertificateEligibilityEvaluation Evaluate(
        CohortEnrollment enrollment,
        decimal officialGrade,
        int totalAbsences,
        int maxAbsenceLimit,
        bool isCohortFinished)
    {
        // 1. Rəsmi yuvarlaqlaşdırma qaydası (1 onluq, MidpointRounding.AwayFromZero)
        var roundedGrade = Math.Round(officialGrade, 1, MidpointRounding.AwayFromZero);

        // 2. Kurs bitməyibsə və ya bal hələ müvəqqətidirsə -> Pending
        if (!isCohortFinished || enrollment.IsProvisional)
        {
            return new CertificateEligibilityEvaluation(
                Result: CertificateEligibilityResult.Pending,
                OfficialGrade: roundedGrade,
                TotalAbsences: totalAbsences,
                MaxAbsenceLimit: maxAbsenceLimit,
                IsProvisional: true,
                IsCohortFinished: isCohortFinished,
                Reason: "Kohort hələ tamamlanmayıb və ya yekun bal hələ müvəqqətidir (IsProvisional=true)."
            );
        }

        // 3. Qayıb sayı limiti aşıbsa və ya status Dropped-dirsə -> Denied (heç bir sertifikat verilmir)
        if (totalAbsences > maxAbsenceLimit || enrollment.Status == CohortEnrollmentStatus.Dropped)
        {
            return new CertificateEligibilityEvaluation(
                Result: CertificateEligibilityResult.Denied,
                OfficialGrade: roundedGrade,
                TotalAbsences: totalAbsences,
                MaxAbsenceLimit: maxAbsenceLimit,
                IsProvisional: false,
                IsCohortFinished: isCohortFinished,
                Reason: $"Qayıb sayı ({totalAbsences}) limiti ({maxAbsenceLimit}) aşdığı və ya tələbə qrupdan xaric edildiyi (Dropped) üçün sertifikat verilmir."
            );
        }

        // 4. Final layihə təhvil verilməyibsə -> Fəxri Diplom verilmir, amma qayıb limiti aşılmadığı üçün İştirak Sertifikatı (Attendance) verilir!
        if (enrollment.FinalNotSubmitted)
        {
            return new CertificateEligibilityEvaluation(
                Result: CertificateEligibilityResult.Attendance,
                OfficialGrade: roundedGrade,
                TotalAbsences: totalAbsences,
                MaxAbsenceLimit: maxAbsenceLimit,
                IsProvisional: false,
                IsCohortFinished: isCohortFinished,
                Reason: "Final layihə təhvil verilmədiyi üçün Fəxri Diplom verilmir, Dinləyici İştirak Sertifikatı (Attendance) verilir."
            );
        }

        // 5. Bal >= 70.0 -> Fəxri Diplom (Diploma)
        if (roundedGrade >= 70.0m)
        {
            return new CertificateEligibilityEvaluation(
                Result: CertificateEligibilityResult.Diploma,
                OfficialGrade: roundedGrade,
                TotalAbsences: totalAbsences,
                MaxAbsenceLimit: maxAbsenceLimit,
                IsProvisional: false,
                IsCohortFinished: isCohortFinished,
                Reason: $"Tələbə yekun {roundedGrade:F1} bal və {totalAbsences} qayıb ilə Fəxri Diplom (Diploma) hüququ qazanmışdır."
            );
        }

        // 6. Bal < 70.0 və Qayıb <= Limit -> Dinləyici İştirak Sertifikatı (Attendance)
        return new CertificateEligibilityEvaluation(
            Result: CertificateEligibilityResult.Attendance,
            OfficialGrade: roundedGrade,
            TotalAbsences: totalAbsences,
            MaxAbsenceLimit: maxAbsenceLimit,
            IsProvisional: false,
            IsCohortFinished: isCohortFinished,
            Reason: $"Tələbə yekun {roundedGrade:F1} bal və {totalAbsences} qayıb ilə Dərsdə İştirak Sertifikatı (Attendance) hüququ qazanmışdır."
        );
    }
}
