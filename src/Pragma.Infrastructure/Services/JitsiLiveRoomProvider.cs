using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Pragma.Application.Common;
using Pragma.Application.Contracts;

namespace Pragma.Infrastructure.Services;

/// <summary>
/// Jitsi Meet və JaaS (8x8.vc) RS256 JWT əsaslı canlı video dərslər provayderi.
/// </summary>
public class JitsiLiveRoomProvider : ILiveRoomProvider
{
    private readonly string _domain;
    private readonly string? _jaasAppId;
    private readonly string? _jaasKeyId;
    private readonly string? _jaasPrivateKey;
    private readonly ILogger<JitsiLiveRoomProvider> _logger;

    public JitsiLiveRoomProvider(
        IConfiguration configuration,
        ILogger<JitsiLiveRoomProvider> logger)
    {
        _logger = logger;
        _jaasAppId = FirstNonEmpty(
            configuration["JaaS:AppId"],
            Environment.GetEnvironmentVariable("JAAS_APP_ID"));
        _jaasKeyId = FirstNonEmpty(
            configuration["JaaS:KeyId"],
            configuration["JaaS:ApiKeyId"],
            Environment.GetEnvironmentVariable("JAAS_KEY_ID"));
        _jaasPrivateKey = FirstNonEmpty(
            configuration["JaaS:PrivateKey"],
            Environment.GetEnvironmentVariable("JAAS_PRIVATE_KEY"));

        var configuredDomain = FirstNonEmpty(
            configuration["JaaS:Domain"],
            configuration["Jitsi:Domain"]);

        _domain = IsJaasEnabled
            ? (configuredDomain is null || configuredDomain.Equals("meet.jit.si", StringComparison.OrdinalIgnoreCase)
                ? "8x8.vc"
                : configuredDomain)
            : (configuredDomain ?? "meet.jit.si");
    }

    public bool IsJaasEnabled =>
        !string.IsNullOrWhiteSpace(_jaasAppId) &&
        !string.IsNullOrWhiteSpace(_jaasPrivateKey);

    public bool IsEnabled => true;
    public bool SupportsPrebuiltEmbed => IsJaasEnabled;

    public Task<Result<LiveRoomResult>> CreateRoomAsync(
        string roomName,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default)
    {
        var sanitized = Regex.Replace(roomName, @"[^a-zA-Z0-9\-_]", "-").ToLowerInvariant().Trim('-');
        var randomSuffix = $"{Guid.NewGuid():N}";
        var baseName = sanitized.StartsWith("pragma-", StringComparison.OrdinalIgnoreCase)
            ? sanitized
            : $"pragma-{sanitized}";
        var shortRoomName = string.IsNullOrWhiteSpace(sanitized)
            ? $"pragma-{randomSuffix}"
            : $"{baseName}-{randomSuffix}";

        var url = IsJaasEnabled
            ? $"https://{_domain}/{_jaasAppId}/{shortRoomName}"
            : $"https://{_domain}/{shortRoomName}";

        _logger.LogInformation("Jitsi otağı generasiya edildi: {RoomName} (JaaS: {IsJaas})", shortRoomName, IsJaasEnabled);

        return Task.FromResult(Result<LiveRoomResult>.Success(new LiveRoomResult(
            RoomName: shortRoomName,
            Url: url,
            ExpireAtUtc: expireAtUtc
        )));
    }

