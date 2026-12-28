# Episode 06: App Service

**Length:** 12–14 minutes
**Code:** `infra/bootstrap` (one resource provider), `infra/main` (plan and web app), `.github/workflows/azure.yml` (now applies)
**Goal:** Terraform, run by the pipeline, creates a web app for the Catalog API, and we deploy our code to it once by hand.

**You need:** what you had in episode 05, and Azure CLI 2.48.1 or later.

---

## 1. Opening (1 min)

**On screen:** `curl http://localhost:5287/health` answering `Healthy`.

> The Catalog API works on our machine. Today it gets a home in Azure.
>
> We start with Azure App Service: you give it your published application, and it runs it. No virtual machine to patch, no web server to install. Later we put the API in a container. First, plain code.

## 2. Plan and web app (1.5 min)

**On screen:** two boxes.

```text
App Service plan        the machine: size, operating system, price
└── Web app             the application: URL, settings, runtime, identity
```

> App Service has two parts. The **plan** is the computer you rent. The **web app** is what runs on it. Several web apps can share one plan.
>
> You pay for the plan, not the app. A stopped web app on a running plan still costs money.
>
> We take Linux, size **B1**. It is the smallest tier we want for health checks and an app that stays loaded. It is billed for as long as it exists, so look at the price for your region.

## 3. Register the resource provider (1 min)

**On screen:** in `infra/bootstrap/versions.tf`, extend the list.

```hcl
  resource_providers_to_register = ["Microsoft.Storage", "Microsoft.ManagedIdentity", "Microsoft.Web"]
```

> App Service lives in the `Microsoft.Web` provider. Registering it is a right on the whole subscription, which our pipeline does not have. So we do it here, as ourselves.

**On screen:** terminal, from the repository root.

```bash
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)

cd infra/bootstrap
terraform plan -out=bootstrap.tfplan
terraform apply bootstrap.tfplan
```

> The plan shows no resource changes. Registration is something the provider does for itself when it starts. Check that it worked:

```bash
az provider show --namespace Microsoft.Web --query registrationState --output tsv
```

```text
Registered
```

> If it says `Registering`, give it a minute.

## 4. The plan and the web app (3.5 min)

**On screen:** create `infra/main/app_service.tf`, block by block.

```hcl
data "azurerm_client_config" "current" {}

locals {
  # Web app names are global, so derive a suffix from the subscription.
  suffix = substr(sha1(data.azurerm_client_config.current.subscription_id), 0, 8)
}

resource "azurerm_service_plan" "main" {
  name                = "asp-brickshare"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  os_type             = "Linux"
  sku_name            = "B1"
}
```

> A web app's name becomes part of its address, so it has to be unique across all of Azure. We use the same trick as for the storage account.
>
> The location comes from the resource group, which `main` only reads.

```hcl
resource "azurerm_linux_web_app" "catalog" {
  name                = "app-brickshare-catalog-${local.suffix}"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  service_plan_id     = azurerm_service_plan.main.id

  https_only = true

  ftp_publish_basic_authentication_enabled       = false
  webdeploy_publish_basic_authentication_enabled = false

  site_config {
    ftps_state                        = "Disabled"
    health_check_path                 = "/health"
    health_check_eviction_time_in_min = 5

    application_stack {
      dotnet_version = "11.0"
    }
  }
}
```

> `https_only` redirects plain HTTP to HTTPS.
>
> The next two lines matter. By default a web app has a publishing username and password that lets whoever holds them upload code. We switch that off, for FTP and for the deployment endpoint. To deploy, you now need an Entra ID identity with a role. FTP itself is switched off too.
>
> `health_check_path` tells App Service to call `/health`, the endpoint we built in episode 02. With more than one instance, one that keeps failing for five minutes is taken out of rotation. We have one instance, so today it only reports.
>
> `dotnet_version` picks the runtime that will run our code.

**On screen:** create `infra/main/outputs.tf`.

```hcl
output "catalog_app_name" {
  value = azurerm_linux_web_app.catalog.name
}

output "catalog_url" {
  value = "https://${azurerm_linux_web_app.catalog.default_hostname}"
}
```

```bash
cd ../main
terraform init
terraform fmt
terraform validate
terraform plan
```

```text
Plan: 2 to add, 0 to change, 0 to destroy.
```

> Two to add: the plan and the web app. We read the plan here, on our machine, and we do **not** apply it. From today the pipeline does that.

