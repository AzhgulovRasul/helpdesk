using Helpdesk.Core;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Shared;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

public class UserService(AppDbContext db)
{
    public async Task<User> GetAsync(int id) =>
        await db.Users.FindAsync(id) ?? throw new DomainException(ErrorKind.NotFound, "Пользователь не найден.");

    public async Task<List<UserDto>> ListAsync(int actorId)
    {
        var actor = await GetAsync(actorId);
        var users = await db.Users.OrderBy(u => u.FullName).ToListAsync();
        return users.Select(u => ShownTo(actor, u)).ToList();
    }

    /// <summary>Names only: anyone the demo administrator makes an agent can read this list.</summary>
    public async Task<List<UserDto>> AssigneesAsync()
    {
        var staff = await db.Users.Where(u => u.Role != Role.Employee).OrderBy(u => u.FullName).ToListAsync();
        return staff.Select(u => u.ToDto() with { Email = "" }).ToList();
    }

    public async Task<UserDto> ChangeRoleAsync(int id, Role role, int actorId)
    {
        var user = await GetAsync(id);
        if (id == actorId)
            throw new DomainException(ErrorKind.Conflict, "Нельзя менять собственную роль.");
        // The demo password is public, so demo accounts must survive any visitor.
        if (IsDemo(user))
            throw new DomainException(ErrorKind.Conflict, "Роли демо-аккаунтов не меняются.");
        var actor = await GetAsync(actorId);
        if ((role == Role.Admin || user.Role == Role.Admin) && IsDemo(actor))
            throw new DomainException(ErrorKind.Forbidden, "Демо-администратор не может назначать и снимать администраторов.");
        user.Role = role;
        await db.SaveChangesAsync();
        return ShownTo(actor, user);
    }

    private static bool IsDemo(User user) => user.Email.EndsWith(Demo.Domain, StringComparison.Ordinal);

    // The demo password is public, so demo accounts never see the addresses of real people.
    private static UserDto ShownTo(User actor, User user) =>
        IsDemo(actor) && !IsDemo(user) ? user.ToDto() with { Email = "" } : user.ToDto();
}
