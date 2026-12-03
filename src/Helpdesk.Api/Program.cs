using System.Security.Claims;
using System.Security.Cryptography;
using Helpdesk.Api;
using Helpdesk.Api.Hubs;
using Helpdesk.Core;
using Helpdesk.Infrastructure.Classification;
using Helpdesk.Infrastructure.Data;
using Helpdesk.Infrastructure.Services;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var connectionString = config.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("ConnectionStrings__Default is not set.");

var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Key.Length < 32)
{
    if (!builder.Environment.IsDevelopment() || jwt.Key.Length > 0)
        throw new InvalidOperationException("Jwt__Key must be set and at least 32 characters long.");
    // Development only: a throwaway key per run, so no secret ever lives in the repository.
    jwt.Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(ConnectionStrings.Normalize(connectionString)));
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<JwtService>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<TicketService>();
builder.Services.AddScoped<StatsService>();
builder.Services.AddScoped<ITicketNotifier, SignalRTicketNotifier>();

builder.Services.AddSingleton(config.GetSection("Llm").Get<LlmOptions>() ?? new LlmOptions());
builder.Services.AddSingleton<KeywordTicketClassifier>();
builder.Services.AddHttpClient<ITicketClassifier, LlmTicketClassifier>();

builder.Services.AddControllers().AddJsonOptions(o => Json.Configure(o.JsonSerializerOptions));
builder.Services.AddSignalR().AddJsonProtocol(o => Json.Configure(o.PayloadSerializerOptions));
builder.Services.AddSingleton<IUserIdProvider, SubUserIdProvider>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Issuer,
        IssuerSigningKey = jwt.SigningKey,
        NameClaimType = JwtService.Name,
        RoleClaimType = JwtService.RoleClaim,
        ClockSkew = TimeSpan.FromSeconds(30), // The default 5 minutes would stretch a 15 minute token by a third.
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            // Browsers cannot set headers on WebSockets, so SignalR sends the token in the query string.
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(HubEvents.Path))
                context.Token = token;
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            // The role comes from the database, so a demoted user loses access at once, not when the token expires.
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var identity = (ClaimsIdentity)context.Principal!.Identity!;
            var id = int.Parse(identity.FindFirst(JwtService.Id)!.Value);
            var role = await db.Users.Where(u => u.Id == id).Select(u => (Role?)u.Role).SingleOrDefaultAsync();
            if (role is null)
            {
                context.Fail("User no longer exists.");
                return;
            }
            identity.RemoveClaim(identity.FindFirst(JwtService.RoleClaim));
            identity.AddClaim(new Claim(JwtService.RoleClaim, role.Value.ToString()));
        }
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimits(config);

var origins = (config["Cors:Origin"] ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(o => o.TrimEnd('/')).ToArray();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "Helpdesk API", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Token from POST /api/auth/login"
    });
    o.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// Fine for a learning project; with several instances, migrate as a separate deploy step.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    if (config.GetValue("Seed:Demo", true))
        await Seeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>());
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter(); // After authorization: the classify limit is per signed-in user.
app.MapControllers();
app.MapHub<NotificationsHub>(HubEvents.Path);
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();

public partial class Program;
