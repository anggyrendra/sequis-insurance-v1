namespace Sequis.Insurance.Domain.Common;

/// <summary>
/// Base class for all domain entities. Every entity is identified by a <see cref="Guid"/>
/// generated on construction so that identity exists before persistence.
/// </summary>
public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();

    public DateTime CreatedAt { get; protected set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; protected set; } = DateTime.UtcNow;

    protected void MarkUpdated() => UpdatedAt = DateTime.UtcNow;
}
