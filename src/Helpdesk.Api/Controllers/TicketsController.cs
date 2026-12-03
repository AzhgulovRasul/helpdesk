using Helpdesk.Infrastructure.Classification;
using Helpdesk.Infrastructure.Services;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Helpdesk.Api.Controllers;

[Authorize]
[Route("api/tickets")]
public class TicketsController(TicketService tickets) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<TicketDto>> List([FromQuery] TicketQuery query) => tickets.ListAsync(query, UserId);

    [HttpPost]
    [ProducesResponseType<TicketDetailsDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TicketDetailsDto>> Create(CreateTicketRequest request)
    {
        var created = await tickets.CreateAsync(request, UserId);
        return CreatedAtAction(nameof(Get), new { id = created.Ticket.Id }, created);
    }

    [HttpGet("{id:int}")]
    public Task<TicketDetailsDto> Get(int id) => tickets.GetAsync(id, UserId);

    [HttpPatch("{id:int}/status")]
    public Task<TicketDetailsDto> ChangeStatus(int id, ChangeStatusRequest request) =>
        tickets.ChangeStatusAsync(id, request.Status!.Value, UserId);

    [HttpPatch("{id:int}/assignee")]
    public Task<TicketDetailsDto> Assign(int id, AssignRequest request) =>
        tickets.AssignAsync(id, request.AssigneeId, UserId);

    [HttpPost("{id:int}/comments")]
    public Task<CommentDto> AddComment(int id, AddCommentRequest request) =>
        tickets.AddCommentAsync(id, request, UserId);

    [HttpGet("{id:int}/history")]
    public Task<List<HistoryDto>> History(int id) => tickets.HistoryAsync(id, UserId);

    [HttpPost("classify")]
    [EnableRateLimiting(RateLimits.Classify)]
    public Task<Classification> Classify(
        ClassifyRequest request, [FromServices] ITicketClassifier classifier, CancellationToken ct) =>
        classifier.ClassifyAsync(request.Title, request.Description, ct);
}
