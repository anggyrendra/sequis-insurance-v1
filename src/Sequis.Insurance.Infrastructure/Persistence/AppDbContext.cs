using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence;

/// <summary>
/// EF Core unit of work. Entity configuration lives in <c>Persistence/Configurations</c>
/// and is applied by assembly scan so the context stays small.
/// </summary>
public sealed class AppDbContext : DbContext, IUnitOfWork
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<InsuranceApplication> Applications => Set<InsuranceApplication>();

    public DbSet<ApplicationImage> ApplicationImages => Set<ApplicationImage>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
