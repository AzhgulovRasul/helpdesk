namespace Helpdesk.Core;

public class Ticket
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public Category Category { get; set; }
    public Priority Priority { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.New;
    public int CreatedById { get; set; }
    public User? CreatedBy { get; set; }
    public int? AssigneeId { get; set; }
    public User? Assignee { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public List<Comment> Comments { get; } = [];
    public List<TicketHistory> History { get; } = [];

    public bool CanBeSeenBy(User user) => user.IsStaff || CreatedById == user.Id;

    public static bool IsAllowedTransition(TicketStatus from, TicketStatus to) => (from, to) switch
    {
        (TicketStatus.New, TicketStatus.InProgress) => true,
        (TicketStatus.InProgress, TicketStatus.WaitingForUser or TicketStatus.Resolved) => true,
        (TicketStatus.WaitingForUser, TicketStatus.InProgress) => true,
        (TicketStatus.Resolved, TicketStatus.InProgress or TicketStatus.Closed) => true,
        _ => false
    };

    /// <summary>Reopening a resolved ticket belongs to its author; every other transition belongs to support staff.</summary>
    public bool CanChangeStatus(TicketStatus to, User user) =>
        IsAllowedTransition(Status, to) &&
        (Status == TicketStatus.Resolved && to == TicketStatus.InProgress ? CreatedById == user.Id : user.IsStaff);

    public void ChangeStatus(TicketStatus newStatus, User user)
    {
        if (!CanBeSeenBy(user))
            throw new DomainException(ErrorKind.Forbidden, "Нет доступа к этой заявке.");
        if (!IsAllowedTransition(Status, newStatus))
            throw new DomainException(ErrorKind.Conflict, $"Переход {Status} → {newStatus} недопустим.");
        if (!CanChangeStatus(newStatus, user))
            throw new DomainException(ErrorKind.Forbidden, "У вас нет прав на этот переход статуса.");

        var now = DateTime.UtcNow;
        Record(user, nameof(Status), Status.ToString(), newStatus.ToString(), now);
        Status = newStatus;
        if (newStatus == TicketStatus.Resolved) ResolvedAt = now;
        else if (newStatus == TicketStatus.InProgress) ResolvedAt = null;
    }

    public bool CanAssign(User? assignee, User actor) =>
        Status != TicketStatus.Closed &&
        (actor.Role == Role.Admin ||
         actor.Role == Role.Agent && assignee?.Id == actor.Id && (AssigneeId is null || AssigneeId == actor.Id));

    public void Assign(User? assignee, User actor)
    {
        if (!actor.IsStaff)
            throw new DomainException(ErrorKind.Forbidden, "Назначать исполнителя может только поддержка.");
        if (Status == TicketStatus.Closed)
            throw new DomainException(ErrorKind.Conflict, "Заявка закрыта.");
        if (!CanAssign(assignee, actor))
            throw new DomainException(ErrorKind.Forbidden, "Специалист может только взять свободную заявку себе.");
        if (assignee is { IsStaff: false })
            throw new DomainException(ErrorKind.Invalid, "Исполнителем может быть только специалист или администратор.");
        if (assignee?.Id == AssigneeId) return;

        Record(actor, "Assignee", Assignee?.FullName, assignee?.FullName, DateTime.UtcNow);
        AssigneeId = assignee?.Id;
        Assignee = assignee;
    }

    private void Record(User user, string field, string? oldValue, string? newValue, DateTime at)
    {
        History.Add(new TicketHistory
        {
            TicketId = Id, ChangedById = user.Id, Field = field,
            OldValue = oldValue, NewValue = newValue, ChangedAt = at
        });
        UpdatedAt = at;
    }
}
