using System.Net;

using BrickShare.Catalog.Api.LegoSets;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BrickShare.Catalog.Api.Tests;

public sealed class LegoSetEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Adding_a_set_returns_created_with_its_location()
    {
        using var client = factory.CreateClient();
        var set = new LegoSet("10294-1", "Titanic");

        using var response = await client.PostAsJsonAsync(
            new Uri("/sets", UriKind.Relative),
            set,
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().Be(new Uri("/sets/10294-1", UriKind.Relative));
    }

    [Fact]
    public async Task An_added_set_can_be_read_back()
    {
        using var client = factory.CreateClient();
        var set = new LegoSet("76405-1", "Hogwarts Express");
        using var created = await client.PostAsJsonAsync(
            new Uri("/sets", UriKind.Relative),
            set,
            TestContext.Current.CancellationToken);

        var found = await client.GetFromJsonAsync<LegoSet>(created.Headers.Location,
            TestContext.Current.CancellationToken);

        found.Should().Be(set);
    }

    [Fact]
    public async Task Reading_an_unknown_set_returns_not_found()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/sets/99999-1", UriKind.Relative),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Adding_the_same_number_twice_returns_conflict()
    {
        using var client = factory.CreateClient();
        var set = new LegoSet("10305-1", "Lion Knights' Castle");
        using var first = await client.PostAsJsonAsync(
            new Uri("/sets", UriKind.Relative),
            set,
            TestContext.Current.CancellationToken);

        using var second = await client.PostAsJsonAsync(
            new Uri("/sets", UriKind.Relative),
            set with { Name = "Something else" },
            TestContext.Current.CancellationToken);

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("", "Titanic", "number")]
    [InlineData("75192-1", "", "name")]
    public async Task Adding_a_set_without_number_or_name_returns_bad_request(
        string number,
        string name,
        string invalidField)
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/sets", new LegoSet(number, name), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problemDetails = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(
            TestContext.Current.CancellationToken);
        problemDetails!.Errors.Keys.Should().Equal(invalidField);
    }
}