using Helpdesk.Shared;
using Microsoft.AspNetCore.SignalR.Client;

namespace Helpdesk.Web.Services;

public class Notifications(Session session, Uri apiAddress) : IAsyncDisposable
{
    // The default policy gives up after about 40 seconds, less than a cold start of the free hosting.
    private sealed class RetryForever : IRetryPolicy
    {
        public static readonly TimeSpan Delay = TimeSpan.FromSeconds(10);
        public TimeSpan? NextRetryDelay(RetryContext retryContext) => Delay;
    }

    private HubConnection? _connection;

    public event Action<string, TicketEvent>? Received;

    public async Task StartAsync()
    {
        if (_connection is not null) return;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(apiAddress, HubEvents.Path), o => o.AccessTokenProvider = session.GetTokenAsync)
            .WithAutomaticReconnect(new RetryForever())
            .AddJsonProtocol(o => Json.Configure(o.PayloadSerializerOptions))
            .Build();
        foreach (var name in new[] { HubEvents.TicketCreated, HubEvents.StatusChanged, HubEvents.CommentAdded })
            connection.On<TicketEvent>(name, e => Received?.Invoke(name, e));
        _connection = connection;

        // Automatic reconnect does not cover the first connect, and a sleeping server needs up to a minute.
        while (_connection == connection)
        {
            try
            {
                await connection.StartAsync();
                return;
            }
            catch (Exception e)
            {
                Console.WriteLine($"Notifications are not connected yet: {e.Message}");
                await Task.Delay(RetryForever.Delay);
            }
        }
    }

    public async Task StopAsync()
    {
        var connection = _connection;
        _connection = null;
        if (connection is not null) await connection.DisposeAsync();
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}
