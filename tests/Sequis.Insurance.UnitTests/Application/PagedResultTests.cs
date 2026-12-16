using FluentAssertions;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Common;

namespace Sequis.Insurance.UnitTests.Application;

/// <summary>
/// Covers the pagination contract from Section 2 and the <c>{ "data": [...] }</c> envelope.
/// </summary>
public sealed class PagedResultTests
{
    // -----------------------------------------------------------------------------------
    // Query defaults
    // -----------------------------------------------------------------------------------

    [Fact]
    public void ApplicationQuery_defaults_match_the_specification()
    {
        var query = new ApplicationQuery();

        query.Page.Should().Be(1);
        query.PageSize.Should().Be(10);
        query.Status.Should().BeNull();
        query.Sort.Should().BeNull();
        query.SortDirection.Should().Be(ApplicationSortDirection.Desc);
    }

    [Theory]
    [InlineData("createdAt asc", ApplicationSortDirection.Asc)]
    [InlineData("CREATEDAT ASC", ApplicationSortDirection.Asc)]
    [InlineData("  createdAt asc  ", ApplicationSortDirection.Asc)]
    [InlineData("createdAt desc", ApplicationSortDirection.Desc)]
    [InlineData(null, ApplicationSortDirection.Desc)]
    [InlineData("", ApplicationSortDirection.Desc)]
    public void SortDirection_is_derived_from_the_sort_parameter(
        string? sort,
        ApplicationSortDirection expected)
    {
        new ApplicationQuery { Sort = sort }.SortDirection.Should().Be(expected);
    }

    // -----------------------------------------------------------------------------------
    // Metadata
    // -----------------------------------------------------------------------------------

    [Fact]
    public void TotalPages_rounds_up()
    {
        new PagedResult<int>(new[] { 1, 2 }, 1, 10, 25).TotalPages.Should().Be(3);
        new PagedResult<int>(new[] { 1, 2 }, 1, 10, 20).TotalPages.Should().Be(2);
        new PagedResult<int>(new[] { 1, 2 }, 1, 10, 0).TotalPages.Should().Be(0);
    }

    [Fact]
    public void TotalPages_is_zero_when_the_page_size_is_not_positive()
    {
        new PagedResult<int>(Array.Empty<int>(), 1, 0, 25).TotalPages.Should().Be(0);
    }

    [Fact]
    public void HasPrevious_and_HasNext_describe_the_position_in_the_result_set()
    {
        var first = new PagedResult<int>(new[] { 1 }, 1, 10, 25);
        first.HasPrevious.Should().BeFalse();
        first.HasNext.Should().BeTrue();

        var middle = new PagedResult<int>(new[] { 1 }, 2, 10, 25);
        middle.HasPrevious.Should().BeTrue();
        middle.HasNext.Should().BeTrue();

        var last = new PagedResult<int>(new[] { 1 }, 3, 10, 25);
        last.HasPrevious.Should().BeTrue();
        last.HasNext.Should().BeFalse();
    }

    [Fact]
    public void Item_numbers_are_one_based_and_clamped_to_the_total_count()
    {
        var result = new PagedResult<int>(new[] { 1, 2, 3, 4, 5 }, 3, 10, 25);

        result.FirstItemNumber.Should().Be(21);
        result.LastItemNumber.Should().Be(25);
    }

    [Fact]
    public void Item_numbers_are_zero_for_an_empty_result()
    {
        var result = PagedResult<int>.Empty(1, 10);

        result.FirstItemNumber.Should().Be(0);
        result.LastItemNumber.Should().Be(0);
        result.Items.Should().BeEmpty();
        result.TotalCount.Should().Be(0);
    }

    [Fact]
    public void Map_projects_items_and_preserves_metadata()
    {
        var source = new PagedResult<int>(new[] { 1, 2, 3 }, 2, 10, 25);

        var mapped = source.Map(i => i * 10);

        mapped.Items.Should().Equal(10, 20, 30);
        mapped.Page.Should().Be(2);
        mapped.PageSize.Should().Be(10);
        mapped.TotalCount.Should().Be(25);
        mapped.TotalPages.Should().Be(3);
    }

    // -----------------------------------------------------------------------------------
    // Response envelopes
    // -----------------------------------------------------------------------------------

    [Fact]
    public void ListResponse_wraps_items_in_a_data_array()
    {
        var response = new ListResponse<string>(new[] { "a", "b" });

        response.Data.Should().Equal("a", "b");
    }

    [Fact]
    public void ListResponse_Empty_returns_an_empty_data_array()
    {
        ListResponse<string>.Empty().Data.Should().BeEmpty();
    }

    [Fact]
    public void PaginationMetadata_is_copied_from_the_paged_result()
    {
        var result = new PagedResult<int>(new[] { 1, 2 }, 2, 10, 25);

        var metadata = PaginationMetadata.From(result);

        metadata.Page.Should().Be(2);
        metadata.PageSize.Should().Be(10);
        metadata.TotalCount.Should().Be(25);
        metadata.TotalPages.Should().Be(3);
        metadata.HasPrevious.Should().BeTrue();
        metadata.HasNext.Should().BeTrue();
        metadata.FirstItemNumber.Should().Be(11);
        metadata.LastItemNumber.Should().Be(20);
    }

    [Fact]
    public void PagedResponse_projects_items_and_keeps_the_pagination_block()
    {
        var result = new PagedResult<int>(new[] { 1, 2 }, 1, 10, 2);

        var response = PagedResponse<string>.From(result, i => $"item-{i}");

        response.Data.Should().Equal("item-1", "item-2");
        response.Pagination.TotalCount.Should().Be(2);
        response.Pagination.HasNext.Should().BeFalse();
    }

    [Fact]
    public void PagedResponse_Empty_reports_zero_total()
    {
        var response = PagedResponse<string>.Empty(1, 10);

        response.Data.Should().BeEmpty();
        response.Pagination.TotalCount.Should().Be(0);
        response.Pagination.TotalPages.Should().Be(0);
    }
}
