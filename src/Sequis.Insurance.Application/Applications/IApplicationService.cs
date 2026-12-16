using Sequis.Insurance.Application.Common;

namespace Sequis.Insurance.Application.Applications;

/// <summary>Insurance application use cases (Section 3).</summary>
public interface IApplicationService
{
    Task<ApplicationResponse> CreateAsync(CreateApplicationRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<ApplicationResponse>> GetPagedAsync(ApplicationQuery query, CancellationToken cancellationToken = default);

    Task<ApplicationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ApplicationResponse> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
