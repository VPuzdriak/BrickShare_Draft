# Episode 09: Container Registry

**Length:** 14–15 minutes
**Code:** `infra/bootstrap`, `infra/main`, and in `.github/workflows`: `ci.yml`, `cd.yml`, `infrastructure.yml`, `deploy.yml`
**Goal:** the pipeline pushes our image to Azure Container Registry, and App Service runs it, pulling with a managed identity.

**You need:** what you had in episode 08, and rights to assign roles in the subscription.

---

## 1. Opening (1 min)

**On screen:** `.github/workflows/ci.yml`, the `image` job.

> CI builds an image and throws it away. CD still deploys a zip file. So the container we worked on is not what runs in Azure.
>
> Today the image gets a home, a **container registry**. The pipeline pushes it there, and App Service pulls it from there. With no password anywhere.

## 2. Who needs which right (1 min)

**On screen:**

```text
pipeline identity  ── push ──►  Container Registry  ◄── pull ──  web app identity
   (Contributor)                                                    (AcrPull)
```

> Two identities touch the registry. The pipeline pushes. It already has **Contributor** on `rg-brickshare`, and in a registry with the default role-based permissions, that covers push.
>
> The web app pulls. It gets its own managed identity and one role, **AcrPull**.
>
> Someone has to give it that role, and we want Terraform in the pipeline to do it. Contributor cannot assign roles. That is the first thing to fix.

## 3. Bootstrap: let the pipeline assign one role (2 min)

**On screen:** add to `infra/bootstrap/github.tf`.

```hcl
locals {
  # Role definition IDs the pipeline may assign: AcrPull.
  pipeline_assignable_roles = "7f951dda-4ed3-4680-a7ca-43fe172d538d"
}

resource "azurerm_role_assignment" "github_role_admin" {
  scope                = azurerm_resource_group.main.id
  role_definition_name = "Role Based Access Control Administrator"
  principal_id         = azurerm_user_assigned_identity.github.principal_id
  principal_type       = "ServicePrincipal"

  condition_version = "2.0"
  condition         = <<-EOT
    (
      !(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})
      OR
      @Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId]
        ForAnyOfAnyValues:GuidEquals {${local.pipeline_assignable_roles}}
    )
    AND
    (
      !(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})
      OR
      @Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId]
        ForAnyOfAnyValues:GuidEquals {${local.pipeline_assignable_roles}}
    )
  EOT
}
```

> **Role Based Access Control Administrator** can create and delete role assignments. Without a limit, our pipeline could make itself Owner of the resource group. So we add a **condition**.
>
> Read it as two rules. When creating an assignment, the role being requested must be on our list. When deleting one, the role on the existing assignment must be on the list. Everything else the role allows is not affected.
>
> The list has one entry, the ID of AcrPull. Built-in role IDs are the same in every subscription. When a later episode needs the pipeline to assign another role, we add its ID here.

**On screen:** in `infra/bootstrap/versions.tf`, extend the list of providers to register.

```hcl
  resource_providers_to_register = ["Microsoft.Storage", "Microsoft.ManagedIdentity", "Microsoft.Web", "Microsoft.ContainerRegistry"]
```

**On screen:** terminal, from the repository root.

```bash
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)
terraform -chdir=infra/bootstrap init
terraform -chdir=infra/bootstrap apply
```

```text
Plan: 1 to add, 0 to change, 0 to destroy.
```

> We apply `infra/bootstrap` ourselves, as before, and we do it **before** we merge anything. The pipeline will need both the role and the registered provider.

## 4. The registry (2 min)

**On screen:** cut the `data "azurerm_client_config"` and `locals` blocks from `infra/main/app_service.tf`, and put them in `infra/main/main.tf`.

```hcl
data "azurerm_client_config" "current" {}

data "azurerm_resource_group" "main" {
  name = "rg-brickshare"
}

locals {
  # Some resource names are global, so derive a suffix from the subscription.
  suffix = substr(sha1(data.azurerm_client_config.current.subscription_id), 0, 8)
}
```

> The registry name has to be unique in all of Azure, like the web app name, so it needs the same suffix. A value that two files use should not hide in one of them, so we move it to `infra/main/main.tf`.
>
> Terraform reads all `.tf` files in a folder as one module. Moving a block between them changes nothing in the plan.

**On screen:** create `infra/main/container_registry.tf`.

```hcl
resource "azurerm_container_registry" "main" {
  # Registry names are global and allow only letters and digits.
  name                = "crbrickshare${local.suffix}"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  sku                 = "Basic"
  admin_enabled       = false
}

resource "azurerm_role_assignment" "catalog_acr_pull" {
  scope                = azurerm_container_registry.main.id
  role_definition_name = "AcrPull"
  principal_id         = azurerm_linux_web_app.catalog.identity[0].principal_id
  principal_type       = "ServicePrincipal"
}
```

