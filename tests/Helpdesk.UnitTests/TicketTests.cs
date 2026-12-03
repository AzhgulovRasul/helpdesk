using Helpdesk.Core;

namespace Helpdesk.UnitTests;

public class TicketTests
{
    private static User UserWith(int id, Role role) => new() { Id = id, Email = $"{id}@test.kz", FullName = $"User {id}", Role = role };

    private static readonly User Author = UserWith(1, Role.Employee);
    private static readonly User Stranger = UserWith(2, Role.Employee);
    private static readonly User Agent = UserWith(3, Role.Agent);
    private static readonly User OtherAgent = UserWith(4, Role.Agent);
    private static readonly User Admin = UserWith(5, Role.Admin);

    private static Ticket NewTicket(TicketStatus status = TicketStatus.New) =>
        new() { Id = 10, Title = "t", Description = "d", CreatedById = Author.Id, Status = status };

    [Theory]
    [InlineData(TicketStatus.New, TicketStatus.InProgress)]
    [InlineData(TicketStatus.InProgress, TicketStatus.WaitingForUser)]
    [InlineData(TicketStatus.WaitingForUser, TicketStatus.InProgress)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Resolved, TicketStatus.Closed)]
    public void Agent_can_follow_allowed_transitions(TicketStatus from, TicketStatus to)
    {
        var ticket = NewTicket(from);
        ticket.ChangeStatus(to, Agent);
        Assert.Equal(to, ticket.Status);
    }

    [Theory]
    [InlineData(TicketStatus.New, TicketStatus.Closed)]
    [InlineData(TicketStatus.New, TicketStatus.Resolved)]
    [InlineData(TicketStatus.WaitingForUser, TicketStatus.Resolved)]
    [InlineData(TicketStatus.Closed, TicketStatus.InProgress)]
    [InlineData(TicketStatus.InProgress, TicketStatus.InProgress)]
    public void Forbidden_transition_is_a_conflict(TicketStatus from, TicketStatus to)
    {
        var ticket = NewTicket(from);
        var error = Assert.Throws<DomainException>(() => ticket.ChangeStatus(to, Admin));
        Assert.Equal(ErrorKind.Conflict, error.Kind);
        Assert.Equal(from, ticket.Status);
        Assert.Empty(ticket.History);
    }

    [Fact]
    public void Author_can_reopen_a_resolved_ticket()
    {
        var ticket = NewTicket(TicketStatus.Resolved);
        ticket.ResolvedAt = DateTime.UtcNow;
        ticket.ChangeStatus(TicketStatus.InProgress, Author);
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Null(ticket.ResolvedAt);
    }

    [Fact]
    public void Only_the_author_can_reopen()
    {
        foreach (var user in new[] { Agent, Admin, Stranger })
        {
            var error = Assert.Throws<DomainException>(() => NewTicket(TicketStatus.Resolved).ChangeStatus(TicketStatus.InProgress, user));
            Assert.Equal(ErrorKind.Forbidden, error.Kind);
        }
    }

    [Fact]
    public void Author_cannot_drive_the_workflow()
    {
        var error = Assert.Throws<DomainException>(() => NewTicket().ChangeStatus(TicketStatus.InProgress, Author));
        Assert.Equal(ErrorKind.Forbidden, error.Kind);
    }

    [Fact]
    public void Resolving_sets_ResolvedAt()
    {
        var ticket = NewTicket(TicketStatus.InProgress);
        ticket.ChangeStatus(TicketStatus.Resolved, Agent);
        Assert.NotNull(ticket.ResolvedAt);
    }

    [Fact]
    public void Every_change_is_written_to_history()
    {
        var ticket = NewTicket();
        ticket.ChangeStatus(TicketStatus.InProgress, Agent);
        ticket.ChangeStatus(TicketStatus.Resolved, Agent);

        Assert.Equal(2, ticket.History.Count);
        var last = ticket.History[^1];
        Assert.Equal(("Status", "InProgress", "Resolved", Agent.Id), (last.Field, last.OldValue, last.NewValue, last.ChangedById));
    }

    [Fact]
    public void Agent_takes_a_free_ticket_but_not_a_colleagues_one()
    {
        var ticket = NewTicket();
        ticket.Assign(Agent, Agent);
        Assert.Equal(Agent.Id, ticket.AssigneeId);

        var error = Assert.Throws<DomainException>(() => ticket.Assign(OtherAgent, OtherAgent));
        Assert.Equal(ErrorKind.Forbidden, error.Kind);
    }

    [Fact]
    public void Admin_reassigns_and_the_history_keeps_both_names()
    {
        var ticket = NewTicket();
        ticket.Assign(Agent, Admin);
        ticket.Assign(OtherAgent, Admin);
        Assert.Equal((Agent.FullName, OtherAgent.FullName), (ticket.History[^1].OldValue, ticket.History[^1].NewValue));
    }

    [Fact]
    public void Employee_cannot_be_an_assignee()
    {
        var error = Assert.Throws<DomainException>(() => NewTicket().Assign(Stranger, Admin));
        Assert.Equal(ErrorKind.Invalid, error.Kind);
    }
}
