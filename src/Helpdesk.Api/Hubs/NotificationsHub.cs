using Helpdesk.Core;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Infrastructure.Services;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Hubs;

[Authorize]
public class NotificationsHub : Hub;

public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst(JwtService.Id)?.Value;
}

public class SignalRTicketNotifier(
    IHubContext<NotificationsHub> hub, AppDbContext db, ILogger<SignalRTicketNotifier> logger) : ITicketNotifier
{
    public async Task NotifyAsync(string eventName, Ticket ticket, int actorId, bool staffOnly = false)
    {
        try
        {
            // Recipients are read at send time, so a demoted agent stops receiving events at once.
            var ids = await db.Users
                .Where(u => u.Role != Role.Employee || !staffOnly && u.Id == ticket.CreatedById)
                .Select(u => u.Id)
                .ToListAsync();
            var payload = new TicketEvent(ticket.Id, ticket.Title, ticket.Status, actorId);
            await hub.Clients.Users(ids.Select(id => id.ToString()).ToList()).SendAsync(eventName, payload);
        }
        catch (Exception e)
        {
            // The change is already saved; a lost notification must not turn it into an error.
            logger.LogWarning(e, "Failed to send {Event} for ticket {TicketId}", eventName, ticket.Id);
        }
    }
}
