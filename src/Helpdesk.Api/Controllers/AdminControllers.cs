using Helpdesk.Core;
using Helpdesk.Infrastructure.Services;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Helpdesk.Api.Controllers;

[Authorize(Roles = nameof(Role.Admin))]
[Route("api/stats")]
public class StatsController(StatsService stats) : ApiControllerBase
{
    [HttpGet]
    public Task<StatsDto> Get() => stats.GetAsync();
}

[Authorize]
[Route("api/users")]
public class UsersController(UserService users) : ApiControllerBase
{
    [HttpGet]
    [Authorize(Roles = nameof(Role.Admin))]
    public Task<List<UserDto>> List() => users.ListAsync(UserId);

    /// <summary>Support staff need names for the assignee filter without seeing every account.</summary>
    [HttpGet("assignees")]
    [Authorize(Roles = $"{nameof(Role.Agent)},{nameof(Role.Admin)}")]
    public Task<List<UserDto>> Assignees() => users.AssigneesAsync();

    [HttpPatch("{id:int}/role")]
    [Authorize(Roles = nameof(Role.Admin))]
    public Task<UserDto> ChangeRole(int id, ChangeRoleRequest request) =>
        users.ChangeRoleAsync(id, request.Role!.Value, UserId);
}
