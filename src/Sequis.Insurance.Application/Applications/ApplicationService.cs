using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Applications;

/// <summary>
/// Orchestrates the insurance application use cases. All business invariants live in the
/// <see cref="InsuranceApplication"/> aggregate; this service handles uniqueness checks,
/// query validation, mapping and persistence.
/// </summary>
public sealed class ApplicationService : IApplicationService
{
    private static readonly string[] AllowedSortValues = { "createdAt asc", "createdAt desc" };

    private readonly IApplicationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ApplicationService> _logger;

    public ApplicationService(
        IApplicationRepository repository,
        IUnitOfWork unitOfWork,
        ILogger<ApplicationService> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<ApplicationResponse> CreateAsync(
        CreateApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var applicationNumber = request.ApplicationNumber!.Trim();

        if (await _repository.ApplicationNumberExistsAsync(applicationNumber, null, cancellationToken))
        {
            throw new ConflictException($"An application with number '{applicationNumber}' already exists.");
        }

        var application = InsuranceApplication.Create(
            applicationNumber,
            request.CustomerName!,
            request.ProductCode!,
            request.Premium);

        await _repository.AddAsync(application, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Created application {ApplicationId} ({ApplicationNumber})",
            application.Id,
            application.ApplicationNumber);

        return Map(application);
    }

    public async Task<PagedResult<ApplicationResponse>> GetPagedAsync(
        ApplicationQuery query,
        CancellationToken cancellationToken = default)
    {
        ValidateQuery(query);

        var (items, totalCount) = await _repository.QueryAsync(query, cancellationToken);

        return new PagedResult<ApplicationResponse>(
            items.Select(Map).ToList(),
            query.Page,
            query.PageSize,
            totalCount);
    }

    public async Task<ApplicationResponse> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var application = await _repository.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Insurance application", id);

        return Map(application);
    }

    public async Task<ApplicationResponse> UpdateAsync(
        Guid id,
        UpdateApplicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var application = await _repository.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Insurance application", id);

        var applicationNumber = request.ApplicationNumber!.Trim();
        var numberChanged = !string.Equals(
            applicationNumber,
            application.ApplicationNumber,
            StringComparison.OrdinalIgnoreCase);

        if (numberChanged &&
            await _repository.ApplicationNumberExistsAsync(applicationNumber, id, cancellationToken))
        {
            throw new ConflictException($"An application with number '{applicationNumber}' already exists.");
        }

        // Validate the requested status transition before mutating anything, so an
        // invalid request leaves the stored entity untouched.
        ApplicationStatus? targetStatus = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            targetStatus = ParseStatus(request.Status);

            if (!ApplicationStatusTransitions.CanTransition(application.Status, targetStatus.Value))
            {
                throw new BusinessRuleException(
                    $"Invalid status transition from '{application.Status}' to '{targetStatus.Value}'.");
            }
        }

        application.UpdateDetails(
            applicationNumber,
            request.CustomerName!,
            request.ProductCode!,
            request.Premium);

        if (targetStatus.HasValue)
        {
            application.ChangeStatus(targetStatus.Value);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Updated application {ApplicationId}", application.Id);

        return Map(application);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var application = await _repository.GetByIdAsync(id, cancellationToken)
                          ?? throw NotFoundException.For("Insurance application", id);

        _repository.Remove(application);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted application {ApplicationId}", id);
    }

    private static void ValidateQuery(ApplicationQuery query)
    {
        var errors = new Dictionary<string, string[]>();

        if (query.Page < 1)
        {
            errors["page"] = new[] { "Page must be 1 or greater." };
        }

        if (query.PageSize < 1 || query.PageSize > ApplicationQuery.MaxPageSize)
        {
            errors["pageSize"] = new[] { $"Page size must be between 1 and {ApplicationQuery.MaxPageSize}." };
        }

        if (!string.IsNullOrWhiteSpace(query.Status) &&
            !ApplicationStatusTransitions.TryParseName(query.Status, out _))
        {
            errors["status"] = new[] { "Status must be one of: Submitted, Underwriting, Approved, Rejected." };
        }

        if (!string.IsNullOrWhiteSpace(query.Sort) &&
            !AllowedSortValues.Contains(query.Sort.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors["sort"] = new[] { "Sort must be 'createdAt asc' or 'createdAt desc'." };
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }
    }

    private static ApplicationStatus ParseStatus(string status)
    {
        if (ApplicationStatusTransitions.TryParseName(status, out var parsed))
        {
            return parsed;
        }

        throw new ValidationFailedException(
            new Dictionary<string, string[]>
            {
                ["status"] = new[] { "Status must be one of: Submitted, Underwriting, Approved, Rejected." }
            });
    }

    private static ApplicationResponse Map(InsuranceApplication application) => new()
    {
        Id = application.Id,
        ApplicationNumber = application.ApplicationNumber,
        CustomerName = application.CustomerName,
        ProductCode = application.ProductCode,
        Premium = application.Premium,
        Status = application.Status.ToString(),
        CreatedAt = application.CreatedAt,
        UpdatedAt = application.UpdatedAt
    };
}
