namespace Helpdesk.Core;

public class TicketHistory
{
    public int Id { get; set; }
    public int TicketId { get; set; }
    public int ChangedById { get; set; }
    public User? ChangedBy { get; set; }
    public required string Field { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public DateTime ChangedAt { get; set; }
}
