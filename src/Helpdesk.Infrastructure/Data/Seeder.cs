using Helpdesk.Core;
using Helpdesk.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db, IPasswordHasher<User> hasher)
    {
        if (await db.Users.AnyAsync()) return;

        // One transaction: a half-seeded database would never be seeded again.
        await using var transaction = await db.Database.BeginTransactionAsync();

        User Make(string email, string name, string department, Role role)
        {
            var user = new User { Email = email, FullName = name, Department = department, Role = role };
            user.PasswordHash = hasher.HashPassword(user, Demo.Password);
            return user;
        }

        var employee = Make(Demo.Employee, "Айгерим (сотрудник)", "Бухгалтерия", Role.Employee);
        var agent = Make(Demo.Agent, "Данияр (специалист)", "IT-поддержка", Role.Agent);
        var admin = Make(Demo.Admin, "Алия (администратор)", "IT-поддержка", Role.Admin);
        db.Users.AddRange(employee, agent, admin);
        await db.SaveChangesAsync();

        Ticket New(string title, string description, Category category, Priority priority, int daysAgo) => new()
        {
            Title = title, Description = description, Category = category, Priority = priority,
            CreatedById = employee.Id,
            CreatedAt = DateTime.UtcNow.AddDays(-daysAgo), UpdatedAt = DateTime.UtcNow.AddDays(-daysAgo)
        };

        var printer = New("Не печатает принтер в бухгалтерии", "Горит красный индикатор, задания висят в очереди.", Category.Hardware, Priority.High, 3);
        var password = New("Забыл пароль от 1С", "Нужно сбросить пароль учётной записи.", Category.Access, Priority.Medium, 5);
        var wifi = New("Пропадает Wi-Fi в переговорной", "Связь обрывается каждые 10 минут.", Category.Network, Priority.Medium, 2);
        var office = New("Установить Microsoft Office", "Новый ноутбук, нет офисного пакета.", Category.Software, Priority.Low, 1);
        db.Tickets.AddRange(printer, password, wifi, office);
        await db.SaveChangesAsync();

        printer.Assign(agent, agent);
        printer.ChangeStatus(TicketStatus.InProgress, agent);
        password.Assign(agent, admin);
        password.ChangeStatus(TicketStatus.InProgress, agent);
        password.ChangeStatus(TicketStatus.Resolved, agent);
        printer.Comments.Add(new Comment { AuthorId = agent.Id, Text = "Подойду после обеда, проверю картридж." });
        printer.Comments.Add(new Comment { AuthorId = agent.Id, Text = "Картридж на складе, заказать ещё два.", IsInternal = true });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }
}
