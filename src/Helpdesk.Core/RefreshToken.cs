namespace Helpdesk.Core;

/// <summary>A one-time key to a new access token. Only its hash is stored, so a leaked database opens no sessions.</summary>
public class RefreshToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public required string TokenHash { get; set; }
    public DateTime ExpiresAt { get; set; }
}
