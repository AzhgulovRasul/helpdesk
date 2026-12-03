using Helpdesk.Core;
using MudBlazor;

namespace Helpdesk.Web.Services;

public static class Labels
{
    public static string Text(this TicketStatus s) => s switch
    {
        TicketStatus.New => "Новая",
        TicketStatus.InProgress => "В работе",
        TicketStatus.WaitingForUser => "Ждёт пользователя",
        TicketStatus.Resolved => "Решена",
        _ => "Закрыта"
    };

    public static Color Color(this TicketStatus s) => s switch
    {
        TicketStatus.New => MudBlazor.Color.Info,
        TicketStatus.InProgress => MudBlazor.Color.Primary,
        TicketStatus.WaitingForUser => MudBlazor.Color.Warning,
        TicketStatus.Resolved => MudBlazor.Color.Success,
        _ => MudBlazor.Color.Default
    };

    public static string Text(this Priority p) => p switch
    {
        Priority.Low => "Низкий",
        Priority.Medium => "Средний",
        Priority.High => "Высокий",
        _ => "Критический"
    };

    public static Color Color(this Priority p) => p switch
    {
        Priority.High => MudBlazor.Color.Warning,
        Priority.Critical => MudBlazor.Color.Error,
        _ => MudBlazor.Color.Default
    };

    public static string Text(this Category c) => c switch
    {
        Category.Hardware => "Оборудование",
        Category.Software => "Программы",
        Category.Network => "Сеть",
        Category.Access => "Доступы",
        _ => "Другое"
    };

    public static string Text(this Role r) => r switch
    {
        Role.Admin => "Администратор",
        Role.Agent => "Специалист",
        _ => "Сотрудник"
    };

    public static string Local(this DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

    /// <summary>History stores raw enum names; translate them for display.</summary>
    public static string HistoryValue(string field, string? value) =>
        value is null ? "—" :
        field == "Status" && Enum.TryParse<TicketStatus>(value, out var status) ? status.Text() : value;
}