## 5. Let the pipeline apply (2 min)

**On screen:** replace `.github/workflows/azure.yml`.

```yaml
name: Azure

on:
  push:
    branches:
      - main
  workflow_dispatch:

permissions:
  contents: read
  id-token: write

concurrency:
  group: azure

env:
  ARM_USE_OIDC: true
  ARM_CLIENT_ID: ${{ vars.AZURE_CLIENT_ID }}
  ARM_TENANT_ID: ${{ vars.AZURE_TENANT_ID }}
  ARM_SUBSCRIPTION_ID: ${{ vars.AZURE_SUBSCRIPTION_ID }}

jobs:
  infrastructure:
    runs-on: ubuntu-latest
    defaults:
      run:
        working-directory: infra/main
    steps:
      - uses: actions/checkout@v7

      - uses: hashicorp/setup-terraform@v4
        with:
          terraform_version: "~1.15"

      - run: terraform init -input=false -lockfile=readonly
      - run: terraform plan -input=false -out=main.tfplan
      - run: terraform apply -input=false main.tfplan
```

> Plan to a file, then apply that file. What runs is what the log shows.
>
> `concurrency` makes a second run wait for the first, so two merges never apply at the same time.
>
> Nothing else changes. The identity from last episode is already **Contributor** on the resource group, and that is enough for a plan and a web app.

**On screen:** commit, push, open a pull request, merge it, open the run.

```text
Apply complete! Resources: 2 added, 0 changed, 0 destroyed.
```

> We created resources in Azure by merging a pull request. Nobody clicked anything, and nobody typed a password.

**On screen:** the URL in a browser, showing the App Service placeholder page.

> The app exists, and it is empty.

## 6. Deploy the code, by hand (2.5 min)

> Terraform creates the place. It does not put our code there. Next episode the pipeline does that. Today we do it once ourselves, so you see there is no magic in it.

**On screen:** terminal, from the repository root.

```bash
dotnet publish src/BrickShare.Catalog.Api -c Release -o artifacts/publish
(cd artifacts/publish && zip -r ../catalog.zip .)
```

> `publish` produces everything needed to run the app. We zip the **contents** of the folder, not the folder itself. `artifacts/` is already in `.gitignore`.
>
> On Windows, use `Compress-Archive -Path artifacts/publish/* -DestinationPath artifacts/catalog.zip`.

```bash
APP=$(terraform -chdir=infra/main output -raw catalog_app_name)
URL=$(terraform -chdir=infra/main output -raw catalog_url)

az webapp deploy --resource-group rg-brickshare --name $APP \
  --src-path artifacts/catalog.zip --type zip
```

> The CLI signs in to the deployment endpoint with our Entra ID token. It works with the publishing password switched off.

```bash
curl $URL/health
```

```text
Healthy
```

> That is our API, in Azure. The first request can take a while, because the app is starting.

```bash
curl -i $URL/sets -H "Content-Type: application/json" \
  -d '{"number":"10294-1","name":"Titanic"}'

curl $URL/sets/10294-1
```

> A set goes in and comes back out. Two honest warnings. The store is still in memory, so a restart forgets everything; Postgres fixes that. And anyone who knows the address can add a set; we lock that down when we get to identity. Until then, put nothing there that you care about.

**If `/health` does not answer:**

```bash
az webapp log config --resource-group rg-brickshare --name $APP --docker-container-logging filesystem
az webapp log tail --resource-group rg-brickshare --name $APP
```

> This shows the output of the app as it starts. The reason is usually in the last few lines.

**Check before recording:** `azurerm` 5.16 writes the runtime as `DOTNETCORE|11.0`, while `az webapp list-runtimes --os linux` calls it `dotnet:11`. The portal may show the stack as unknown ([provider issue 34186](https://github.com/hashicorp/terraform-provider-azurerm/issues/34186)). Run this section for real first. If the app exits with code 150, the image in your region does not have the .NET 11 runtime the app was built for.

## 7. Wrap up (0.5 min)

- A Linux App Service plan and a web app, described in Terraform
- Created by the pipeline, from `main`
- HTTPS only, FTP off, no publishing password
- Code deployed once, by hand

> Copying zip files by hand gets old quickly, and nothing stopped us from deploying code that fails its tests. Next episode: the pipeline builds, tests and deploys.
