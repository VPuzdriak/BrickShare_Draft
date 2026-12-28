# Episode 02: Solution setup

**Length:** 12–14 minutes
**Code:** solution files, an empty Catalog API, one test project, a health endpoint
**Goal:** the viewer has a solution where every warning is an error, package versions live in one place, and the first test has gone from red to green.

---

## 1. Opening (0.5 min)

**On screen:** an old solution's build output, hundreds of yellow warnings scrolling by.

> We have all worked on a solution like this. Four hundred warnings, and nobody reads them. One of them is a real bug.
>
> Turning warnings into errors on an old codebase is a project of its own. On a new one it costs a few minutes. So we do it now, before there is any code to clean up.

**On screen:** the target layout.

```text
.
├── .editorconfig
├── .gitignore
├── BrickShare.slnx
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── src/
│   └── BrickShare.Catalog.Api/
└── tests/
    ├── .editorconfig
    └── BrickShare.Catalog.Api.Tests/
```

## 2. Pin the SDK (1.5 min)

Run everything from the repository root.

```bash
dotnet new gitignore --force
dotnet new global.json --sdk-version 11.0.100 --roll-forward latestFeature
```

> First, a `.gitignore`, so build output never gets committed. `--force` replaces the file if you already have an empty one.
>
> Then `global.json`. Without it, every machine builds with the newest SDK it happens to have. A new SDK can bring new warnings, and for us a warning is a broken build.

**On screen:** open `global.json` and add the `test` section.

```json
{
  "sdk": {
    "version": "11.0.100",
    "rollForward": "latestFeature"
  },
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

> `latestFeature` accepts any later .NET 11 SDK, but never .NET 12. The `test` section tells `dotnet test` to use Microsoft.Testing.Platform, the current test runner.

## 3. The solution and two projects (2.5 min)

```bash
dotnet new sln -n BrickShare --format slnx
dotnet new web -o src/BrickShare.Catalog.Api
```

> We use the `.slnx` format. It is already the default, but we say so in the command. It is short XML that you can read and merge, with no GUIDs.
>
> `web` is the empty ASP.NET Core template. We want to add every piece ourselves.

**On screen:** replace the contents of `src/BrickShare.Catalog.Api/BrickShare.Catalog.Api.csproj`.

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
</Project>
```

> The template put the target framework and a few other settings in here. They will be the same for every project, so they are about to move to one place.

For the test project we write the file by hand: `tests/BrickShare.Catalog.Api.Tests/BrickShare.Catalog.Api.Tests.csproj`.

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="AwesomeAssertions" />
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" />
    <PackageReference Include="xunit.v3.mtp-v2" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="../../src/BrickShare.Catalog.Api/BrickShare.Catalog.Api.csproj" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="AwesomeAssertions" />
    <Using Include="Xunit" />
  </ItemGroup>

</Project>
```

> An xUnit v3 test project is an executable, hence `OutputType`. `Mvc.Testing` lets a test start our API in memory. AwesomeAssertions lets us write checks that read like sentences. It is the free, community-maintained fork of FluentAssertions.
>
> Notice that there are no version numbers. That is deliberate, and we fix it in a moment.

```bash
dotnet sln add tests/BrickShare.Catalog.Api.Tests/BrickShare.Catalog.Api.Tests.csproj
```

> We add only the test project. `dotnet sln add` follows project references, so the API comes with it. If you add the API first, this command fails, saying the solution already contains it.

## 4. One place for settings (2.5 min)

```bash
dotnet new buildprops
```

**On screen:** open the new `Directory.Build.props` and fill it in.

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>

    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="SonarAnalyzer.CSharp" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

> MSBuild finds this file by walking up from each project, so every project under this folder gets these settings.
>
> `TreatWarningsAsErrors` is the strict part. `AnalysisLevel` turns on the recommended set of .NET's own analyzers. `EnforceCodeStyleInBuild` runs the style rules during the build, not only in the editor.
>
> SonarAnalyzer adds several hundred rules for bugs and code smells. `PrivateAssets` says it is a tool for this build, not something our projects pass on.

```bash
dotnet new packagesprops
```

**On screen:** open the new `Directory.Packages.props` and add the versions.

```xml
<Project>
  <PropertyGroup>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageVersion Include="AwesomeAssertions" Version="9.6.0" />
    <PackageVersion Include="Microsoft.AspNetCore.Mvc.Testing" Version="11.0.1" />
    <PackageVersion Include="SonarAnalyzer.CSharp" Version="10.38.0.16364" />
    <PackageVersion Include="xunit.v3.mtp-v2" Version="4.0.4" />
  </ItemGroup>
