using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.UnitTests;

public class CertificateDecisionTableTests
{
    private readonly CertificateEligibilityPolicy _policy = new();

    [Theory]
    [InlineData(70.0, 6, false, true, false, CertificateEligibilityResult.Diploma)]
    [InlineData(69.94, 0, false, true, false, CertificateEligibilityResult.Attendance)]
    [InlineData(69.95, 0, false, true, false, CertificateEligibilityResult.Diploma)]
    [InlineData(95.0, 7, false, true, false, CertificateEligibilityResult.Denied)]
    [InlineData(95.0, 2, true, true, false, CertificateEligibilityResult.Denied)]
    [InlineData(95.0, 0, false, false, false, CertificateEligibilityResult.Pending)]
    [InlineData(95.0, 0, false, true, true, CertificateEligibilityResult.Pending)]
    public void Cohort_DecisionTable(double grade, int absences, bool dropped, bool finished, bool provisional, CertificateEligibilityResult expected)
    {
        var enrollment = new CohortEnrollment
        {
            Status = dropped ? CohortEnrollmentStatus.Dropped : CohortEnrollmentStatus.Enrolled,
            IsProvisional = provisional
        };

        var result = _policy.Evaluate(enrollment, (decimal)grade, absences, 6, finished);

        Assert.Equal(expected, result.Result);
    }

    [Theory]
    [InlineData(100.0, true, 3, 3, CertificateEligibilityResult.Diploma, null)]
    [InlineData(99.0, false, 0, 0, CertificateEligibilityResult.Diploma, null)]
    [InlineData(80.0, false, 3, 3, CertificateEligibilityResult.Pending, CertificateEligibilityPolicy.LessonsRequiredCode)]
    [InlineData(100.0, true, 2, 3, CertificateEligibilityResult.Pending, CertificateEligibilityPolicy.QuizzesRequiredCode)]
    [InlineData(50.0, false, 0, 3, CertificateEligibilityResult.Pending, CertificateEligibilityPolicy.LessonsRequiredCode)]
    public void SelfPaced_DecisionTable_AllLessonsAndAllQuizzesRequired(double progress, bool completed, int passed, int total, CertificateEligibilityResult expected, string? errorCode)
    {
        var result = _policy.EvaluateSelfPaced(progress, completed, passed, total);

        Assert.Equal(expected, result.Result);
        Assert.Equal(errorCode, result.ErrorCode);
    }
}
