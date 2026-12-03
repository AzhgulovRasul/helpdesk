using Helpdesk.Infrastructure.Data;
using Helpdesk.Shared;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Services;

public class StatsService(AppDbContext db)
{
    public async Task<StatsDto> GetAsync()
    {
        var byStatus = await db.Tickets.GroupBy(t => t.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var byCategory = await db.Tickets.GroupBy(t => t.Category)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var seconds = await db.Tickets.Where(t => t.ResolvedAt != null)
            .Select(t => (double?)(t.ResolvedAt!.Value - t.CreatedAt).TotalSeconds)
            .AverageAsync();
        return new StatsDto(byStatus, byCategory, seconds / 3600);
    }
}
