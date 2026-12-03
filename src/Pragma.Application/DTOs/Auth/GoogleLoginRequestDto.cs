namespace Pragma.Application.DTOs.Auth;

/// <summary>
/// Google ilə daxilolma sorğusu: One Tap id_token və ya hesab seçimi pəncərəsindən gələn access_token.
/// </summary>
public record GoogleLoginRequestDto(
    string? IdToken,
    string? AccessToken = null
);
