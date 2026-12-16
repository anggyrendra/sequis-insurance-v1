using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Abstractions.Security;

namespace Sequis.Insurance.Application.Dashboard;

/// <summary>Dashboard summary use case (Section 5.1).</summary>
public interface IDashboardService
{
    Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Computes the dashboard counters with a single grouped aggregate query, so the
/// dashboard never issues one query per status.
/// </summary>
public sealed class DashboardService : IDashboardService
{
    private readonly IApplicationRepository _applications;
    private readonly IDateTimeProvider _clock;

    public DashboardService(IApplicationRepository applications, IDateTimeProvider clock)
    {
        _applications = applications;
        _clock = clock;
    }

    public async Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var counts = await _applications.GetStatusCountsAsync(cancellationToken);

        return new DashboardSummaryResponse
        {
            Total = counts.Total,
            Submitted = counts.Submitted,
            Underwriting = counts.Underwriting,
            Approved = counts.Approved,
            Rejected = counts.Rejected,
            GeneratedAt = _clock.UtcNow
        };
    }
}
