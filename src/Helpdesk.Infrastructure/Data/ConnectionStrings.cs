using Npgsql;

namespace Helpdesk.Infrastructure.Data;

public static class ConnectionStrings
{
    /// <summary>Render and Neon hand out postgres:// URLs, which Npgsql does not parse itself.</summary>
    public static string Normalize(string value)
    {
        if (!value.StartsWith("postgres://") && !value.StartsWith("postgresql://")) return value;

        var uri = new Uri(value);
        var credentials = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : null,
        };
        if (uri.Query.Contains("sslmode=require")) builder.SslMode = SslMode.Require;
        return builder.ConnectionString;
    }
}
