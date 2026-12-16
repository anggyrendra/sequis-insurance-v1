namespace Sequis.Insurance.Application.Dashboard;

/// <summary>Aggregated counters rendered as summary cards on the dashboard.</summary>
public sealed class DashboardSummaryResponse
{
    public int Total { get; init; }

    public int Submitted { get; init; }

    public int Underwriting { get; init; }

    public int Approved { get; init; }

    public int Rejected { get; init; }

    /// <summary>UTC instant at which the counters were computed.</summary>
    public DateTime GeneratedAt { get; init; }
}

/// <summary>Raw counts returned by the repository aggregation query.</summary>
public sealed record StatusCounts(int Total, int Submitted, int Underwriting, int Approved, int Rejected)
{
    public static StatusCounts Zero => new(0, 0, 0, 0, 0);
}
