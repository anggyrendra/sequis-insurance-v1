using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Dashboard;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IApplicationRepository"/>.
/// Read queries use <c>AsNoTracking</c>; paging is executed in the database with a
/// deterministic tie-breaker on <c>id</c> so pages never overlap.
/// </summary>
public sealed class ApplicationRepository : IApplicationRepository
{
    private readonly AppDbContext _context;

    public ApplicationRepository(AppDbContext context) => _context = context;

    public Task<InsuranceApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Applications.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<bool> ApplicationNumberExistsAsync(
        string applicationNumber,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = applicationNumber.Trim().ToLowerInvariant();

        return _context.Applications
            .AsNoTracking()
            .AnyAsync(
                x => x.ApplicationNumber.ToLower() == normalized && (excludeId == null || x.Id != excludeId),
                cancellationToken);
    }

    public async Task AddAsync(InsuranceApplication application, CancellationToken cancellationToken = default) =>
        await _context.Applications.AddAsync(application, cancellationToken);

    public void Remove(InsuranceApplication application) => _context.Applications.Remove(application);

    public async Task<(IReadOnlyList<InsuranceApplication> Items, int TotalCount)> QueryAsync(
        ApplicationQuery query,
        CancellationToken cancellationToken = default)
    {
        var source = _context.Applications.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Status) &&
            Enum.TryParse<ApplicationStatus>(query.Status, true, out var status))
        {
            source = source.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = $"%{query.Search.Trim()}%";
            source = source.Where(x =>
                EF.Functions.ILike(x.ApplicationNumber, term) ||
                EF.Functions.ILike(x.CustomerName, term));
        }

        var totalCount = await source.CountAsync(cancellationToken);

        source = query.SortDirection == ApplicationSortDirection.Asc
            ? source.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            : source.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id);

        var items = await source
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<StatusCounts> GetStatusCountsAsync(CancellationToken cancellationToken = default)
    {
        var grouped = await _context.Applications
            .AsNoTracking()
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int Count(ApplicationStatus status) =>
            grouped.FirstOrDefault(x => x.Status == status)?.Count ?? 0;

        return new StatusCounts(
            Total: grouped.Sum(x => x.Count),
            Submitted: Count(ApplicationStatus.Submitted),
            Underwriting: Count(ApplicationStatus.Underwriting),
            Approved: Count(ApplicationStatus.Approved),
            Rejected: Count(ApplicationStatus.Rejected));
    }
}
