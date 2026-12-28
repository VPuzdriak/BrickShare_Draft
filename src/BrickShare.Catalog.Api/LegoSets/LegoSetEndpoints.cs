using Microsoft.AspNetCore.Http.HttpResults;

namespace BrickShare.Catalog.Api.LegoSets;

public static class LegoSetEndpoints
{
    public static IEndpointRouteBuilder MapLegoSetEndpoints(this IEndpointRouteBuilder app)
    {
        var sets = app.MapGroup("/sets");

        sets.MapPost("/", Add);
        sets.MapGet("/{number}", Get);

        return app;
    }

    private static Results<Created<LegoSet>, Conflict> Add(LegoSet set, LegoSetStore store) =>
        store.TryAdd(set)
            ? TypedResults.Created($"/sets/{set.Number}", set)
            : TypedResults.Conflict();

    private static Results<Ok<LegoSet>, NotFound> Get(string number, LegoSetStore store) =>
        store.Find(number) is { } set
            ? TypedResults.Ok(set)
            : TypedResults.NotFound();
}