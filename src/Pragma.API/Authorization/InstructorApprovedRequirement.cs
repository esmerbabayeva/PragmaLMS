using Microsoft.AspNetCore.Authorization;

namespace Pragma.API.Authorization;

/// <summary>
/// Admin tərəfindən hələ təsdiqlənməmiş Instructor hesablarını idarəetmə əməliyyatlarından kənarda saxlayır.
/// </summary>
public sealed class InstructorApprovedRequirement : IAuthorizationRequirement
{
    public const string FailureCode = "InstructorPendingApproval";
    public const string FailureMessage = "Hesabınız hələ admin tərəfindən təsdiqlənməyib.";
}
