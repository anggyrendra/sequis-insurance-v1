namespace Sequis.Insurance.Domain.Enums;

/// <summary>
/// Lifecycle status of an insurance application.
/// Values are stored in the database as strings (see <c>ApplicationStatus</c> configuration).
/// </summary>
public enum ApplicationStatus
{
    Submitted = 1,
    Underwriting = 2,
    Approved = 3,
    Rejected = 4
}
