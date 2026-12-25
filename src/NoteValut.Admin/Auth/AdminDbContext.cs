using Microsoft.EntityFrameworkCore;

namespace NoteValut.Admin.Auth;

public sealed class AdminDbContext(DbContextOptions<AdminDbContext> options) : DbContext(options)
{
    public DbSet<AdminOperator> Operators => Set<AdminOperator>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var operators = model.Entity<AdminOperator>();
        operators.ToTable("Operators");
        operators.HasKey(item => item.Id);
        operators.HasIndex(item => item.NormalizedEmail).IsUnique();
        operators.Property(item => item.Email).HasMaxLength(256).IsRequired();
        operators.Property(item => item.NormalizedEmail).HasMaxLength(256).IsRequired();
        operators.Property(item => item.DisplayName).HasMaxLength(120).IsRequired();
        operators.Property(item => item.PasswordHash).IsRequired();
        operators.Property(item => item.SecurityStamp).HasMaxLength(64).IsRequired();
        operators.Property(item => item.Role).HasMaxLength(32).IsRequired();
    }
}
