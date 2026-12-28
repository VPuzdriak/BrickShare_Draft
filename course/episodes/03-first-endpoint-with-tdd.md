# Episode 03: First endpoint with TDD

**Length:** 14–15 minutes
**Code:** `POST /sets` and `GET /sets/{number}` in the Catalog API, stored in memory, with endpoint tests
**Goal:** the viewer can grow a minimal API one failing test at a time.

---

## 1. Opening (0.5 min)

**On screen:** the two requests we are about to build.

```text
POST /sets              add a set to the catalog
GET  /sets/{number}     read it back
```

> Last episode we built a solution that does not tolerate warnings. Now the catalog gets its first real feature: the store manager adds a set, and we can read it back.
>
> For now a set is a number and a name, and we keep it in memory. Postgres comes later, and Rebrickable will fill in the name for us. Today is about the way we work: a test first, then just enough code to make it pass.

## 2. The first test (2 min)

**On screen:** create `tests/BrickShare.Catalog.Api.Tests/LegoSetEndpointTests.cs`.

```csharp
using System.Net;
using System.Net.Http.Json;

using BrickShare.Catalog.Api.LegoSets;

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
}
```

> Read the test as a specification. I post a set. The API answers `201 Created`, and the `Location` header tells me where the new set lives.
>
> `10294-1` is a real set number. The part after the dash is the version, and it is how Rebrickable identifies sets.

```bash
dotnet test
```

**On screen:** the error.

```text
error CS0234: The type or namespace name 'LegoSets' does not exist in the namespace 'BrickShare.Catalog.Api'
```

> It does not even compile. That counts as a failing test. The test is the first user of `LegoSet`, so now we know what it has to look like.

**On screen:** create `src/BrickShare.Catalog.Api/LegoSets/LegoSet.cs`.

```csharp
namespace BrickShare.Catalog.Api.LegoSets;

public sealed record LegoSet(string Number, string Name);
```

> We call it `LegoSet`, not `Set`. `Set` already means too many things in programming.
>
> The record is `sealed`, as our classes will be. Nothing is meant to inherit from them.
>
> We also group by feature. Everything about sets goes into one `LegoSets` folder, instead of separate folders for models and endpoints.

Run `dotnet test` again.

```text
Expected response.StatusCode to be HttpStatusCode.Created {value: 201},
but found HttpStatusCode.NotFound {value: 404}.
```

> Now it fails for the right reason: there is no endpoint.

## 3. Add a set (1.5 min)

**On screen:** create `src/BrickShare.Catalog.Api/LegoSets/LegoSetEndpoints.cs`.

```csharp
using Microsoft.AspNetCore.Http.HttpResults;

namespace BrickShare.Catalog.Api.LegoSets;

public static class LegoSetEndpoints
{
    public static IEndpointRouteBuilder MapLegoSetEndpoints(this IEndpointRouteBuilder app)
    {
        var sets = app.MapGroup("/sets");

        sets.MapPost("/", Add);

        return app;
    }

    private static Created<LegoSet> Add(LegoSet set) =>
        TypedResults.Created($"/sets/{set.Number}", set);
}
```

**On screen:** `Program.cs`, add the `using` and the mapping.

```csharp
using BrickShare.Catalog.Api.LegoSets;

// ...

app.MapHealthChecks("/health");

app.MapLegoSetEndpoints();
```

> `MapGroup` gives all set endpoints a common prefix. The handler is an ordinary method, so `Program.cs` stays short.
>
> We return `TypedResults`, and the return type says exactly what can come back. The compiler holds us to it, and OpenAPI tools can read it.

Run `dotnet test`: green.

> Look at what we wrote. It says "created" and stores nothing. That is allowed: no test asks for more. So let's write one that does.

## 4. Read it back (3 min)

**On screen:** add a second test to the class.

```csharp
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
```

> We follow the `Location` header, as a client would. Records compare by value, so one line checks the number and the name.
>
> Notice the different set number. `IClassFixture` starts one application and shares it between all tests in this class, so whatever one test stores, the others can see. Each test uses its own number and they stay out of each other's way.

Run `dotnet test`.

```text
Response status code does not indicate success: 404 (Not Found).
```

> Now we need somewhere to keep sets.

**On screen:** create `src/BrickShare.Catalog.Api/LegoSets/LegoSetStore.cs`.

```csharp
using System.Collections.Concurrent;

namespace BrickShare.Catalog.Api.LegoSets;

public sealed class LegoSetStore
{
    private readonly ConcurrentDictionary<string, LegoSet> _sets = new();

    public void Add(LegoSet set) =>
        _sets[set.Number] = set;

    public LegoSet? Find(string number) =>
        _sets.GetValueOrDefault(number);
}
```

> A dictionary, keyed by set number. It is a `ConcurrentDictionary` because a web server handles many requests at the same time, and a plain `Dictionary` can be corrupted by that.
>
> There is no interface and no repository. When the database arrives, this class goes away, and our tests will not notice, because they only speak HTTP.

**On screen:** in `LegoSetEndpoints.cs`, map the second route and use the store.

```csharp
sets.MapPost("/", Add);
sets.MapGet("/{number}", Get);
```

```csharp
private static Created<LegoSet> Add(LegoSet set, LegoSetStore store)
{
    store.Add(set);

    return TypedResults.Created($"/sets/{set.Number}", set);
}

private static Results<Ok<LegoSet>, NotFound> Get(string number, LegoSetStore store) =>
    store.Find(number) is { } set
        ? TypedResults.Ok(set)
        : TypedResults.NotFound();
```

Run `dotnet test`.

```text
System.InvalidOperationException: Failure to infer one or more parameters.
```

