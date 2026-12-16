namespace Sequis.Insurance.Application.Applications;

/// <summary>Payload for <c>POST /api/applications</c>. Status is never accepted on create.</summary>
public sealed class CreateApplicationRequest
{
    /// <summary>Client-supplied unique application number (max 50 chars).</summary>
    /// <example>APP-0001</example>
    public string? ApplicationNumber { get; set; }

    /// <summary>Customer full name (max 200 chars).</summary>
    /// <example>Budi Santoso</example>
    public string? CustomerName { get; set; }

    /// <summary>Insurance product code (max 50 chars).</summary>
    /// <example>LIFE-01</example>
    public string? ProductCode { get; set; }

    /// <summary>Premium amount, greater than 0, at most 2 decimals.</summary>
    /// <example>1200.00</example>
    public decimal Premium { get; set; }
}

/// <summary>
/// Payload for <c>PUT /api/applications/{id}</c>: the create fields plus an optional status.
/// </summary>
public sealed class UpdateApplicationRequest
{
    /// <example>APP-0001</example>
    public string? ApplicationNumber { get; set; }

    /// <example>Budi Santoso</example>
    public string? CustomerName { get; set; }

    /// <example>LIFE-01</example>
    public string? ProductCode { get; set; }

    /// <example>1200.00</example>
    public decimal Premium { get; set; }

    /// <summary>Optional new status: Submitted, Underwriting, Approved or Rejected.</summary>
    /// <example>Underwriting</example>
    public string? Status { get; set; }
}

/// <summary>Representation of an insurance application.</summary>
public sealed class ApplicationResponse
{
    public Guid Id { get; init; }

    public string ApplicationNumber { get; init; } = string.Empty;

    public string CustomerName { get; init; } = string.Empty;

    public string ProductCode { get; init; } = string.Empty;

    public decimal Premium { get; init; }

    public string Status { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime UpdatedAt { get; init; }
}

/// <summary>Sort direction accepted by the list endpoints.</summary>
public enum ApplicationSortDirection
{
    Desc = 0,
    Asc = 1
}

/// <summary>
/// Query parameters for the application list endpoints (Section 2 pagination rules).
/// </summary>
public sealed class ApplicationQuery
{
    public const int DefaultPageSize = 10;
    public const int MaxPageSize = 100;

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = DefaultPageSize;

    /// <summary>Optional status filter: Submitted, Underwriting, Approved or Rejected.</summary>
    public string? Status { get; set; }

    /// <summary>Only <c>createdAt asc</c> or <c>createdAt desc</c> are accepted.</summary>
    public string? Sort { get; set; }

    /// <summary>Optional free-text search over application number and customer name.</summary>
    public string? Search { get; set; }

    public ApplicationSortDirection SortDirection =>
        string.Equals(Sort?.Trim(), "createdAt asc", StringComparison.OrdinalIgnoreCase)
            ? ApplicationSortDirection.Asc
            : ApplicationSortDirection.Desc;
}
