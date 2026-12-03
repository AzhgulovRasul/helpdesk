using Helpdesk.Core;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Shared;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

public interface ITicketNotifier
{
    Task NotifyAsync(string eventName, Ticket ticket, int actorId, bool staffOnly = false);
}

public class TicketService(AppDbContext db, UserService users, ITicketNotifier notifier)
{
    public async Task<PagedResult<TicketDto>> ListAsync(TicketQuery query, int userId)
    {
        var user = await users.GetAsync(userId);
        var tickets = db.Tickets.AsNoTracking();

        // Access control lives here, on the server: employees only ever query their own tickets.
        if (!user.IsStaff) tickets = tickets.Where(t => t.CreatedById == userId);

        if (query.Status is { } status) tickets = tickets.Where(t => t.Status == status);
        if (query.Priority is { } priority) tickets = tickets.Where(t => t.Priority == priority);
        if (query.Category is { } category) tickets = tickets.Where(t => t.Category == category);
        if (query.AssigneeId is { } assigneeId) tickets = tickets.Where(t => t.AssigneeId == assigneeId);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
            var pattern = $"%{text}%";
            tickets = tickets.Where(t =>
                EF.Functions.ILike(t.Title, pattern, @"\") || EF.Functions.ILike(t.Description, pattern, @"\"));
        }

        var total = await tickets.CountAsync();
        var items = await tickets
            .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(Mapping.TicketProjection)
            .ToListAsync();
        return new PagedResult<TicketDto>(items, total, query.Page, query.PageSize);
    }

    public async Task<TicketDetailsDto> CreateAsync(CreateTicketRequest request, int userId)
    {
        var user = await users.GetAsync(userId);
        var ticket = new Ticket
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Category = request.Category!.Value,
            Priority = request.Priority!.Value,
            CreatedById = userId,
            CreatedBy = user,
        };
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();
        await notifier.NotifyAsync(HubEvents.TicketCreated, ticket, userId);
        return Details(ticket, user);
    }

    public async Task<TicketDetailsDto> GetAsync(int id, int userId)
    {
        var (ticket, user) = await LoadAsync(id, userId);
        return Details(ticket, user);
    }

    public async Task<TicketDetailsDto> ChangeStatusAsync(int id, TicketStatus status, int userId)
    {
        var (ticket, user) = await LoadAsync(id, userId);
        ticket.ChangeStatus(status, user);
        await db.SaveChangesAsync();
        await notifier.NotifyAsync(HubEvents.StatusChanged, ticket, userId);
        return Details(ticket, user);
    }

    public async Task<TicketDetailsDto> AssignAsync(int id, int? assigneeId, int userId)
    {
        var (ticket, user) = await LoadAsync(id, userId);
        var assignee = assigneeId is { } a ? await db.Users.FindAsync(a) : null;
        if (assigneeId is not null && assignee is null)
            throw new DomainException(ErrorKind.Invalid, "Исполнитель не найден.");
        ticket.Assign(assignee, user);
        await db.SaveChangesAsync();
        return Details(ticket, user);
    }

    public async Task<CommentDto> AddCommentAsync(int id, AddCommentRequest request, int userId)
    {
        var (ticket, user) = await LoadAsync(id, userId);
        if (request.IsInternal && !user.IsStaff)
            throw new DomainException(ErrorKind.Forbidden, "Внутренние комментарии доступны только поддержке.");
        var comment = new Comment
        {
            TicketId = id, AuthorId = userId, Author = user,
            Text = request.Text.Trim(), IsInternal = request.IsInternal
        };
        ticket.Comments.Add(comment);
        // An internal note must not move a timestamp the author can see.
        if (!comment.IsInternal) ticket.UpdatedAt = comment.CreatedAt;
        await db.SaveChangesAsync();
        await notifier.NotifyAsync(HubEvents.CommentAdded, ticket, userId, staffOnly: comment.IsInternal);
        return ToDto(comment);
    }

    public async Task<List<HistoryDto>> HistoryAsync(int id, int userId)
    {
        await LoadAsync(id, userId);
        return await db.History.AsNoTracking()
            .Where(h => h.TicketId == id)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new HistoryDto(h.ChangedBy!.FullName, h.Field, h.OldValue, h.NewValue, h.ChangedAt))
            .ToListAsync();
    }

    private async Task<(Ticket, User)> LoadAsync(int id, int userId)
    {
        var user = await users.GetAsync(userId);
        var ticket = await db.Tickets
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .Include(t => t.Comments).ThenInclude(c => c.Author)
            .AsSplitQuery()
            .SingleOrDefaultAsync(t => t.Id == id)
            ?? throw new DomainException(ErrorKind.NotFound, "Заявка не найдена.");
        if (!ticket.CanBeSeenBy(user))
            throw new DomainException(ErrorKind.Forbidden, "Нет доступа к этой заявке.");
        return (ticket, user);
    }

    private static TicketDetailsDto Details(Ticket ticket, User user) => new(
        ticket.ToDto(),
        ticket.Description,
        ticket.Comments.Where(c => user.IsStaff || !c.IsInternal)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(ToDto).ToList(),
        Enum.GetValues<TicketStatus>().Where(s => ticket.CanChangeStatus(s, user)).ToList(),
        ticket.AssigneeId != user.Id && ticket.CanAssign(user, user));

    private static CommentDto ToDto(Comment c) =>
        new(c.Id, c.AuthorId, c.Author!.FullName, c.Text, c.IsInternal, c.CreatedAt);
}