> `Basic` is the smallest tier, and enough for us. It is billed per day, whether we push or not.
>
> `admin_enabled = false` means there is no registry user name and password. The only way in is a Microsoft Entra identity.
>
> The assignment gives the web app's identity `AcrPull` on this registry only. The identity does not exist yet. We add it now.

## 5. The web app (3 min)

**On screen:** in `infra/main/app_service.tf`, change `azurerm_linux_web_app.catalog`.

```hcl
  https_only = true

  identity {
    type = "SystemAssigned"
  }

  app_settings = {
    WEBSITES_PORT                       = "8080"
    WEBSITES_ENABLE_APP_SERVICE_STORAGE = "false"
  }

  ftp_publish_basic_authentication_enabled       = false
  webdeploy_publish_basic_authentication_enabled = false

  site_config {
    ftps_state                        = "Disabled"
    health_check_path                 = "/health"
    health_check_eviction_time_in_min = 5

    container_registry_use_managed_identity = true
  }

  lifecycle {
    # The pipeline decides which image runs.
    ignore_changes = [site_config[0].application_stack]
  }
```

> Four changes.
>
> A **system-assigned identity**. Azure creates it with the web app and deletes it with the web app.
>
> `WEBSITES_PORT` tells App Service which port the container listens on. For a custom container it assumes port 80, and ours listens on 8080.
>
> `WEBSITES_ENABLE_APP_SERVICE_STORAGE = "false"` means App Service does not mount its shared storage into the container. Our API keeps no files there. We write it down, because otherwise the setting shows up in Azure and every later plan wants to remove it.
>
> `container_registry_use_managed_identity` makes App Service sign in to the registry with that identity.
>
> And the `application_stack` block with `dotnet_version` is gone. That block says what the app runs. From now on it runs an image, and the image tag changes with every commit. So the pipeline sets it, and `ignore_changes` tells Terraform to leave it alone. Without that line, the next apply would try to undo the deployment.
>
> This also makes the switch gentle. Applying this does not touch the .NET stack that is running now. It changes only when the pipeline deploys the image.

**On screen:** add to `infra/main/outputs.tf`.

```hcl
output "registry_name" {
  value = azurerm_container_registry.main.name
}

output "registry_server" {
  value = azurerm_container_registry.main.login_server
}
```

**On screen:** in `.github/workflows/infrastructure.yml`, pass the two new values on. Add them next to the two we have, in all three places.

```yaml
    outputs:
      registry_name:
        value: ${{ jobs.apply.outputs.registry_name }}
      registry_server:
        value: ${{ jobs.apply.outputs.registry_server }}
```

```yaml
    outputs:
      registry_name: ${{ steps.terraform.outputs.registry_name }}
      registry_server: ${{ steps.terraform.outputs.registry_server }}
```

```yaml
          echo "registry_name=$(terraform output -raw registry_name)" >> "$GITHUB_OUTPUT"
          echo "registry_server=$(terraform output -raw registry_server)" >> "$GITHUB_OUTPUT"
```

**On screen:** terminal, from the repository root.

```bash
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)
terraform -chdir=infra/main init
terraform -chdir=infra/main apply -target=azurerm_linux_web_app.catalog
```

> One step by hand, before we merge. Our web app already exists without an identity. When Terraform adds a system-assigned identity to an existing app, the plan has no value for `principal_id`, and the pipeline would stop with `Missing required argument` on the role assignment.
>
> So we apply the web app alone, and the identity is there when the pipeline plans. `-target` limits the apply to one resource and what it depends on. Terraform warns that this is not for everyday use, and it is right. We need it once. If you create everything from scratch, you don't need it at all.

## 6. CI: build the image on pull requests only (1 min)

**On screen:** in `.github/workflows/ci.yml`, remove the `package` input, so the trigger is just `workflow_call:`. Delete the last three steps of the `build` job: publish, zip and upload. Then add a condition to the `image` job and change its tag.

```yaml
on:
  pull_request:
    branches:
      - main
  workflow_call:
```

```yaml
  image:
    if: github.event_name == 'pull_request'
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7

      - run: docker build -f src/BrickShare.Catalog.Api/Dockerfile -t brickshare-catalog:ci .
```

> CI has no access to Azure, so it cannot push. On a pull request it builds the image to prove that `src/BrickShare.Catalog.Api/Dockerfile` still works, and throws it away.
>
> When CD calls `.github/workflows/ci.yml`, we skip that. The deploy job builds the image anyway, and building it twice would check nothing new. There is nothing to package any more, so the input goes too.

