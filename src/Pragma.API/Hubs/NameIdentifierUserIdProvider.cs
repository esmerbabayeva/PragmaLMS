using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace Pragma.API.Hubs;

public sealed class NameIdentifierUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
    {
        var rawId = connection.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? connection.User?.FindFirstValue("sub");

        if (string.IsNullOrWhiteSpace(rawId))
            return null;

        return Guid.TryParse(rawId, out var parsed)
            ? parsed.ToString("D")
            : rawId;
    }
}