    public Task<Result<LiveMeetingTokenResult>> CreateMeetingTokenAsync(
        string roomName,
        bool isOwner,
        DateTime expireAtUtc,
        CancellationToken cancellationToken = default,
        LiveMeetingParticipant? participant = null)
    {
        if (!IsJaasEnabled)
        {
            var fallbackUrl = $"https://{_domain}/{roomName}";
            return Task.FromResult(Result<LiveMeetingTokenResult>.Success(new LiveMeetingTokenResult(
                Token: string.Empty,
                MeetingUrl: fallbackUrl
            )));
        }

        try
        {
            var shortRoomName = ExtractShortRoomName(roomName, _jaasAppId!);
            var fullRoomName = $"{_jaasAppId}/{shortRoomName}";
            var meetingUrl = $"https://{_domain}/{fullRoomName}";

            var jwt = GenerateJaasJwt(shortRoomName, isOwner, expireAtUtc, participant);

            return Task.FromResult(Result<LiveMeetingTokenResult>.Success(new LiveMeetingTokenResult(
                Token: jwt,
                MeetingUrl: meetingUrl,
                Provider: "JaaS",
                Domain: _domain,
                RoomName: fullRoomName,
                AppId: _jaasAppId
            )));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JaaS RS256 JWT yaradılarkən xəta baş verdi.");
            return Task.FromResult(Result<LiveMeetingTokenResult>.Failure(
                Error.Failure("JaaS.TokenGenerationFailed", "Canlı dərs üçün JaaS təhlükəsizlik tokeni yaradıla bilmədi.")));
        }
    }

    public Task<Result<IReadOnlyList<LiveRecordingResult>>> GetRecordingsAsync(
        string? roomName = null,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<IReadOnlyList<LiveRecordingResult>>.Success(
            Array.Empty<LiveRecordingResult>()
        ));
    }

    public Task<Result<LiveRecordingLinkResult>> GetRecordingAccessLinkAsync(
        string recordingId,
        int validForSecs = 3600,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result<LiveRecordingLinkResult>.Failure(
            Error.NotFound("LiveRecording.NotFound", "Jitsi Meet yerli qeydləri istifadəçinin şəxsi buludunda saxlanılır.")));
    }

    private string GenerateJaasJwt(
        string shortRoomName,
        bool isOwner,
        DateTime expireAtUtc,
        LiveMeetingParticipant? participant)
    {
        var normalizedPem = _jaasPrivateKey!.Replace("\\n", "\n").Trim();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(normalizedPem);

        var kid = ResolveKid();
        var securityKey = new RsaSecurityKey(rsa) { KeyId = kid };
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };

        var header = new JwtHeader(credentials);
        var nowUnix = DateTimeOffset.UtcNow.AddSeconds(-10).ToUnixTimeSeconds();
        var expUnix = new DateTimeOffset(expireAtUtc).ToUnixTimeSeconds();

        var userDict = new Dictionary<string, object>
        {
            ["id"] = participant?.UserId ?? Guid.NewGuid().ToString("N"),
            ["name"] = string.IsNullOrWhiteSpace(participant?.FullName)
                ? (isOwner ? "Instructor" : "Student")
                : participant.FullName,
            ["email"] = participant?.Email ?? string.Empty,
            ["moderator"] = isOwner
        };

        var featuresDict = new Dictionary<string, object>
        {
            ["livestreaming"] = false,
            ["recording"] = isOwner,
            ["transcription"] = false,
            ["outbound-call"] = false
        };

        var payload = new JwtPayload
        {
            { "aud", "jitsi" },
            { "iss", "chat" },
            { "sub", _jaasAppId! },
            { "room", shortRoomName },
            { "nbf", nowUnix },
            { "exp", expUnix },
            {
                "context", new Dictionary<string, object>
                {
                    ["user"] = userDict,
                    ["features"] = featuresDict
                }
            }
        };

        var token = new JwtSecurityToken(header, payload);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string ResolveKid()
    {
        if (string.IsNullOrWhiteSpace(_jaasKeyId))
        {
            return _jaasAppId!;
        }

        return _jaasKeyId.Contains('/', StringComparison.Ordinal)
            ? _jaasKeyId
            : $"{_jaasAppId}/{_jaasKeyId}";
    }

    private static string ExtractShortRoomName(string roomName, string appId)
    {
        var prefix = $"{appId}/";
        return roomName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? roomName[prefix.Length..]
            : roomName;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
