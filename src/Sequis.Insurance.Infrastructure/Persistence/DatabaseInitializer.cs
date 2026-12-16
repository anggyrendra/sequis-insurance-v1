using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Infrastructure.Persistence;

/// <summary>
/// Applies pending EF Core migrations and, when configured, seeds a reviewer account
/// and demo applications. Seeding is idempotent so container restarts are safe.
/// </summary>
public sealed class DatabaseInitializer
{
    private static readonly string[] Customers =
    {
        "Budi Santoso", "Siti Rahmawati", "Agus Wijaya", "Dewi Lestari", "Rudi Hartono",
        "Siti Nurhaliza", "Andi Wijaya", "Rina Kartika", "Budi Hartono", "Maya Sari",
        "Eko Prasetyo", "Rina Wulandari", "Fajar Nugroho", "Sari Dewi", "Hendra Gunawan"
    };

    private static readonly string[] Products =
    {
        "LIFE-01", "LIFE-02", "HEALTH-01", "HEALTH-02", "UNIT-LINK-01"
    };

    private static readonly ApplicationStatus[] SampleStatuses =
    {
        ApplicationStatus.Submitted,
        ApplicationStatus.Underwriting,
        ApplicationStatus.Approved,
        ApplicationStatus.Rejected
    };

    private readonly AppDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly SeedOptions _options;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        AppDbContext context,
        IPasswordHasher passwordHasher,
        SeedOptions options,
        ILogger<DatabaseInitializer> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _options = options;
        _logger = logger;
    }

    /// <summary>Migrates the database and applies seed data. Safe to call on every start.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _context.Database.MigrateAsync(cancellationToken);
        await SeedReviewerAsync(cancellationToken);
        await SeedSampleApplicationsAsync(cancellationToken);
    }

    private async Task SeedReviewerAsync(CancellationToken cancellationToken)
    {
        if (!_options.CanSeedReviewer)
        {
            _logger.LogInformation(
                "Reviewer seeding skipped: Seed:ReviewerUsername / Seed:ReviewerPassword not configured.");
            return;
        }

        var normalized = _options.ReviewerUsername.Trim().ToLowerInvariant();
        var exists = await _context.Users.AnyAsync(x => x.NormalizedUsername == normalized, cancellationToken);

        if (exists)
        {
            return;
        }

        var reviewer = User.Create(
            _options.ReviewerUsername,
            _passwordHasher.Hash(_options.ReviewerPassword),
            new[] { User.UserRole, User.DashboardViewerRole });

        await _context.Users.AddAsync(reviewer, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Seeded reviewer account '{Username}'", _options.ReviewerUsername);
    }

    private async Task SeedSampleApplicationsAsync(CancellationToken cancellationToken)
    {
        if (!_options.SampleApplications)
        {
            return;
        }

        var existing = await _context.Applications.CountAsync(cancellationToken);
        if (existing > 0)
        {
            return;
        }

        var count = Math.Clamp(_options.SampleApplicationCount, 1, 200);
        var now = DateTime.UtcNow;
        var random = new Random(20261208); // deterministic demo data

        for (var i = 1; i <= count; i++)
        {
            var application = InsuranceApplication.Create(
                $"APP-{i:D4}",
                Customers[i % Customers.Length],
                Products[i % Products.Length],
                Math.Round(500m + (i * 137.45m), 2));

            var targetStatus = (i % 10) switch
            {
                0 or 1 => ApplicationStatus.Rejected,
                2 or 3 => ApplicationStatus.Approved,
                4 or 5 => ApplicationStatus.Underwriting,
                _ => ApplicationStatus.Submitted
            };

            if (targetStatus is ApplicationStatus.Underwriting or ApplicationStatus.Approved or ApplicationStatus.Rejected)
            {
                application.ChangeStatus(ApplicationStatus.Underwriting);
            }

            if (targetStatus is ApplicationStatus.Approved or ApplicationStatus.Rejected)
            {
                application.ChangeStatus(targetStatus);
            }

            var createdAt = now.AddDays(-(count - i)).AddMinutes(-Random.Shared.Next(0, 600));

            await _context.Applications.AddAsync(application, cancellationToken);
            _context.Entry(application).Property(x => x.CreatedAt).CurrentValue = createdAt;
            _context.Entry(application).Property(x => x.UpdatedAt).CurrentValue = createdAt;
        }

        await _context.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded {Count} sample insurance applications", count);
    }
}
