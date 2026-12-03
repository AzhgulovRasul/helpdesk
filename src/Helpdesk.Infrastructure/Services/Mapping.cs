using System.Linq.Expressions;
using Helpdesk.Core;
using Helpdesk.Shared;

namespace Helpdesk.Infrastructure.Services;

public static class Mapping
{
    public static UserDto ToDto(this User u) => new(u.Id, u.Email, u.FullName, u.Department, u.Role);

    public static readonly Expression<Func<Ticket, TicketDto>> TicketProjection = t => new TicketDto(
        t.Id, t.Title, t.Category, t.Priority, t.Status,
        t.CreatedById, t.CreatedBy!.FullName, t.AssigneeId, t.Assignee == null ? null : t.Assignee.FullName,
        t.CreatedAt, t.UpdatedAt, t.ResolvedAt);

    private static readonly Func<Ticket, TicketDto> Compiled = TicketProjection.Compile();

    public static TicketDto ToDto(this Ticket t) => Compiled(t);
}