</Project>
```

> This is Central Package Management, and the template has already switched it on. Projects say which packages they use. This file says which version. With three services and several test projects, we never want two versions of the same library by accident.

## 5. The first build fails (1.5 min)

```bash
dotnet new editorconfig
dotnet build
```

> `dotnet new editorconfig` gives us .NET's default style rules as a starting point. Now build.

**On screen:** the error.

```text
Program.cs(6,1): error S6966: Await RunAsync instead.
```

> We have not written a line of code, and the build is already broken. This is the template's own code. Sonar says: in a method that can be asynchronous, do not block. Without warnings as errors, this would have been one more yellow line.

**On screen:** in `Program.cs`, change `app.Run();` to:

```csharp
await app.RunAsync();
```

Build again: 0 warnings, 0 errors.

## 6. The first test (3.5 min)

> Now the first feature of BrickShare: a health endpoint. Azure and our pipeline will call it to ask whether the app is alive.
>
> We work test first. Write the test, watch it fail, then write just enough code to pass.

**On screen:** create `tests/BrickShare.Catalog.Api.Tests/HealthTests.cs`.

```csharp
using System.Net;

using Microsoft.AspNetCore.Mvc.Testing;

namespace BrickShare.Catalog.Api.Tests;

public class HealthTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_endpoint_returns_ok()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/health", UriKind.Relative),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
```

> `WebApplicationFactory` runs the real application, with its real `Program.cs`, without opening a network port.

```bash
dotnet test
```

**On screen:** the error.

```text
error CA1707: Remove the underscores from member name ... Health_endpoint_returns_ok()
```

> Not the failure we wanted. The analyzer does not like underscores in names. For production code it is right. For tests, a name that reads like a sentence is worth more.
>
> So we relax this one rule, for tests only.

**On screen:** create `tests/.editorconfig`.

```ini
# Test names read as sentences: Method_condition_result
[*.cs]
dotnet_diagnostic.CA1707.severity = none
```

> Do this whenever a rule does not fit: turn off one rule, in the smallest place, and write down why. Do not turn off warnings as errors.

Run `dotnet test` again.

```text
Expected response.StatusCode to be HttpStatusCode.OK {value: 200},
but found HttpStatusCode.NotFound {value: 404}.
```

> Now it fails for the right reason. There is no `/health`.

**On screen:** `src/BrickShare.Catalog.Api/Program.cs`, complete.

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health");

await app.RunAsync();
```

```bash
dotnet test
```

> Green. We use ASP.NET Core's health checks instead of a hand-written endpoint. Today it only says the process is up. The "Hello World" line is gone; we do not need it.

## 7. See it run, and wrap up (1 min)

```bash
dotnet run --project src/BrickShare.Catalog.Api --urls http://localhost:5080
```

In a second terminal:

```bash
curl http://localhost:5080/health
```

> `Healthy`. Remember this address. In a few episodes the same request goes to Azure.

**On screen:** what we have.

- SDK pinned in `global.json`
- Settings in `Directory.Build.props`, versions in `Directory.Packages.props`
- Warnings are errors, with the .NET and Sonar analyzers
- One API, one test project, one passing test

> Commit this. Next episode we give the catalog its first real endpoints: add a set and read it back, test first. See you there.
