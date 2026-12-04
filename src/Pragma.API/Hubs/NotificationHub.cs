using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Pragma.API.Hubs;

[Authorize]
public sealed class NotificationHub : Hub
{
}
