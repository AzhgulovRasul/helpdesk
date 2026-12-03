using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Helpdesk.Core;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Helpdesk.IntegrationTests;

public class ApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Login_with_the_right_password_returns_a_token()
    {
        var auth = await api.LoginAsync(Demo.Agent);
        Assert.NotEmpty(auth.Token);
        Assert.Equal(Role.Agent, auth.User.Role);
    }

    [Fact]
    public async Task Login_with_a_wrong_password_is_401()
    {
        var response = await api.CreateClient().PostAsJsonAsync("api/auth/login",
            new LoginRequest { Email = Demo.Agent, Password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registration_gives_the_employee_role_and_rejects_a_duplicate()
    {
        var (_, auth) = await api.NewEmployeeAsync();
        Assert.Equal(Role.Employee, auth.User.Role);

        var again = await api.CreateClient().PostAsJsonAsync("api/auth/register", new RegisterRequest
        {
            Email = auth.User.Email.ToUpperInvariant(), Password = "Password123!", FullName = "Дубль"
        });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Employee_gets_403_for_a_foreign_ticket_and_does_not_see_it_in_the_list()
    {
        var (owner, _) = await api.NewEmployeeAsync();
        var (stranger, _) = await api.NewEmployeeAsync();
        var id = (await owner.CreateTicketAsync("Чужая заявка")).Ticket.Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync($"api/tickets/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync($"api/tickets/{id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.CommentAsync(id, "привет")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.SetStatusAsync(id, TicketStatus.InProgress)).StatusCode);
        var list = await (await stranger.GetAsync("api/tickets")).ReadAsync<PagedResult<TicketDto>>();
        Assert.Equal(0, list.Total);
    }

    [Theory]
    [InlineData("""{"title":"","description":"d","category":"Other","priority":"Low"}""")]
    [InlineData("""{"title":"t","description":"d","priority":"Low"}""")]
    [InlineData("""{"title":"t","description":"d","category":7,"priority":"Low"}""")]
    public async Task Invalid_ticket_is_400(string json)
    {
        var (client, _) = await api.NewEmployeeAsync();
        var response = await client.PostAsync("api/tickets", new StringContent(json, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Filters_search_and_paging_work_on_postgres()
    {
        var (client, _) = await api.NewEmployeeAsync();
        await client.CreateTicketAsync("Скидка 100% на ПРИНТЕР", Priority.Critical);
        await client.CreateTicketAsync("Принтер 2", Priority.Critical);
        await client.CreateTicketAsync("Монитор", Priority.Low);

        var page = await (await client.GetAsync("api/tickets?priority=Critical&status=New&q=принтер&page=2&pageSize=1"))
            .ReadAsync<PagedResult<TicketDto>>();
        Assert.Equal(2, page.Total);
        Assert.Single(page.Items);

        // % is a literal character in a search, not a wildcard.
        var literal = await (await client.GetAsync("api/tickets?q=" + Uri.EscapeDataString("100%")))
            .ReadAsync<PagedResult<TicketDto>>();
        Assert.Equal(1, literal.Total);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/tickets?pageSize=1000")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/tickets?status=99")).StatusCode);
    }

    [Fact]
    public async Task Ticket_goes_from_creation_to_closing_with_history()
    {
        var (employee, _) = await api.NewEmployeeAsync();
        var agentAuth = await api.LoginAsync(Demo.Agent);
        var agent = await api.ClientForAsync(Demo.Agent);
        var id = (await employee.CreateTicketAsync("Полный цикл")).Ticket.Id;

        (await agent.PatchAsJsonAsync($"api/tickets/{id}/assignee", new AssignRequest { AssigneeId = agentAuth.User.Id }))
            .EnsureSuccessStatusCode();
        (await agent.SetStatusAsync(id, TicketStatus.InProgress)).EnsureSuccessStatusCode();
        (await agent.SetStatusAsync(id, TicketStatus.Resolved)).EnsureSuccessStatusCode();
        (await employee.SetStatusAsync(id, TicketStatus.InProgress)).EnsureSuccessStatusCode();
        (await agent.SetStatusAsync(id, TicketStatus.Resolved)).EnsureSuccessStatusCode();
        var closed = await (await agent.SetStatusAsync(id, TicketStatus.Closed)).ReadAsync<TicketDetailsDto>();

        Assert.Equal(TicketStatus.Closed, closed.Ticket.Status);
        Assert.NotNull(closed.Ticket.ResolvedAt);
        Assert.Empty(closed.AllowedStatuses);
        var history = await (await employee.GetAsync($"api/tickets/{id}/history")).ReadAsync<List<HistoryDto>>();
        Assert.Equal(6, history.Count);
    }

    [Fact]
    public async Task Invalid_transition_is_409_and_missing_ticket_is_404()
    {
        var agent = await api.ClientForAsync(Demo.Agent);
        var id = (await agent.CreateTicketAsync("Сразу закрыть")).Ticket.Id;

        Assert.Equal(HttpStatusCode.Conflict, (await agent.SetStatusAsync(id, TicketStatus.Closed)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await agent.GetAsync("api/tickets/999999")).StatusCode);
    }

    [Fact]
    public async Task Internal_comments_are_hidden_from_the_employee()
    {
        var (employee, _) = await api.NewEmployeeAsync();
        var agent = await api.ClientForAsync(Demo.Agent);
        var id = (await employee.CreateTicketAsync("С заметкой")).Ticket.Id;
        (await agent.CommentAsync(id, "секрет", isInternal: true)).EnsureSuccessStatusCode();
        (await agent.CommentAsync(id, "ответ")).EnsureSuccessStatusCode();

        var seenByEmployee = await (await employee.GetAsync($"api/tickets/{id}")).ReadAsync<TicketDetailsDto>();
        Assert.Equal("ответ", Assert.Single(seenByEmployee.Comments).Text);
        var seenByAgent = await (await agent.GetAsync($"api/tickets/{id}")).ReadAsync<TicketDetailsDto>();
        Assert.Equal(2, seenByAgent.Comments.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.CommentAsync(id, "x", isInternal: true)).StatusCode);
    }

    [Fact]
    public async Task Admin_endpoints_are_closed_and_a_role_change_applies_immediately()
    {
        var (client, auth) = await api.NewEmployeeAsync();
        var admin = await api.ClientForAsync(Demo.Admin);
        var agent = await api.ClientForAsync(Demo.Agent);

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("api/tickets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("api/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/users/assignees")).StatusCode);

        Task<HttpResponseMessage> SetRole(int id, Role role) =>
            admin.PatchAsJsonAsync($"api/users/{id}/role", new ChangeRoleRequest { Role = role }, Json.Options);

        // The demo password is public, so a visitor must not be able to mint a lasting administrator.
        Assert.Equal(HttpStatusCode.Forbidden, (await SetRole(auth.User.Id, Role.Admin)).StatusCode);

        // A real administrator, set up directly in the database.
        var (owner, ownerAuth) = await api.NewEmployeeAsync();
        await api.SetRoleInDatabaseAsync(ownerAuth.User.Id, Role.Admin);
        Task<HttpResponseMessage> OwnerSetsRole(int id, Role role) =>
            owner.PatchAsJsonAsync($"api/users/{id}/role", new ChangeRoleRequest { Role = role }, Json.Options);

        (await OwnerSetsRole(auth.User.Id, Role.Admin)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await SetRole(auth.User.Id, Role.Employee)).StatusCode);
        // Same old token: the new role is read from the database.
        var stats = await (await client.GetAsync("api/stats")).ReadAsync<StatsDto>();
        Assert.True(stats.ByStatus.Values.Sum() >= 4);
        Assert.NotNull(stats.AverageResolutionHours);

        (await OwnerSetsRole(auth.User.Id, Role.Employee)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/stats")).StatusCode);
        (await SetRole(auth.User.Id, Role.Agent)).EnsureSuccessStatusCode();

        var demoAgentId = (await api.LoginAsync(Demo.Agent)).User.Id;
        Assert.Equal(HttpStatusCode.Conflict, (await SetRole(demoAgentId, Role.Employee)).StatusCode);
    }

    [Fact]
    public async Task A_refresh_token_works_once_and_dies_on_logout()
    {
        var (_, auth) = await api.NewEmployeeAsync();
        var client = api.CreateClient();
        Task<HttpResponseMessage> Post(string action, string token) =>
            client.PostAsJsonAsync($"api/auth/{action}", new RefreshRequest { RefreshToken = token });
        Assert.Equal(15 * 60, auth.ExpiresIn);

        var renewed = await (await Post("refresh", auth.RefreshToken)).ReadAsync<AuthResponse>();
        Assert.NotEqual(auth.RefreshToken, renewed.RefreshToken);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", renewed.Token);
        (await client.GetAsync("api/tickets")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("refresh", auth.RefreshToken)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Post("logout", renewed.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post("refresh", renewed.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Of_several_simultaneous_refreshes_only_one_wins()
    {
        var (_, auth) = await api.NewEmployeeAsync();
        var client = api.CreateClient();

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            client.PostAsJsonAsync("api/auth/refresh", new RefreshRequest { RefreshToken = auth.RefreshToken })));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Equal(4, answers.Count(a => a.StatusCode == HttpStatusCode.Unauthorized));
    }

    [Fact]
    public async Task An_expired_refresh_token_is_401_and_other_sessions_survive_a_logout()
    {
        var first = await api.LoginAsync(Demo.Employee);
        var second = await api.LoginAsync(Demo.Employee);
        var client = api.CreateClient();
        (await client.PostAsJsonAsync("api/auth/logout", new RefreshRequest { RefreshToken = first.RefreshToken }))
            .EnsureSuccessStatusCode();
        var alive = await (await client.PostAsJsonAsync("api/auth/refresh",
            new RefreshRequest { RefreshToken = second.RefreshToken })).ReadAsync<AuthResponse>();

        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens
                .Where(t => t.UserId == alive.User.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));

        var late = await client.PostAsJsonAsync("api/auth/refresh", new RefreshRequest { RefreshToken = alive.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, late.StatusCode);
    }

    [Fact]
    public async Task Too_many_logins_or_suggestions_are_429()
    {
        await using var strict = api.WithWebHostBuilder(b =>
        {
            b.UseSetting("RateLimit:AuthPerMinute", "2");
            b.UseSetting("RateLimit:ClassifyPerMinute", "1");
        });
        var client = strict.CreateClient();
        var login = new LoginRequest { Email = Demo.Agent, Password = Demo.Password };
        var auth = await (await client.PostAsJsonAsync("api/auth/login", login)).ReadAsync<AuthResponse>();
        login.Password = "wrong-password";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/auth/login", login)).StatusCode);

        var third = await client.PostAsJsonAsync("api/auth/login", login);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.Equal("application/problem+json", third.Content.Headers.ContentType?.MediaType);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var question = new ClassifyRequest { Title = "Не печатает принтер" };
        (await client.PostAsJsonAsync("api/tickets/classify", question)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("api/tickets/classify", question)).StatusCode);
    }

    [Fact]
    public async Task Demo_accounts_never_see_the_email_of_a_real_person()
    {
        var (owner, ownerAuth) = await api.NewEmployeeAsync();
        var (_, other) = await api.NewEmployeeAsync();
        await api.SetRoleInDatabaseAsync(ownerAuth.User.Id, Role.Admin);
        var demoAdmin = await api.ClientForAsync(Demo.Admin);

        var seenByDemo = await (await demoAdmin.GetAsync("api/users")).ReadAsync<List<UserDto>>();
        Assert.Equal("", seenByDemo.Single(u => u.Id == other.User.Id).Email);
        Assert.Contains(seenByDemo, u => u.Email == Demo.Agent);

        var changed = await (await demoAdmin.PatchAsJsonAsync($"api/users/{other.User.Id}/role",
            new ChangeRoleRequest { Role = Role.Agent }, Json.Options)).ReadAsync<UserDto>();
        Assert.Equal("", changed.Email);

        var seenByOwner = await (await owner.GetAsync("api/users")).ReadAsync<List<UserDto>>();
        Assert.Equal(other.User.Email, seenByOwner.Single(u => u.Id == other.User.Id).Email);

        var assignees = await (await owner.GetAsync("api/users/assignees")).ReadAsync<List<UserDto>>();
        Assert.All(assignees, u => Assert.Equal("", u.Email));
    }

    [Fact]
    public async Task Two_simultaneous_edits_of_a_ticket_end_in_409()
    {
        await using var racing = api.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.ConfigureDbContext<AppDbContext>(o => o.AddInterceptors(new SomeoneElseSavesFirst()))));
        var client = racing.CreateClient();
        var auth = await (await client.PostAsJsonAsync("api/auth/login",
            new LoginRequest { Email = Demo.Agent, Password = Demo.Password })).ReadAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        var id = (await client.CreateTicketAsync("Гонка")).Ticket.Id;

        var response = await client.SetStatusAsync(id, TicketStatus.InProgress);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var after = await (await client.GetAsync($"api/tickets/{id}")).ReadAsync<TicketDetailsDto>();
        Assert.Equal(TicketStatus.New, after.Ticket.Status);
    }

    /// <summary>Touches the row after the request has read it and before it writes, which moves xmin.</summary>
    private sealed class SomeoneElseSavesFirst : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData data, InterceptionResult<int> result, CancellationToken ct = default)
        {
            var context = data.Context!;
            if (context.ChangeTracker.Entries<Ticket>().FirstOrDefault(e => e.State == EntityState.Modified) is { } ticket)
                await context.Database.ExecuteSqlAsync(
                    $"""UPDATE "Tickets" SET "Title" = "Title" WHERE "Id" = {ticket.Entity.Id}""", ct);
            return result;
        }
    }

    [Fact]
    public async Task SignalR_delivers_events_but_never_internal_comments_to_the_employee()
    {
        var (employee, employeeAuth) = await api.NewEmployeeAsync();
        var (_, strangerAuth) = await api.NewEmployeeAsync();
        var agentAuth = await api.LoginAsync(Demo.Agent);
        var agent = await api.ClientForAsync(Demo.Agent);

        await using var staffHub = await ConnectAsync(agentAuth.Token);
        await using var authorHub = await ConnectAsync(employeeAuth.Token);
        await using var strangerHub = await ConnectAsync(strangerAuth.Token);
        var staff = Record(staffHub);
        var author = Record(authorHub);
        var stranger = Record(strangerHub);

        var id = (await employee.CreateTicketAsync("Живое уведомление")).Ticket.Id;
        (await agent.CommentAsync(id, "внутренний", isInternal: true)).EnsureSuccessStatusCode();
        (await agent.SetStatusAsync(id, TicketStatus.InProgress)).EnsureSuccessStatusCode();

        await WaitUntilAsync(() => staff.Count >= 3 && author.Count >= 2);
        await Task.Delay(200);
        Assert.Equal([HubEvents.TicketCreated, HubEvents.CommentAdded, HubEvents.StatusChanged], staff);
        Assert.Equal([HubEvents.TicketCreated, HubEvents.StatusChanged], author);
        Assert.Empty(stranger);
    }

    [Fact]
    public async Task A_demoted_agent_stops_receiving_events_without_reconnecting()
    {
        var (_, auth) = await api.NewEmployeeAsync();
        await api.SetRoleInDatabaseAsync(auth.User.Id, Role.Agent);
        var (employee, _) = await api.NewEmployeeAsync();
        await using var hub = await ConnectAsync(auth.Token);
        var events = Record(hub);

        await employee.CreateTicketAsync("Пока специалист");
        await WaitUntilAsync(() => events.Count >= 1);
        await api.SetRoleInDatabaseAsync(auth.User.Id, Role.Employee);
        await employee.CreateTicketAsync("Уже сотрудник");
        await Task.Delay(500);

        Assert.Equal([HubEvents.TicketCreated], events);
    }

    private async Task<HubConnection> ConnectAsync(string token)
    {
        // Long polling over the in-memory server; the token travels the same way a browser sends it.
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(api.Server.BaseAddress, HubEvents.Path), o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => api.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddJsonProtocol(o => Json.Configure(o.PayloadSerializerOptions))
            .Build();
        await connection.StartAsync();
        return connection;
    }

    private static List<string> Record(HubConnection connection)
    {
        var events = new List<string>();
        foreach (var name in new[] { HubEvents.TicketCreated, HubEvents.StatusChanged, HubEvents.CommentAdded })
            connection.On<TicketEvent>(name, _ => { lock (events) events.Add(name); });
        return events;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(100);
    }
}
