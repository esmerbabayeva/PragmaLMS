using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Pragma.API.Controllers;
using Pragma.Application.Contracts;
using Pragma.Application.Services;
using Pragma.Domain.Entities;
using Pragma.Domain.Enums;
using Xunit;

namespace Pragma.UnitTests;

/// <summary>
/// Mərhələ 9: Scalar OpenAPI, Controller təhlükəsizlik atributları və Müdafiə ssenarilərinin real biznes siyasəti testləri.
/// </summary>
public class Stage9ScalarDocsAndDefenseTests
{
    private readonly CertificateEligibilityPolicy _policy = new();

    [Fact]
    public void AllApiControllers_InheritFromBaseApiController_OrHaveApiControllerAttribute()
    {
        var apiAssembly = typeof(BaseApiController).Assembly;
        var controllerTypes = apiAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.Name.EndsWith("Controller"))
            .ToList();

        Assert.NotEmpty(controllerTypes);

        foreach (var type in controllerTypes)
        {
            var isApiController = type.GetCustomAttribute<ApiControllerAttribute>() != null
                               || type.BaseType == typeof(BaseApiController)
                               || (type.BaseType != null && type.BaseType.GetCustomAttribute<ApiControllerAttribute>() != null);

            Assert.True(isApiController, $"{type.Name} [ApiController] atributuna və ya BaseApiController-ə malik olmalıdır.");
        }
    }

    [Fact]
    public void SecuredControllers_HaveAuthorizeAttributeOrAuthorizedActions()
    {
        var securedControllers = new[]
        {
            typeof(AdminController),
            typeof(CohortsController),
            typeof(CertificatesController),
            typeof(GradebookController),
            typeof(TeacherController),
            typeof(SubscriptionController),
            typeof(LiveSessionsController)
        };

        foreach (var type in securedControllers)
        {
            var hasClassAuthorize = type.GetCustomAttribute<AuthorizeAttribute>() != null;
            var hasMethodAuthorize = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Any(m => m.GetCustomAttribute<AuthorizeAttribute>() != null);

            Assert.True(hasClassAuthorize || hasMethodAuthorize, $"{type.Name} üzərində və ya metodlarında [Authorize] təhlükəsizlik qaydası mövcud olmalıdır.");
        }
    }

    [Fact]
    public void CertificateEligibilityPolicy_ReturnsDiploma_WhenGradeAtLeast70AndAbsencesWithinLimit()
    {
        var enrollment = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Completed,
            IsProvisional = false,
            FinalNotSubmitted = false
        };

        var eval = _policy.Evaluate(enrollment, officialGrade: 93.5m, totalAbsences: 1, maxAbsenceLimit: 6, isCohortFinished: true);

        Assert.Equal(CertificateEligibilityResult.Diploma, eval.Result);
        Assert.Equal(93.5m, eval.OfficialGrade);
    }

    [Fact]
    public void CertificateEligibilityPolicy_ReturnsAttendance_WhenGradeBelow70AndAbsencesWithinLimit()
    {
        var enrollment = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Completed,
            IsProvisional = false,
            FinalNotSubmitted = false
        };

        var eval = _policy.Evaluate(enrollment, officialGrade: 61.5m, totalAbsences: 3, maxAbsenceLimit: 6, isCohortFinished: true);

        Assert.Equal(CertificateEligibilityResult.Attendance, eval.Result);
        Assert.Equal(61.5m, eval.OfficialGrade);
    }

    [Fact]
    public void CertificateEligibilityPolicy_ReturnsDenied_WhenAbsenceLimitExceededOrDropped()
    {
        var enrollment = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Dropped,
            IsProvisional = false,
            FinalNotSubmitted = true
        };

        var eval = _policy.Evaluate(enrollment, officialGrade: 40.0m, totalAbsences: 7, maxAbsenceLimit: 6, isCohortFinished: true);

        Assert.Equal(CertificateEligibilityResult.Denied, eval.Result);
    }

    [Fact]
    public void CertificateEligibilityPolicy_ReturnsPending_WhenProvisionalOrCohortNotFinished()
    {
        var enrollment = new CohortEnrollment
        {
            Status = CohortEnrollmentStatus.Enrolled,
            IsProvisional = true
        };

        var eval = _policy.Evaluate(enrollment, officialGrade: 88.0m, totalAbsences: 0, maxAbsenceLimit: 6, isCohortFinished: false);

        Assert.Equal(CertificateEligibilityResult.Pending, eval.Result);
        Assert.True(eval.IsProvisional);
    }

    [Fact]
    public void Cohort_DefaultWeights_SumTo100_AndDefaultAbsenceLimitsMatchPolicy()
    {
        var cohort = new Cohort();

        Assert.Equal(30m, cohort.QuizWeight);
        Assert.Equal(30m, cohort.MiniProjectWeight);
        Assert.Equal(40m, cohort.FinalWeight);
        Assert.Equal(100m, cohort.QuizWeight + cohort.MiniProjectWeight + cohort.FinalWeight);
        Assert.Equal(6, cohort.MaxAbsenceLimit);
        Assert.Equal(3, cohort.LateToAbsenceRatio);
    }
}
