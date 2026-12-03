using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helpdesk.Core;

namespace Helpdesk.Shared;

public static class Msg
{
    public const string Required = "Заполните поле";
    public const string TooLong = "Слишком длинное значение";
}

public static class Json
{
    public static void Configure(JsonSerializerOptions options) =>
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}

public class RegisterRequest
{
    [Required(ErrorMessage = Msg.Required), EmailAddress(ErrorMessage = "Некорректный email"), StringLength(256, ErrorMessage = Msg.TooLong)] public string Email { get; set; } = "";
    [Required(ErrorMessage = Msg.Required), StringLength(100, MinimumLength = 8, ErrorMessage = "Пароль: от 8 до 100 символов")] public string Password { get; set; } = "";
    [Required(ErrorMessage = Msg.Required), StringLength(200, ErrorMessage = Msg.TooLong)] public string FullName { get; set; } = "";
    [StringLength(200, ErrorMessage = Msg.TooLong)] public string Department { get; set; } = "";
}

public class LoginRequest
{
    [Required(ErrorMessage = Msg.Required), StringLength(256, ErrorMessage = Msg.TooLong)] public string Email { get; set; } = "";
    [Required(ErrorMessage = Msg.Required), StringLength(100, ErrorMessage = Msg.TooLong)] public string Password { get; set; } = "";
}

/// <param name="ExpiresIn">Seconds the access token lives.</param>
public record AuthResponse(string Token, UserDto User, string RefreshToken, int ExpiresIn);

public class RefreshRequest
{
    [Required(ErrorMessage = Msg.Required), StringLength(200, ErrorMessage = Msg.TooLong)] public string RefreshToken { get; set; } = "";
}

public record UserDto(int Id, string Email, string FullName, string Department, Role Role);

public class CreateTicketRequest
{
    [Required(ErrorMessage = Msg.Required), StringLength(200, ErrorMessage = Msg.TooLong)] public string Title { get; set; } = "";
    [Required(ErrorMessage = Msg.Required), StringLength(4000, ErrorMessage = Msg.TooLong)] public string Description { get; set; } = "";
    [Required(ErrorMessage = Msg.Required), EnumDataType(typeof(Category))] public Category? Category { get; set; }
    [Required(ErrorMessage = Msg.Required), EnumDataType(typeof(Priority))] public Priority? Priority { get; set; }
}

public class TicketQuery
{
    [EnumDataType(typeof(TicketStatus))] public TicketStatus? Status { get; set; }
    [EnumDataType(typeof(Priority))] public Priority? Priority { get; set; }
    [EnumDataType(typeof(Category))] public Category? Category { get; set; }
    public int? AssigneeId { get; set; }
    [StringLength(200, ErrorMessage = Msg.TooLong)] public string? Q { get; set; }
    [Range(1, 100_000)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public record TicketDto(
    int Id, string Title, Category Category, Priority Priority, TicketStatus Status,
    int CreatedById, string CreatedBy, int? AssigneeId, string? Assignee,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime? ResolvedAt);

/// <summary>AllowedStatuses and CanTake come from the domain rules, so the UI never duplicates them.</summary>
public record TicketDetailsDto(
    TicketDto Ticket, string Description, List<CommentDto> Comments,
    List<TicketStatus> AllowedStatuses, bool CanTake);

public record CommentDto(int Id, int AuthorId, string Author, string Text, bool IsInternal, DateTime CreatedAt);
public record HistoryDto(string ChangedBy, string Field, string? OldValue, string? NewValue, DateTime ChangedAt);

public class ChangeStatusRequest
{
    [Required(ErrorMessage = Msg.Required), EnumDataType(typeof(TicketStatus))] public TicketStatus? Status { get; set; }
}

public class AssignRequest
{
    public int? AssigneeId { get; set; }
}

public class AddCommentRequest
{
    [Required(ErrorMessage = Msg.Required), StringLength(4000, ErrorMessage = Msg.TooLong)] public string Text { get; set; } = "";
    public bool IsInternal { get; set; }
}

public class ChangeRoleRequest
{
    [Required(ErrorMessage = Msg.Required), EnumDataType(typeof(Role))] public Role? Role { get; set; }
}

public record StatsDto(
    Dictionary<TicketStatus, int> ByStatus, Dictionary<Category, int> ByCategory, double? AverageResolutionHours);

public class ClassifyRequest
{
    [Required(ErrorMessage = Msg.Required), StringLength(200, ErrorMessage = Msg.TooLong)] public string Title { get; set; } = "";
    [StringLength(4000, ErrorMessage = Msg.TooLong)] public string Description { get; set; } = "";
}

public record Classification(Category Category, Priority Priority, bool ByAi);

public record TicketEvent(int TicketId, string Title, TicketStatus Status, int ActorId);

public static class HubEvents
{
    public const string Path = "/hubs/notifications";
    public const string TicketCreated = nameof(TicketCreated);
    public const string StatusChanged = nameof(StatusChanged);
    public const string CommentAdded = nameof(CommentAdded);
}

public static class Demo
{
    public const string Password = "Demo123!";
    public const string Domain = "@demo.kz";
    public const string Employee = "employee" + Domain;
    public const string Agent = "agent" + Domain;
    public const string Admin = "admin" + Domain;
}
