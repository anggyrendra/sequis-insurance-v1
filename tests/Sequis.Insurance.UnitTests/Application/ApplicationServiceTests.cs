using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.UnitTests.Application;

/// <summary>
/// Behavioural tests for <see cref="ApplicationService"/> (Section 3): uniqueness, query
/// validation, status transitions and not-found handling.
/// </summary>
public sealed class ApplicationServiceTests
{
    private sealed class Fixture
    {
        public Mock<IApplicationRepository> Repository { get; } = new(MockBehavior.Strict);
        public Mock<IUnitOfWork> UnitOfWork { get; } = new(MockBehavior.Strict);

        public Fixture()
        {
            UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        }

        public ApplicationService CreateService() => new(
            Repository.Object,
            UnitOfWork.Object,
            NullLogger<ApplicationService>.Instance);

        public void SetupAdd()
        {
            Repository
                .Setup(r => r.AddAsync(It.IsAny<InsuranceApplication>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        public void SetupQuery(IReadOnlyList<InsuranceApplication> items, int totalCount)
        {
            Repository
                .Setup(r => r.QueryAsync(It.IsAny<ApplicationQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((items, totalCount));
        }
    }

    private static InsuranceApplication Existing(
        string number = "APP-0001",
        ApplicationStatus status = ApplicationStatus.Submitted)
    {
        var application = InsuranceApplication.Create(number, "Budi Santoso", "LIFE-01", 1200.00m);

        if (status != ApplicationStatus.Submitted)
        {
            application.ChangeStatus(status);
        }

        return application;
    }

    private static CreateApplicationRequest ValidCreate(string number = "APP-0001") => new()
    {
        ApplicationNumber = number,
        CustomerName = "Budi Santoso",
        ProductCode = "LIFE-01",
        Premium = 1200.00m
    };

    private static UpdateApplicationRequest ValidUpdate(string number = "APP-0001") => new()
    {
        ApplicationNumber = number,
        CustomerName = "Budi Santoso",
        ProductCode = "LIFE-01",
        Premium = 1200.00m
    };

    // -----------------------------------------------------------------------------------
    // Create
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Create_stores_a_new_application_in_submitted_status()
    {
        var f = new Fixture();
        f.Repository
            .Setup(r => r.ApplicationNumberExistsAsync("APP-0001", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        f.SetupAdd();

        var response = await f.CreateService().CreateAsync(ValidCreate());

        response.ApplicationNumber.Should().Be("APP-0001");
        response.Status.Should().Be("Submitted");
        response.Premium.Should().Be(1200.00m);
        response.Id.Should().NotBe(Guid.Empty);

        f.Repository.Verify(
            r => r.AddAsync(
                It.Is<InsuranceApplication>(a => a.Status == ApplicationStatus.Submitted),
                It.IsAny<CancellationToken>()),
            Times.Once);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_trims_the_application_number_before_the_uniqueness_check()
    {
        var f = new Fixture();
        f.Repository
            .Setup(r => r.ApplicationNumberExistsAsync("APP-0002", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        f.SetupAdd();

        var response = await f.CreateService().CreateAsync(ValidCreate("  APP-0002  "));

        response.ApplicationNumber.Should().Be("APP-0002");
    }

    [Fact]
    public async Task Create_throws_a_conflict_for_a_duplicate_application_number()
    {
        var f = new Fixture();
        f.Repository
            .Setup(r => r.ApplicationNumberExistsAsync("APP-0001", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => f.CreateService().CreateAsync(ValidCreate());

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already exists*");
        f.Repository.Verify(
            r => r.AddAsync(It.IsAny<InsuranceApplication>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // -----------------------------------------------------------------------------------
    // Get by id
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task GetById_maps_the_entity()
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var response = await f.CreateService().GetByIdAsync(application.Id);

        response.Id.Should().Be(application.Id);
        response.CustomerName.Should().Be("Budi Santoso");
        response.ProductCode.Should().Be("LIFE-01");
        response.CreatedAt.Should().Be(application.CreatedAt);
    }

    [Fact]
    public async Task GetById_throws_not_found_for_an_unknown_id()
    {
        var f = new Fixture();
        f.Repository.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((InsuranceApplication?)null);

        var act = () => f.CreateService().GetByIdAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // -----------------------------------------------------------------------------------
    // Query validation
    // -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetPaged_rejects_a_page_below_one(int page)
    {
        var f = new Fixture();

        var act = () => f.CreateService().GetPagedAsync(new ApplicationQuery { Page = page });

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();
        exception.Which.Errors.Should().ContainKey("page");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(101)]
    [InlineData(1000)]
    public async Task GetPaged_rejects_a_page_size_outside_one_to_one_hundred(int pageSize)
    {
        var f = new Fixture();

        var act = () => f.CreateService().GetPagedAsync(new ApplicationQuery { PageSize = pageSize });

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();
        exception.Which.Errors.Should().ContainKey("pageSize");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(100)]
    public async Task GetPaged_accepts_the_page_size_boundaries(int pageSize)
    {
        var f = new Fixture();
        f.SetupQuery(Array.Empty<InsuranceApplication>(), 0);

        var result = await f.CreateService().GetPagedAsync(new ApplicationQuery { PageSize = pageSize });

        result.PageSize.Should().Be(pageSize);
    }

    [Theory]
    [InlineData("Submitted")]
    [InlineData("underwriting")]
    [InlineData("APPROVED")]
    [InlineData("Rejected")]
    public async Task GetPaged_accepts_known_status_filters_in_any_case(string status)
    {
        var f = new Fixture();
        f.SetupQuery(Array.Empty<InsuranceApplication>(), 0);

        var result = await f.CreateService().GetPagedAsync(new ApplicationQuery { Status = status });

        result.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Pending")]
    [InlineData("99")]
    [InlineData("1")]
    public async Task GetPaged_rejects_an_unknown_status_filter(string status)
    {
        var f = new Fixture();

        var act = () => f.CreateService().GetPagedAsync(new ApplicationQuery { Status = status });

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();
        exception.Which.Errors.Should().ContainKey("status");
    }

    [Theory]
    [InlineData("createdAt asc")]
    [InlineData("createdAt desc")]
    [InlineData("CREATEDAT ASC")]
    public async Task GetPaged_accepts_the_documented_sort_values(string sort)
    {
        var f = new Fixture();
        f.SetupQuery(Array.Empty<InsuranceApplication>(), 0);

        var result = await f.CreateService().GetPagedAsync(new ApplicationQuery { Sort = sort });

        result.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData("createdAt")]
    [InlineData("customerName asc")]
    [InlineData("premium desc")]
    [InlineData("createdAt ascending")]
    public async Task GetPaged_rejects_any_other_sort_value(string sort)
    {
        var f = new Fixture();

        var act = () => f.CreateService().GetPagedAsync(new ApplicationQuery { Sort = sort });

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();
        exception.Which.Errors.Should().ContainKey("sort");
    }

    [Fact]
    public async Task GetPaged_reports_every_invalid_parameter_at_once()
    {
        var f = new Fixture();

        var act = () => f.CreateService().GetPagedAsync(new ApplicationQuery
        {
            Page = 0,
            PageSize = 500,
            Status = "Nope",
            Sort = "premium desc"
        });

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();

        exception.Which.Errors.Keys.Should().BeEquivalentTo("page", "pageSize", "status", "sort");
    }

    [Fact]
    public async Task GetPaged_returns_the_repository_page_with_metadata()
    {
        var f = new Fixture();
        var items = new[] { Existing("APP-0001"), Existing("APP-0002") };
        f.SetupQuery(items, 25);

        var result = await f.CreateService().GetPagedAsync(new ApplicationQuery { Page = 2, PageSize = 10 });

        result.Items.Should().HaveCount(2);
        result.Page.Should().Be(2);
        result.PageSize.Should().Be(10);
        result.TotalCount.Should().Be(25);
        result.TotalPages.Should().Be(3);
        result.FirstItemNumber.Should().Be(11);
        result.LastItemNumber.Should().Be(20);
    }

    // -----------------------------------------------------------------------------------
    // Update
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Update_applies_the_new_field_values()
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var request = ValidUpdate();
        request.CustomerName = "Andi Wijaya";
        request.Premium = 2500.50m;

        var response = await f.CreateService().UpdateAsync(application.Id, request);

        response.CustomerName.Should().Be("Andi Wijaya");
        response.Premium.Should().Be(2500.50m);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Update_moves_the_status_along_a_legal_transition()
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var request = ValidUpdate();
        request.Status = "Underwriting";

        var response = await f.CreateService().UpdateAsync(application.Id, request);

        response.Status.Should().Be("Underwriting");
    }

    [Fact]
    public async Task Update_accepts_a_lower_case_status()
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var request = ValidUpdate();
        request.Status = "approved";

        var response = await f.CreateService().UpdateAsync(application.Id, request);

        response.Status.Should().Be("Approved");
    }

    [Fact]
    public async Task Update_rejects_an_illegal_transition_without_mutating_or_saving()
    {
        var f = new Fixture();
        var application = Existing(status: ApplicationStatus.Approved);
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var request = ValidUpdate();
        request.CustomerName = "Should Not Be Applied";
        request.Status = "Underwriting";

        var act = () => f.CreateService().UpdateAsync(application.Id, request);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*Invalid status transition*");

        application.CustomerName.Should().Be("Budi Santoso");
        application.Status.Should().Be(ApplicationStatus.Approved);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("1")]
    [InlineData("99")]
    public async Task Update_rejects_an_unknown_status(string status)
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var request = ValidUpdate();
        request.Status = status;

        var act = () => f.CreateService().UpdateAsync(application.Id, request);

        var exception = await act.Should().ThrowAsync<ValidationFailedException>();
        exception.Which.Errors.Should().ContainKey("status");
    }

    [Fact]
    public async Task Update_rejects_a_duplicate_application_number()
    {
        var f = new Fixture();
        var application = Existing("APP-0001");
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);
        f.Repository
            .Setup(r => r.ApplicationNumberExistsAsync("APP-9999", application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => f.CreateService().UpdateAsync(application.Id, ValidUpdate("APP-9999"));

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already exists*");
    }

    [Fact]
    public async Task Update_skips_the_uniqueness_check_when_the_number_is_unchanged()
    {
        var f = new Fixture();
        var application = Existing("APP-0001");
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        var response = await f.CreateService().UpdateAsync(application.Id, ValidUpdate("APP-0001"));

        response.ApplicationNumber.Should().Be("APP-0001");
        f.Repository.Verify(
            r => r.ApplicationNumberExistsAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_treats_a_case_only_change_as_unchanged()
    {
        var f = new Fixture();
        var application = Existing("APP-0001");
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);

        await f.CreateService().UpdateAsync(application.Id, ValidUpdate("app-0001"));

        f.Repository.Verify(
            r => r.ApplicationNumberExistsAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_throws_not_found_for_an_unknown_id()
    {
        var f = new Fixture();
        f.Repository.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((InsuranceApplication?)null);

        var act = () => f.CreateService().UpdateAsync(Guid.NewGuid(), ValidUpdate());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // -----------------------------------------------------------------------------------
    // Delete
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_removes_the_application_and_saves()
    {
        var f = new Fixture();
        var application = Existing();
        f.Repository.Setup(r => r.GetByIdAsync(application.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(application);
        f.Repository.Setup(r => r.Remove(application));

        await f.CreateService().DeleteAsync(application.Id);

        f.Repository.Verify(r => r.Remove(application), Times.Once);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Delete_throws_not_found_for_an_unknown_id()
    {
        var f = new Fixture();
        f.Repository.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((InsuranceApplication?)null);

        var act = () => f.CreateService().DeleteAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
        f.Repository.Verify(r => r.Remove(It.IsAny<InsuranceApplication>()), Times.Never);
    }
}
