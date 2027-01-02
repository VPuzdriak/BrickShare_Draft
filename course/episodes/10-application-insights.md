# Episode 10: Application Insights

**Length:** 11–12 minutes
**Code:** `src/BrickShare.ServiceDefaults` (new), `src/BrickShare.Catalog.Api`, `infra/bootstrap`, `infra/main`
**Goal:** requests to the API in Azure show up in Application Insights, sent with a managed identity and no key.

**You need:** what you had in episode 09.

---

## 1. Opening (0.5 min)

**On screen:** the log stream from the end of episode 09.

> Our API runs in Azure, and all we can see is its console. We cannot answer simple questions. How many requests came in? Which ones failed? How long did they take?
>
> Today we add **OpenTelemetry** to the code and send the data to **Application Insights**.

## 2. The pieces (1 min)

**On screen:**

```text
Catalog API ── OpenTelemetry ──►  Application Insights  ──►  Log Analytics workspace
(web app identity)                (where we look)            (where the data is stored)
```

> OpenTelemetry is the vendor-neutral standard for three signals: **traces**, **metrics** and **logs**. .NET produces them with its own types, `Activity`, `Meter` and `ILogger`. OpenTelemetry collects them and exports them.
>
> Azure's side has two resources. A **Log Analytics workspace** stores the data. **Application Insights** sits on top of it and gives us the views: requests, failures, performance.
>
> We will have three services. All of them need this setup, so we write it once, in a shared project called **service defaults**.

## 3. The service defaults project (1.5 min)

**On screen:** create `src/BrickShare.ServiceDefaults/BrickShare.ServiceDefaults.csproj`.

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>

</Project>
```

**On screen:** terminal, from the repository root.

```bash
dotnet sln BrickShare.slnx add src/BrickShare.ServiceDefaults
dotnet add src/BrickShare.Catalog.Api reference src/BrickShare.ServiceDefaults

dotnet add src/BrickShare.ServiceDefaults package OpenTelemetry.Extensions.Hosting
dotnet add src/BrickShare.ServiceDefaults package OpenTelemetry.Instrumentation.AspNetCore
dotnet add src/BrickShare.ServiceDefaults package OpenTelemetry.Instrumentation.Http
dotnet add src/BrickShare.ServiceDefaults package Azure.Monitor.OpenTelemetry.AspNetCore
dotnet add src/BrickShare.ServiceDefaults package Azure.Identity
```

> A class library, with a reference to the ASP.NET Core framework so it can work with `WebApplication`. The target framework and the analyzers come from `Directory.Build.props`, and the package versions land in `Directory.Packages.props`.
>
> Two instrumentation packages watch incoming and outgoing HTTP. The Azure Monitor package is the exporter. `Azure.Identity` is how we sign in.

## 4. Set up telemetry (3 min)

**On screen:** create `src/BrickShare.ServiceDefaults/ServiceDefaultsExtensions.cs`.

```csharp
using Azure.Identity;
using Azure.Monitor.OpenTelemetry.AspNetCore;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OpenTelemetry.Trace;

namespace BrickShare.ServiceDefaults;

public static class ServiceDefaultsExtensions
{
    private const string HealthPath = "/health";

    public static IHostApplicationBuilder AddServiceDefaults(this IHostApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks();

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var telemetry = builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments(HealthPath))
                .AddHttpClientInstrumentation());

        // Set in Azure by Terraform. Without it nothing leaves the process.
        if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        {
            telemetry.UseAzureMonitor(options =>
                options.Credential = new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned));
        }

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(HealthPath);

        return app;
    }
}
```

> Logs first: we keep the readable message and the scopes along with each entry.
>
> Then traces. A trace is made of **spans**, one for each step of a request. We record incoming requests and outgoing HTTP calls. The **filter** leaves out `/health`. App Service calls it all day, and we pay for data by the gigabyte.
>
> `UseAzureMonitor` adds the exporter for all three signals, plus metrics and a few things such as Live Metrics. It reads the connection string from the variable we check.
>
> We call it only when that variable is set. Without a connection string it fails at startup, and on our machines and in tests there is none.
>
> `Credential` is the important line. The application signs in with the web app's own identity. We name the kind of credential we want, a system-assigned managed identity, instead of letting `DefaultAzureCredential` try several.
>
> One thing to know before you wonder where your requests went: by default the exporter keeps at most about five traces per second, and drops the logs of the traces it drops. That is **sampling**. We have far less traffic than that.

**On screen:** change `src/BrickShare.Catalog.Api/Program.cs`.

```csharp
using System.Text.Json;

using BrickShare.Catalog.Api.LegoSets;
using BrickShare.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddValidation();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddSingleton<LegoSetStore>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.MapLegoSetEndpoints();

