using Helpdesk.Web;
using Helpdesk.Web.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiUrl = builder.Configuration["ApiUrl"] ?? throw new InvalidOperationException("ApiUrl is not configured.");
var apiAddress = new Uri(apiUrl.TrimEnd('/') + "/");

builder.Services.AddMudServices();
builder.Services.AddAuthorizationCore();
builder.Services.AddScoped(sp => new Session(
    sp.GetRequiredService<IJSRuntime>(), new HttpClient { BaseAddress = apiAddress }));
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<Session>());
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped(sp => new HttpClient(
    new AuthHandler(sp.GetRequiredService<Session>(), apiAddress) { InnerHandler = new HttpClientHandler() })
{
    BaseAddress = apiAddress
});
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped(sp => new Notifications(sp.GetRequiredService<Session>(), apiAddress));

await builder.Build().RunAsync();