## 7. Deploy: build, push and switch (2.5 min)

**On screen:** in `.github/workflows/cd.yml`, remove the `with` block from the `ci` job. Then change the `deploy` job: a new permission, two new inputs, and `artifact-name` is gone.

```yaml
  deploy:
    needs: infrastructure
    permissions:
      contents: read
      id-token: write
    uses: ./.github/workflows/deploy.yml
    with:
      app-name: ${{ needs.infrastructure.outputs.catalog_app_name }}
      app-url: ${{ needs.infrastructure.outputs.catalog_url }}
      registry-name: ${{ needs.infrastructure.outputs.registry_name }}
      registry-server: ${{ needs.infrastructure.outputs.registry_server }}
```

**On screen:** change `.github/workflows/deploy.yml`.

```yaml
name: Deploy

on:
  workflow_call:
    inputs:
      app-name:
        required: true
        type: string
      app-url:
        required: true
        type: string
      registry-name:
        required: true
        type: string
      registry-server:
        required: true
        type: string

jobs:
  web-app:
    runs-on: ubuntu-latest
    env:
      IMAGE: ${{ inputs.registry-server }}/brickshare-catalog:${{ github.sha }}
    steps:
      - uses: actions/checkout@v7

      - uses: azure/login@v3
        with:
          client-id: ${{ vars.AZURE_CLIENT_ID }}
          tenant-id: ${{ vars.AZURE_TENANT_ID }}
          subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID }}

      - run: az acr login --name ${{ inputs.registry-name }}

      - run: docker build -f src/BrickShare.Catalog.Api/Dockerfile -t "$IMAGE" .

      - run: docker push "$IMAGE"

      - run: >
          az webapp config set
          --resource-group rg-brickshare
          --name ${{ inputs.app-name }}
          --linux-fx-version "DOCKER|$IMAGE"

      - run: >
          curl --fail --silent --show-error
          --retry 10 --retry-delay 15 --retry-all-errors
          ${{ inputs.app-url }}/health
```

> The deploy job now needs the code, so it checks it out, and a called workflow needs `contents: read` from its caller for that.
>
> An image's name says where it lives. `IMAGE` is the registry's address, the name of our repository in it, and the commit SHA as the tag. From any running container we can tell which code it is.
>
> `az acr login` trades the Azure sign-in we already have for a short-lived registry token and gives it to Docker. No password, no secret in GitHub.
>
> Build with the same command as before, and push.
>
> Then one setting on the web app. `DOCKER|` followed by the image name means: run this container. App Service restarts and pulls it.
>
> The `curl` step stays.

## 8. Watch it work (2 min)

**On screen:** commit on a branch, push, open a pull request, wait for green, merge, open the CD run. Show the `terraform apply` log, then the push.

> Terraform creates the registry, the identity and the role assignment. The deploy job builds the image, pushes it and switches the app. The first switch can take a few minutes: a new role assignment is not effective at once, and the first pull is a cold one.

**On screen:** terminal, from the repository root.

```bash
terraform -chdir=infra/main init
APP=$(terraform -chdir=infra/main output -raw catalog_app_name)
ACR=$(terraform -chdir=infra/main output -raw registry_name)

az acr repository show-tags --name $ACR --repository brickshare-catalog --output tsv
az webapp config show --resource-group rg-brickshare --name $APP --query linuxFxVersion --output tsv
```

```text
3f2a9c1e...
DOCKER|crbrickshareb9473f09.azurecr.io/brickshare-catalog:3f2a9c1e...
```

> The registry holds our image, tagged with the commit, and the web app points at that tag.
>
> A green `/health` alone would not prove this: while a new container starts, the old one can still answer. So we also look at the log.

```bash
az webapp log config --resource-group rg-brickshare --name $APP --docker-container-logging filesystem
az webapp log tail --resource-group rg-brickshare --name $APP
```

> Here App Service pulls the image and starts the container, and there is our API saying it listens on port 8080. If the pull fails, this is where you read why. Check the `AcrPull` assignment first.

## 9. Wrap up (0.5 min)

- Azure Container Registry with no admin user
- The pipeline builds the image and pushes it, tagged with the commit
- App Service pulls it with a managed identity
- The pipeline can assign `AcrPull` and no other role
- To go back, set the web app to an older tag. The next merge moves it forward again

> Our API now runs in Azure in the same kind of container as on our machine. What we cannot see is what it does there. Next episode: Application Insights and OpenTelemetry.
