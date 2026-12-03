using Helpdesk.Core;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Infrastructure.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<TicketHistory> History => Set<TicketHistory>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<Role>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<Category>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<Priority>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<TicketStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Email).HasMaxLength(256);
            e.Property(u => u.FullName).HasMaxLength(200);
            e.Property(u => u.Department).HasMaxLength(200);
        });
        model.Entity<RefreshToken>(e =>
        {
            e.Property(t => t.TokenHash).HasMaxLength(64);
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasOne<User>().WithMany().HasForeignKey(t => t.UserId);
        });
        model.Entity<Ticket>(e =>
        {
            e.Property(t => t.Title).HasMaxLength(200);
            e.Property(t => t.Description).HasMaxLength(4000);
            // PostgreSQL xmin: two concurrent edits of one ticket end in 409 instead of a lost update.
            e.Property<uint>("Version").IsRowVersion();
            e.HasOne(t => t.CreatedBy).WithMany().HasForeignKey(t => t.CreatedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(t => t.Assignee).WithMany().HasForeignKey(t => t.AssigneeId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(t => t.Comments).WithOne().HasForeignKey(c => c.TicketId);
            e.HasMany(t => t.History).WithOne().HasForeignKey(h => h.TicketId);
            e.HasIndex(t => t.Status);
            e.HasIndex(t => t.CreatedAt);
        });
        model.Entity<Comment>(e =>
        {
            e.Property(c => c.Text).HasMaxLength(4000);
            e.HasOne(c => c.Author).WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TicketHistory>(e =>
        {
            e.ToTable("TicketHistory");
            e.Property(h => h.Field).HasMaxLength(50);
            e.Property(h => h.OldValue).HasMaxLength(200);
            e.Property(h => h.NewValue).HasMaxLength(200);
            e.HasOne(h => h.ChangedBy).WithMany().HasForeignKey(h => h.ChangedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
