# Episode 05: GitHub OIDC

**Length:** 13–15 minutes
**Code:** `infra/bootstrap` (the pipeline's identity and its roles), `infra/main` (small change), `.github/workflows/azure.yml`
**Goal:** GitHub Actions runs Terraform against Azure with its own identity, with no secret stored anywhere.

**You need:** what you had in episode 04, a GitHub repository with the code in it, and the GitHub CLI, signed in.

---

## 1. Opening (1 min)

**On screen:** a GitHub repository's "Actions secrets" page, with `AZURE_CLIENT_SECRET` in the list.

> Our pipeline needs to sign in to Azure. The old way: create an app registration, create a client secret, paste it into GitHub.
>
> That secret works from anywhere, for anyone who holds it. It expires, usually on a Friday. And you can't tell who has a copy.
>
> We are not going to have one.

## 2. How sign-in without a secret works (1.5 min)

**On screen:** the exchange.

```text
GitHub job  --1. "who am I?"-->      GitHub   -> signed token
GitHub job  --2. signed token -->    Entra ID -> checks issuer, subject, audience
GitHub job  <--3. access token --    Entra ID
```

> GitHub can give every job a short-lived token that says: this is a job from this repository, on this branch. GitHub signs it.
>
> We tell Azure: when you see a token from GitHub that says exactly that, treat it as this identity. That rule is called a **federated credential**. The protocol is OpenID Connect, or OIDC.
>
> Nothing is stored. There is nothing to leak or rotate.

> The identity will be a **user-assigned managed identity**. It's an Azure resource, so Terraform creates it with the same rights we already have, and nobody can add a password to it.

## 3. Who creates the identity (1.5 min)

**On screen:** the two folders.

```text
infra/bootstrap/   run by a person   -> state, pipeline identity, its roles
infra/main/        run by the pipeline -> everything BrickShare runs on
```

> The identity and its roles go into `bootstrap`. If the pipeline managed its own permissions, one bad pull request could give it more. So it can't see them: the identity lives in the state resource group, where the pipeline has no rights.
>
> That raises a question. We want to give the pipeline rights on `rg-brickshare` and nothing above it. So it cannot create that resource group, and the group has to exist before we assign a role on it. We move it to `bootstrap`.

## 4. Move the resource group (1.5 min)

**On screen:** add to `infra/bootstrap/main.tf`.

```hcl
resource "azurerm_resource_group" "main" {
  name     = "rg-brickshare"
  location = var.location
}

import {
  to = azurerm_resource_group.main
  id = "/subscriptions/${data.azurerm_client_config.current.subscription_id}/resourceGroups/rg-brickshare"
}
```

> The group already exists. `import` tells Terraform: don't create it, take over the one that's there.

**On screen:** replace the whole of `infra/main/main.tf`.

```hcl
data "azurerm_resource_group" "main" {
  name = "rg-brickshare"
}

removed {
  from = azurerm_resource_group.main

  lifecycle {
    destroy = false
  }
}
```

> And `main` lets go of it. Without `removed`, deleting the resource block would delete the group. With `destroy = false`, Terraform only forgets it. From now on `main` just reads the group.

**On screen:** delete `infra/main/variables.tf`.

> Its only variable was the location. New resources will take the location of the group.

## 5. The pipeline's identity (2.5 min)

**On screen:** in `infra/bootstrap/versions.tf`, extend the list of providers to register.

```hcl
  resource_providers_to_register = ["Microsoft.Storage", "Microsoft.ManagedIdentity"]
```

> Registering a provider is a right on the whole subscription. The pipeline won't have it. So whenever we use a new kind of resource, we register it here.

**On screen:** add to `infra/bootstrap/variables.tf`. Get the value with the command first.

```bash
gh api repos/<owner>/<repo> --jq '"\(.owner.login)@\(.owner.id)/\(.name)@\(.id)"'
```

```hcl
variable "github_repository" {
  description = "Repository as GitHub writes it in the token subject: owner@owner-id/repo@repo-id"
  type        = string
  default     = "your-name@1234567/BrickShare@7654321" # your value here
}
```

> Why the numbers? Names can be given up and taken by somebody else. IDs are never reused. Repositories created after 15 July 2026 put both into the token. If yours is older and you haven't opted in, use plain `owner/repo`.

**On screen:** create `infra/bootstrap/github.tf`.

```hcl
resource "azurerm_user_assigned_identity" "github" {
  name                = "id-brickshare-github"
  resource_group_name = azurerm_resource_group.state.name
  location            = azurerm_resource_group.state.location
}

resource "azurerm_federated_identity_credential" "github_main" {
  name                      = "github-main"
  user_assigned_identity_id = azurerm_user_assigned_identity.github.id
  issuer                    = "https://token.actions.githubusercontent.com"
  audience                  = ["api://AzureADTokenExchange"]
  subject                   = "repo:${var.github_repository}:ref:refs/heads/main"
}
```

> `issuer` says who signed the token. `audience` says who it was meant for. `subject` says which job: our repository, on `main`.
>
> The match is exact. A pull request, another branch, a fork: all get a different subject, and none of them gets in.

## 6. Scoped roles (2 min)

**On screen:** continue in `github.tf`.

```hcl
resource "azurerm_role_assignment" "github_resources" {
  scope                = azurerm_resource_group.main.id
  role_definition_name = "Contributor"
  principal_id         = azurerm_user_assigned_identity.github.principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "github_state" {
  scope                = azurerm_storage_container.state.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_user_assigned_identity.github.principal_id
  principal_type       = "ServicePrincipal"
}
```

> An identity with no role can do nothing. We give it two.
>
> **Contributor** on `rg-brickshare`: create and change resources in this one group. It cannot hand out roles. When we need that, we will grant it then, and narrowly.
>
> **Storage Blob Data Contributor** on the state container, to read and write the state.
>
> `principal_type` avoids an error where the new identity hasn't reached Entra ID yet when the role is assigned.

> But look at that second one. The container also holds `bootstrap.tfstate`, the state of the pipeline's own permissions. The pipeline could overwrite it. In episode 04 one container was enough, because only we could reach it. Now we split it.

**On screen:** add to `infra/bootstrap/main.tf`.

```hcl
resource "azurerm_storage_container" "bootstrap_state" {
  name               = "tfstate-bootstrap"
  storage_account_id = azurerm_storage_account.state.id
}

resource "azurerm_role_assignment" "bootstrap_state_writer" {
  scope                = azurerm_storage_container.bootstrap_state.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = data.azurerm_client_config.current.object_id
}
```

**On screen:** add to `infra/bootstrap/outputs.tf`.

```hcl
output "github_client_id" {
  value = azurerm_user_assigned_identity.github.client_id
}

output "tenant_id" {
  value = data.azurerm_client_config.current.tenant_id
}

output "subscription_id" {
  value = data.azurerm_client_config.current.subscription_id
}
```

## 7. Apply (1.5 min)

**On screen:** terminal, from the repository root.

```bash
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)

cd infra/bootstrap
terraform plan -out=bootstrap.tfplan
terraform apply bootstrap.tfplan
```

```text
Plan: 1 to import, 6 to add, 0 to change, 0 to destroy.
```

> One import, six new things, nothing destroyed.

**On screen:** in `infra/bootstrap/backend.tf`, change `container_name` to `"tfstate-bootstrap"`. Leave `infra/main/backend.tf` as it is.

```bash
terraform init -migrate-state
az storage blob delete --account-name <your-account> --container-name tfstate \
  --name bootstrap.tfstate --auth-mode login
```

> Answer `yes` to copy the state, then delete the old copy. If you get a 403, the new role is still on its way; wait a few minutes. Older versions of that blob remain, but they hold no secrets and Terraform never reads them again.

```bash
cd ../main
terraform plan -out=main.tfplan
```

> The plan must say the group will no longer be managed, and **0 to destroy**. Check that before you apply.

```bash
terraform apply main.tfplan
```

**On screen:** delete the `import` block and the `removed` block.

> Both did their job once. Keep `import`, and a fresh setup would fail looking for a group that isn't there yet.

## 8. Prove it from GitHub (2 min)

**On screen:** terminal, in `infra/bootstrap`.

```bash
gh variable set AZURE_CLIENT_ID --body "$(terraform output -raw github_client_id)"
gh variable set AZURE_TENANT_ID --body "$(terraform output -raw tenant_id)"
gh variable set AZURE_SUBSCRIPTION_ID --body "$(terraform output -raw subscription_id)"
```

> Variables, not secrets. These are names of things, not proof of anything. Knowing them gets you nowhere without a token signed by GitHub for our `main` branch.

**On screen:** create `.github/workflows/azure.yml`.

```yaml
name: Azure

on:
  push:
    branches: [main]
  workflow_dispatch:

permissions:
  contents: read
  id-token: write

env:
  ARM_USE_OIDC: true
  ARM_CLIENT_ID: ${{ vars.AZURE_CLIENT_ID }}
  ARM_TENANT_ID: ${{ vars.AZURE_TENANT_ID }}
  ARM_SUBSCRIPTION_ID: ${{ vars.AZURE_SUBSCRIPTION_ID }}

jobs:
  plan:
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
      - run: terraform plan -input=false
```

> `id-token: write` lets the job ask GitHub for that signed token. Without it, nothing works.
>
> `ARM_USE_OIDC` tells Terraform, both the provider and the backend, to exchange it for an Azure token. There is no password anywhere in this file.

**On screen:** commit, merge to `main`, open the run.

```text
No changes. Your infrastructure matches the configuration.
```

> That one line proves a lot: GitHub signed in, read the state, and read our resource group.

**On screen:** run it from another branch and show the failed step.

```bash
git push origin main:not-main
gh workflow run azure.yml --ref not-main
```

```text
AADSTS700213: No matching federated identity record found for presented assertion subject
```

> Same file, same repository, different branch, and Azure says no. That is the federated credential doing its job.

```bash
git push origin --delete not-main
```

## 9. Wrap up (0.5 min)

**On screen:** the empty "Secrets" tab next to the three variables.

- An identity for the pipeline, created by a person, out of the pipeline's reach
- Contributor on one resource group, data access to one state container
- Sign-in from `main` only, with no client secret

> The pipeline can get into Azure. Now it needs something to deploy to. Next episode: App Service.