> All three tests fail, even the health check. The API does not know that `LegoSetStore` is a service, so it cannot tell where that parameter should come from. One broken endpoint takes down the whole app, and a test tells us before a deployment does.

**On screen:** `Program.cs`.

```csharp
builder.Services.AddSingleton<LegoSetStore>();
```

> A singleton: one dictionary for the life of the application. With a scoped or transient registration, every request would get an empty one.

Run `dotnet test`: green.

## 5. The unhappy paths (2.5 min)

> What if the set is not there? We wrote that branch already. Let's pin it down.

**On screen:** add the test.

```csharp
[Fact]
public async Task Reading_an_unknown_set_returns_not_found()
{
    using var client = factory.CreateClient();

    using var response = await client.GetAsync(
        new Uri("/sets/99999-1", UriKind.Relative),
        TestContext.Current.CancellationToken);

    response.StatusCode.Should().Be(HttpStatusCode.NotFound);
}
```

> It passes straight away. A test you have never seen fail proves less, so be suspicious. Here it is fine: we know which line it covers, and it protects that line from now on.
>
> The next one is a real question. What if the manager adds the same number twice?

```csharp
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
```

```text
Expected second.StatusCode to be HttpStatusCode.Conflict {value: 409},
but found HttpStatusCode.Created {value: 201}.
```

> Today the second request silently overwrites the first. A set is added once, so the second attempt gets `409 Conflict`.

**On screen:** in `LegoSetStore.cs`, replace `Add`.

```csharp
public bool TryAdd(LegoSet set) =>
    _sets.TryAdd(set.Number, set);
```

**On screen:** in `LegoSetEndpoints.cs`, replace the `Add` handler.

```csharp
private static Results<Created<LegoSet>, Conflict> Add(LegoSet set, LegoSetStore store) =>
    store.TryAdd(set)
        ? TypedResults.Created($"/sets/{set.Number}", set)
        : TypedResults.Conflict();
```

> `TryAdd` checks and adds in one step. If we checked first and added afterwards, two requests arriving together could both pass the check.

Run `dotnet test`: green.

## 6. Reject bad input (3 min)

> One more. A set with no number, or no name, is not a set.

**On screen:** add the test.

```csharp
[Theory]
[InlineData("", "Titanic")]
[InlineData("75192-1", "")]
public async Task Adding_a_set_without_number_or_name_returns_bad_request(
    string number,
    string name)
{
    using var client = factory.CreateClient();

    using var response = await client.PostAsJsonAsync(
        "/sets", new LegoSet(number, name), TestContext.Current.CancellationToken);

    response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
}
```

> A `Theory` runs the same test with different data. Two cases, one method.

Run `dotnet test`: both cases fail with `201 Created`.

**On screen:** `LegoSet.cs`.

```csharp
using System.ComponentModel.DataAnnotations;

namespace BrickShare.Catalog.Api.LegoSets;

public sealed record LegoSet(
    [Required] string Number,
    [Required] string Name);
```

Run `dotnet test`: still red.

> The attributes only describe the rules. Something has to check them.

**On screen:** `Program.cs`, above the `LegoSetStore` registration.

```csharp
builder.Services.AddValidation();
```

Run `dotnet test`: 7 passed.

> `AddValidation` is built into minimal APIs. It checks the attributes before our handler runs and answers `400` with the details. The handler never sees an invalid set.

**On screen:** send an invalid set and look at the body.

```json
"errors": { "Number": ["The Number field is required."] }
```

> Look at the key. The client sent `number`, and we complain about `Number`. A client that wants to show the message next to the right field would not find it. That is a bug, so it gets a test.

**On screen:** extend the theory: a third parameter, and two more lines at the end. Add `using Microsoft.AspNetCore.Http;` at the top of the file.

```csharp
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
```

```text
Expected problemDetails!.Errors.Keys to be equal to {"number"}, but {"Number"} differs at index 0.
```

> Validation reports the C# property names. Our JSON turns property names into camel case, but `errors` is a dictionary, and dictionary keys have their own setting. We turn it on.

**On screen:** `Program.cs`, complete.

```csharp
using System.Text.Json;

using BrickShare.Catalog.Api.LegoSets;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddSingleton<LegoSetStore>();

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapLegoSetEndpoints();

await app.RunAsync();
```

Run `dotnet test`: 7 passed.

> This applies to the whole API, so every error response is covered. It also applies to any other dictionary we return. If one ever has keys that must stay exactly as they are, this is the line to remember.

## 7. See it run, and wrap up (1.5 min)

```bash
dotnet run --project src/BrickShare.Catalog.Api --urls http://localhost:5080
```

In a second terminal:

```bash
curl -i http://localhost:5080/sets \
  -H 'Content-Type: application/json' \
  -d '{"number":"10294-1","name":"Titanic"}'

curl -i http://localhost:5080/sets/10294-1

curl -i http://localhost:5080/sets \
  -H 'Content-Type: application/json' \
  -d '{"number":"","name":"Titanic"}'
```

**On screen:** point at `201 Created` with its `Location` header, then `200 OK`, then the validation error.

```json
{"title":"One or more validation errors occurred.","status":400,"errors":{"number":["The Number field is required."]}}
```

> Stop the app, start it again, and ask for the set: `404`. Everything lives in memory. That is fine for now, and we fix it when Postgres arrives.
>
> Also notice that anyone can add a set. Staff sign-in comes later too.

**On screen:** what we have.

- Two endpoints, grouped in a `LegoSets` folder
- `201`, `200`, `404`, `409` and `400`, each covered by a test
- Tests that speak only HTTP, so we can change the storage without rewriting them

> Commit this. Our API works on one machine: ours. In the next episode we start moving it to Azure, with Terraform and a safe place to keep its state. See you there.
