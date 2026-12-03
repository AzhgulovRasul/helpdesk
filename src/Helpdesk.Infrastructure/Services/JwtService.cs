using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Helpdesk.Core;
using Microsoft.IdentityModel.Tokens;

namespace Helpdesk.Infrastructure.Services;

public class JwtOptions
{
    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "helpdesk";
    /// <summary>The access token is short: a stolen one dies soon, and a refresh token renews it.</summary>
    public int LifetimeMinutes { get; set; } = 15;
    public int RefreshDays { get; set; } = 14;

    public SymmetricSecurityKey SigningKey => new(Encoding.UTF8.GetBytes(Key));
}

public class JwtService(JwtOptions options)
{
    public const string Id = "sub";
    public const string Name = "name";
    public const string RoleClaim = "role";

    public string CreateToken(User user) => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
        issuer: options.Issuer,
        audience: options.Issuer,
        claims:
        [
            new Claim(Id, user.Id.ToString()),
            new Claim(Name, user.FullName),
            new Claim(RoleClaim, user.Role.ToString())
        ],
        expires: DateTime.UtcNow.AddMinutes(options.LifetimeMinutes),
        signingCredentials: new SigningCredentials(options.SigningKey, SecurityAlgorithms.HmacSha256)));
}
