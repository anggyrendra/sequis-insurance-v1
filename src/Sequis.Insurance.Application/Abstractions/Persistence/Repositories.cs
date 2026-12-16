using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Dashboard;
using Sequis.Insurance.Application.Images;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Application.Abstractions.Persistence;

/// <summary>Persistence contract for insurance applications.</summary>
public interface IApplicationRepository
{
    Task<InsuranceApplication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Case-insensitive uniqueness check; <paramref name="excludeId"/> ignores the entity being updated.</summary>
    Task<bool> ApplicationNumberExistsAsync(
        string applicationNumber,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(InsuranceApplication application, CancellationToken cancellationToken = default);

    void Remove(InsuranceApplication application);

    /// <summary>Applies paging, filtering and sorting in the database and returns one page plus the total count.</summary>
    Task<(IReadOnlyList<InsuranceApplication> Items, int TotalCount)> QueryAsync(
        ApplicationQuery query,
        CancellationToken cancellationToken = default);

    /// <summary>Single aggregate query that returns every dashboard counter at once.</summary>
    Task<StatusCounts> GetStatusCountsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Persistence contract for application images.</summary>
public interface IImageRepository
{
    Task AddAsync(ApplicationImage image, CancellationToken cancellationToken = default);

    /// <summary>Loads metadata only (no BYTEA payload).</summary>
    Task<ImageMetadata?> GetMetadataAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads the full entity including the binary payload.</summary>
    Task<ApplicationImage?> GetWithContentAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ImageMetadata>> GetByApplicationIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default);

    Task<ApplicationImage?> FindForDeleteAsync(Guid id, CancellationToken cancellationToken = default);

    void Remove(ApplicationImage image);
}

/// <summary>Persistence contract for users.</summary>
public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);
}

/// <summary>Persistence contract for refresh tokens.</summary>
public interface IRefreshTokenRepository
{
    Task AddAsync(RefreshToken token, CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Revokes every still-active refresh token belonging to a user.</summary>
    Task RevokeAllForUserAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default);
}

/// <summary>Commits the unit of work. Implemented by the EF Core DbContext.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
