using System.Net.Http.Headers;
using System.Net.Http.Json;
using Helpdesk.Core;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Helpdesk.IntegrationTests;

/// <summary>
/// Real PostgreSQL: a Testcontainers one by default, or an existing server from TEST_DB
/// (a connection string) on machines without Docker. Each run gets its own database.
/// </summary>
public class ApiFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable("TEST_DB");
        if (server is null)
        {
            _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await _container.StartAsync();
            server = _container.GetConnectionString();
        }
        _connectionString = new NpgsqlConnectionStringBuilder(server)
        {
            Database = $"helpdesk_test_{Guid.NewGuid():N}"
        }.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", _connectionString);
        builder.UseSetting("Llm:ApiKey", "");
        // The suite signs in far more often than a person; the limits have their own test.
        builder.UseSetting("RateLimit:AuthPerMinute", "10000");
        builder.UseSetting("RateLimit:ClassifyPerMinute", "10000");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        if (_container is null)
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Helpdesk.Infrastructure.Data.AppDbContext>();
            await db.Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
        if (_container is not null) await _container.DisposeAsync();
    }

    public async Task SetRoleInDatabaseAsync(int userId, Role role)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Helpdesk.Infrastructure.Data.AppDbContext>();
        (await db.Users.FindAsync(userId))!.Role = role;
        await db.SaveChangesAsync();
    }

    public async Task<AuthResponse> LoginAsync(string email, string password = Demo.Password)
    {
        var response = await CreateClient().PostAsJsonAsync("api/auth/login", new LoginRequest { Email = email, Password = password });
        return await response.ReadAsync<AuthResponse>();
    }

    public async Task<HttpClient> ClientForAsync(string email) => Authorized((await LoginAsync(email)).Token);

    public async Task<(HttpClient Client, AuthResponse Auth)> NewEmployeeAsync()
    {
        var response = await CreateClient().PostAsJsonAsync("api/auth/register", new RegisterRequest
        {
            Email = $"{Guid.NewGuid():N}@test.kz", Password = "Password123!", FullName = "Тестовый сотрудник"
        });
        var auth = await response.ReadAsync<AuthResponse>();
        return (Authorized(auth.Token), auth);
    }

    private HttpClient Authorized(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}

public static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json.Options))!;
    }

    public static async Task<TicketDetailsDto> CreateTicketAsync(this HttpClient client, string title, Priority priority = Priority.Low)
    {
        var response = await client.PostAsJsonAsync("api/tickets", new CreateTicketRequest
        {
            Title = title, Description = "описание", Category = Category.Other, Priority = priority
        }, Json.Options);
        return await response.ReadAsync<TicketDetailsDto>();
    }

    public static Task<HttpResponseMessage> SetStatusAsync(this HttpClient client, int id, TicketStatus status) =>
        client.PatchAsJsonAsync($"api/tickets/{id}/status", new ChangeStatusRequest { Status = status }, Json.Options);

    public static Task<HttpResponseMessage> CommentAsync(this HttpClient client, int id, string text, bool isInternal = false) =>
        client.PostAsJsonAsync($"api/tickets/{id}/comments", new AddCommentRequest { Text = text, IsInternal = isInternal });
}
