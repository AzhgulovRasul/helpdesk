namespace Helpdesk.Core;

public class User
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public string PasswordHash { get; set; } = "";
    public required string FullName { get; set; }
    public string Department { get; set; } = "";
    public Role Role { get; set; } = Role.Employee;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool IsStaff => Role is Role.Agent or Role.Admin;
}
