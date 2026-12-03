using System.Net;
using System.Text;
using System.Text.Json;
using Helpdesk.Core;
using Helpdesk.Infrastructure.Classification;
using Helpdesk.Infrastructure.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helpdesk.UnitTests;

public class ClassifierTests
{
    private class Handler(Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(ct);
    }

    private static LlmTicketClassifier Classifier(Func<CancellationToken, Task<HttpResponseMessage>> respond) => new(
        new HttpClient(new Handler(respond)),
        new LlmOptions { BaseUrl = "http://llm.test/v1", ApiKey = "test", Model = "test", TimeoutSeconds = 0.2 },
        new KeywordTicketClassifier(),
        NullLogger<LlmTicketClassifier>.Instance);

    private static Task<HttpResponseMessage> Reply(string content) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(
            JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } }),
            Encoding.UTF8, "application/json")
    });

    [Fact]
    public async Task Valid_model_answer_is_used()
    {
        var result = await Classifier(_ => Reply("```json\n{\"category\":\"Network\",\"priority\":\"High\"}\n```"))
            .ClassifyAsync("Принтер", "");
        Assert.Equal((Category.Network, Priority.High, true), (result.Category, result.Priority, result.ByAi));
    }

    [Theory]
    [InlineData("{\"category\":\"Coffee\",\"priority\":\"High\"}")]
    [InlineData("{\"category\":\"7\",\"priority\":\"High\"}")]
    [InlineData("{\"category\":1,\"priority\":2}")]
    [InlineData("не знаю")]
    [InlineData("{broken}")]
    public async Task Garbage_answer_falls_back_to_keywords(string content)
    {
        var result = await Classifier(_ => Reply(content)).ClassifyAsync("Не печатает принтер", "");
        Assert.Equal((Category.Hardware, false), (result.Category, result.ByAi));
    }

    [Fact]
    public async Task Model_error_falls_back_to_keywords()
    {
        var result = await Classifier(_ => throw new HttpRequestException("down")).ClassifyAsync("Забыл пароль", "");
        Assert.Equal((Category.Access, false), (result.Category, result.ByAi));
    }

    [Fact]
    public async Task Slow_model_falls_back_to_keywords()
    {
        var result = await Classifier(async ct =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage();
        }).ClassifyAsync("Забыл пароль", "");
        Assert.False(result.ByAi);
    }

    [Fact]
    public void Postgres_url_from_the_host_is_converted()
    {
        var result = ConnectionStrings.Normalize("postgresql://app:p%40ss@db.example.com/helpdesk?sslmode=require");
        var parsed = new Npgsql.NpgsqlConnectionStringBuilder(result);
        Assert.Equal(("db.example.com", 5432, "helpdesk", "app", "p@ss", Npgsql.SslMode.Require),
            (parsed.Host!, parsed.Port, parsed.Database!, parsed.Username!, parsed.Password!, parsed.SslMode));
    }
}
