using Sequis.Insurance.Application.Abstractions.Security;

namespace Sequis.Insurance.Infrastructure.Time;

/// <summary>Production clock. Tests substitute a controllable implementation.</summary>
public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
