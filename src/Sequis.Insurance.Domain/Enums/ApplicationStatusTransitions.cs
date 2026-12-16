namespace Sequis.Insurance.Domain.Enums;

/// <summary>
/// Central definition of the application status state machine (Section 3.4 / 7.3).
///
///   Submitted ──► Underwriting ──► Approved
///       │              │
///       └──────────────┴────────► Rejected
///
/// <see cref="ApplicationStatus.Approved"/> and <see cref="ApplicationStatus.Rejected"/>
/// are terminal states. Re-applying the current status is always allowed and treated
/// as a no-op by the domain entity.
/// </summary>
public static class ApplicationStatusTransitions
{
    private static readonly IReadOnlyDictionary<ApplicationStatus, ApplicationStatus[]> Allowed =
        new Dictionary<ApplicationStatus, ApplicationStatus[]>
        {
            [ApplicationStatus.Submitted] = new[]
            {
                ApplicationStatus.Underwriting,
                ApplicationStatus.Approved,
                ApplicationStatus.Rejected
            },
            [ApplicationStatus.Underwriting] = new[]
            {
                ApplicationStatus.Approved,
                ApplicationStatus.Rejected
            },
            [ApplicationStatus.Approved] = Array.Empty<ApplicationStatus>(),
            [ApplicationStatus.Rejected] = Array.Empty<ApplicationStatus>()
        };

    /// <summary>Returns the statuses reachable from <paramref name="from"/>.</summary>
    public static IReadOnlyList<ApplicationStatus> AllowedFrom(ApplicationStatus from) =>
        Allowed.TryGetValue(from, out var targets) ? targets : Array.Empty<ApplicationStatus>();

    /// <summary>
    /// Returns <c>true</c> when moving from <paramref name="from"/> to <paramref name="to"/> is legal.
    /// Staying in the same status is always legal.
    /// </summary>
    public static bool CanTransition(ApplicationStatus from, ApplicationStatus to) =>
        from == to || AllowedFrom(from).Contains(to);

    /// <summary>Returns true when no further transition is possible.</summary>
    public static bool IsTerminal(ApplicationStatus status) => AllowedFrom(status).Count == 0;

    /// <summary>
    /// Parses a status supplied by an API caller. Only the four documented names are accepted,
    /// case-insensitively; numeric strings such as <c>"1"</c> or <c>"99"</c> are rejected even
    /// though <see cref="Enum.TryParse{TEnum}(string, bool, out TEnum)"/> would happily map them
    /// onto an underlying value.
    /// </summary>
    public static bool TryParseName(string? value, out ApplicationStatus status)
    {
        status = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();

        // Reject anything that is not purely alphabetic: this blocks "1", "-1", "+2", "3.0".
        foreach (var character in trimmed)
        {
            if (!char.IsLetter(character))
            {
                return false;
            }
        }

        if (!Enum.TryParse<ApplicationStatus>(trimmed, true, out var parsed))
        {
            return false;
        }

        if (!Enum.IsDefined(typeof(ApplicationStatus), parsed))
        {
            return false;
        }

        status = parsed;
        return true;
    }
}
