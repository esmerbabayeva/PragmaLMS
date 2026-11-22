namespace Pragma.Application.DTOs.Auth;

/// <summary>
/// Yeni istifadəçi qeydiyyatı sorğu DTO-su.
/// İctimai qeydiyyat üçün 'ConfirmPassword' və 'Role' məcburi deyil.
/// Rol göndərilmədikdə və ya boş olduqda avtomatik 'Student' təyin edilir.
/// </summary>
public record RegisterRequestDto(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string? ConfirmPassword = null,
    string? Role = null
);
