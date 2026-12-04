namespace Pragma.Application.Contracts;

public interface ICertificatePublicSettings
{
    string? GetPublicBaseUrl();
    bool ShowGrade { get; }
    bool ShowFullName { get; }
}