await app.RunAsync();
```

> The health checks move into the defaults too, since every service will have the same `/health`.

**On screen:** run `dotnet test`, all green.

> We write no new tests here. This is configuration of libraries, like Terraform, and we check it by the running result. The tests we have still show that the API starts and `/health` answers.

## 5. The Dockerfile (0.5 min)

**On screen:** add to `src/BrickShare.Catalog.Api/Dockerfile`, under the other `.csproj` copy and before `dotnet restore`.

```dockerfile
COPY src/BrickShare.ServiceDefaults/BrickShare.ServiceDefaults.csproj src/BrickShare.ServiceDefaults/
```

> The tests pass, and the image would still not build. We copy project files one by one so that restore is cached, and the new project has to be on the list. The `image` job in `.github/workflows/ci.yml` would catch this on the pull request.

## 6. Bootstrap: one more role, two providers (1 min)

**On screen:** in `infra/bootstrap/github.tf`, replace the `locals` block.

```hcl
locals {
  # Role definition IDs the pipeline may assign.
  pipeline_assignable_roles = join(", ", [
    "7f951dda-4ed3-4680-a7ca-43fe172d538d", # AcrPull
    "3913510d-42f4-4e42-8a64-420c390055eb", # Monitoring Metrics Publisher
  ])
}
```

**On screen:** in `infra/bootstrap/versions.tf`, extend the list of providers.

```hcl
  resource_providers_to_register = ["Microsoft.Storage", "Microsoft.ManagedIdentity", "Microsoft.Web", "Microsoft.ContainerRegistry", "Microsoft.OperationalInsights", "Microsoft.Insights"]
```

**On screen:** terminal, from the repository root.

```bash
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)
terraform -chdir=infra/bootstrap apply
```

> The plan replaces the pipeline's role administrator assignment, because a condition cannot be edited in place. As in episode 09, we apply this ourselves **before** we merge.

## 7. Terraform (2 min)

**On screen:** create `infra/main/monitoring.tf`.

```hcl
resource "azurerm_log_analytics_workspace" "main" {
  name                = "log-brickshare"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  sku                 = "PerGB2018"
  retention_in_days   = 30
  daily_quota_gb      = 1

  local_authentication_enabled = false
}

resource "azurerm_application_insights" "main" {
  name                = "appi-brickshare"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  workspace_id        = azurerm_log_analytics_workspace.main.id
  application_type    = "web"

  local_authentication_enabled = false
}

resource "azurerm_role_assignment" "catalog_telemetry" {
  scope                = azurerm_application_insights.main.id
  role_definition_name = "Monitoring Metrics Publisher"
  principal_id         = azurerm_linux_web_app.catalog.identity[0].principal_id
  principal_type       = "ServicePrincipal"
}
```

> `daily_quota_gb` is a safety net. If something logs in a loop, ingestion stops at one gigabyte for that day, and so does our bill.
>
> `local_authentication_enabled = false` is the point of this episode. By default anyone who has the connection string can send data to Application Insights. Now only a Microsoft Entra identity with the right role can.
>
> That role is **Monitoring Metrics Publisher**. The name says metrics, but it covers all telemetry. We give it to the web app's identity, on this one resource.

**On screen:** in `infra/main/app_service.tf`, change `app_settings`.

```hcl
  app_settings = {
    APPLICATIONINSIGHTS_CONNECTION_STRING = azurerm_application_insights.main.connection_string
    WEBSITES_PORT                         = "8080"
    WEBSITES_ENABLE_APP_SERVICE_STORAGE   = "false"
  }
```

> The connection string says **where** to send. With local authentication off, it no longer gives permission to send, so a plain app setting is fine.

## 8. Watch it work (1.5 min)

**On screen:** commit on a branch, push, open a pull request, wait for green, merge, wait for the CD run. Then in a terminal, from the repository root.

```bash
terraform -chdir=infra/main init
URL=$(terraform -chdir=infra/main output -raw catalog_url)

curl -X POST $URL/sets -H 'Content-Type: application/json' -d '{"number":"10294-1","name":"Titanic"}'
curl $URL/sets/10294-1
curl $URL/sets/99999-1
```

**On screen:** in the portal, open `appi-brickshare`, then **Logs**, and run:

```kusto
requests
| where timestamp > ago(30m)
| project timestamp, name, resultCode, duration
| order by timestamp desc
```

> Here are our three requests, with status and duration, and no health probes.
>
> Data takes a few minutes to arrive. A new role assignment also takes a while to work, so the very first minutes can be rejected. If nothing shows up after that, check the role assignment first.

**On screen:** open one request to show the end-to-end view, then **Live metrics**.

## 9. Wrap up (0.5 min)

- One shared project sets up health checks, traces, metrics and logs
- Health probes are left out of the traces
- The API sends telemetry with its managed identity
- Application Insights accepts nothing without one
- Locally, nothing is sent

> We can now see what our API does in Azure. It still forgets every set when it restarts. Next we give the catalog a real domain model, and after that a database.
