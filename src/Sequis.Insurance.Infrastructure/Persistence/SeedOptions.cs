namespace Sequis.Insurance.Infrastructure.Persistence;

/// <summary>
/// Seed settings bound from the <c>Seed</c> configuration section. Values come from
/// environment variables in Docker so no credentials are committed to source control.
/// </summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    /// <summary>Username of the reviewer account. Empty disables user seeding.</summary>
    public string ReviewerUsername { get; set; } = string.Empty;

    /// <summary>Password of the reviewer account. Empty disables user seeding.</summary>
    public string ReviewerPassword { get; set; } = string.Empty;

    /// <summary>When true, inserts demo applications so the dashboard is not empty.</summary>
    public bool SampleApplications { get; set; }

    /// <summary>Number of demo applications to insert (default 25 to exercise pagination).</summary>
    public int SampleApplicationCount { get; set; } = 25;

    public bool CanSeedReviewer =>
        !string.IsNullOrWhiteSpace(ReviewerUsername) && !string.IsNullOrWhiteSpace(ReviewerPassword);
}
