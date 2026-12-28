# Episode 04: Terraform basics

**Length:** 13–15 minutes
**Code:** `infra/bootstrap` (storage for Terraform state) and `infra/main` (everything else, one resource group for now)
**Goal:** the viewer can provision Azure resources with Terraform and keep the state in Azure Storage without any account key.

**You need:** Terraform 1.15 or later, the Azure CLI, and an Azure subscription where you are Owner. Owner (or User Access Administrator) is required because we create a role assignment.

---

## 1. Opening (1 min)

**On screen:** the Azure portal, a "Create resource" form half filled in.

> Our API runs on one machine: ours. To run it in Azure we need resources, and we could click them together in the portal.
>
> Then somebody asks for a second environment, or asks what changed last Tuesday, and nobody knows. So we describe our infrastructure in code. We review it in pull requests, and a pipeline applies it. We use Terraform.

**On screen:** the loop.

```text
write .tf files  ->  terraform plan  ->  read the plan  ->  terraform apply
```

> You describe what you want, not the steps to get there. `plan` compares your description with what exists and shows the difference. `apply` makes the change.

## 2. State, and the chicken and egg (1.5 min)

> To compare, Terraform has to remember what it created. It writes that down in a file called the **state**.
>
> By default the state is a file next to your code. That is a problem twice over. Your pipeline cannot see it, and it can contain secrets in plain text, so it must never go into git.
>
> The usual home for it in Azure is a Storage account. But we want Terraform to create that account too, and Terraform needs somewhere to keep the state while doing it.

**On screen:** the layout.

```text
infra/
├── bootstrap/     storage for state, run by a person, rarely
└── main/          everything BrickShare runs on
```

> So we split it. `bootstrap` creates the storage. It starts with local state, and then moves its own state into the storage it just made. `main` uses that storage from the first day.

**On screen:** append to `.gitignore`.

```gitignore
# Terraform
.terraform/
*.tfstate
*.tfstate.*
*.tfplan
```

> The .NET template knows nothing about Terraform, so we add these before there is anything to leak.

## 3. The provider (2 min)

**On screen:** create `infra/bootstrap/versions.tf`.

```hcl
terraform {
  required_version = ">= 1.15"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }
}

provider "azurerm" {
  features {
    storage {
      data_plane_available = false
    }
  }

  storage_use_azuread            = true
  resource_providers_to_register = ["Microsoft.Storage"]
}
```

> A provider is the plugin that knows how to talk to a platform. `azurerm` is the one for Azure. `~> 5.16` accepts 5.16 and later 5.x versions, never 6.
>
> Three settings deserve a word.
>
> `storage_use_azuread` tells the provider to use our Entra ID identity for storage, not an account key. We are about to switch keys off.
>
> `data_plane_available = false` stops the provider from reaching into a new storage account to check that it answers. We have no data role on it yet, and we don't need that check.
>
> `resource_providers_to_register`: a subscription must register a resource provider before you can create its resources. Since version 5, Terraform registers none unless you ask.

**On screen:** create `infra/bootstrap/variables.tf`.

```hcl
variable "location" {
  description = "Azure region for all resources"
  type        = string
  default     = "westeurope"
}
```

> Pick the region closest to you.

## 4. The state storage (3 min)

**On screen:** create `infra/bootstrap/main.tf`, block by block.

```hcl
data "azurerm_client_config" "current" {}

locals {
  # Storage account names are global, so derive a suffix from the subscription.
  suffix = substr(sha1(data.azurerm_client_config.current.subscription_id), 0, 8)
}

resource "azurerm_resource_group" "state" {
  name     = "rg-brickshare-tfstate"
  location = var.location
}
```

> A `resource` is something Terraform creates and owns. A `data` block only reads: here, who is signed in and to which subscription.
>
> The state gets its own resource group. Later we delete the application's resources, and we don't want the state to go with them.

```hcl
resource "azurerm_storage_account" "state" {
  name                     = "stbricksharetf${local.suffix}"
  resource_group_name      = azurerm_resource_group.state.name
  location                 = azurerm_resource_group.state.location
  account_tier             = "Standard"
  account_replication_type = "LRS"

  shared_access_key_enabled       = false
  default_to_oauth_authentication = true
  local_user_enabled              = false

  blob_properties {
    versioning_enabled = true

    delete_retention_policy {
      days = 1
    }
  }

  lifecycle {
    prevent_destroy = true
  }
}
```

> `shared_access_key_enabled = false` is the important line. Every storage account comes with two keys that open everything in it, forever, for whoever holds them. We turn them off. Now the only way in is an identity with a role.
>
> The portal then uses your identity by default, and local users, a separate kind of username and password, are off too.
>
> Versioning and soft delete mean a broken or deleted state file can be brought back. We keep deleted files for one day, which is enough for a course. On a real project, keep them longer. `prevent_destroy` makes Terraform refuse to delete this account.
>
> Notice how one resource refers to another: `azurerm_resource_group.state.name`. That is also how Terraform works out the order.

```hcl
resource "azurerm_storage_container" "state" {
  name               = "tfstate"
  storage_account_id = azurerm_storage_account.state.id
}

resource "azurerm_role_assignment" "state_writer" {
  scope                = azurerm_storage_container.state.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = data.azurerm_client_config.current.object_id
}
```

> A surprise for many people: being Owner of a subscription does not let you read a blob. Owner manages the account. Reading and writing data needs a data role.
>
> So we give ourselves **Storage Blob Data Contributor**, on this one container and nothing wider.

**On screen:** create `infra/bootstrap/outputs.tf`.

```hcl
output "storage_account_name" {
  value = azurerm_storage_account.state.name
}
```

## 5. First apply (2 min)

**On screen:** terminal, from the repository root.

```bash
az login
export ARM_SUBSCRIPTION_ID=$(az account show --query id --output tsv)

cd infra/bootstrap
terraform init
terraform fmt
terraform validate
terraform plan -out=bootstrap.tfplan
```

> Terraform uses our Azure CLI sign-in. Nothing to store. The subscription ID goes in an environment variable, so it is not written into the code.
>
> `init` downloads the provider. `fmt` formats. `validate` checks that the configuration makes sense, without calling Azure. `plan` shows what would change.

**On screen:** scroll the plan and stop at the last line.

```text
Plan: 4 to add, 0 to change, 0 to destroy.
```

> Read the plan every time. Four to add is what we expect. The day it says "destroy" and you did not expect it, you will be glad you read it.

```bash
terraform apply bootstrap.tfplan
```

> We apply the saved plan, so what runs is exactly what we read.

**On screen:** the files now in the folder, including `terraform.tfstate` and `.terraform.lock.hcl`.

> There is our state, on our disk. And there is a lock file with the exact provider version and its checksums. The state stays out of git. The lock file goes in.

## 6. Move the state to Azure (2 min)

**On screen:** create `infra/bootstrap/backend.tf`. Use the name printed by `terraform output`.

```hcl
terraform {
  backend "azurerm" {
    storage_account_name = "stbricksharetf1a2b3c4d" # your name here
    container_name       = "tfstate"
    key                  = "bootstrap.tfstate"
    use_azuread_auth     = true
  }
}
```

> A **backend** says where the state lives. No key, no connection string, no SAS token: `use_azuread_auth` means "use my identity".
>
> The account name is typed out because a backend block cannot use variables. It is not a secret.

```bash
terraform init -migrate-state
```

Answer `yes`.

> Terraform copies the local state into the container.
>
> If you get `403 AuthorizationPermissionMismatch`, wait a few minutes and run it again. A new role assignment takes a while to reach Storage.

```bash
rm terraform.tfstate terraform.tfstate.backup bootstrap.tfplan
terraform plan
```

```text
No changes. Your infrastructure matches the configuration.
```

> The local copies are gone, and Terraform still knows everything it created. It now also locks the state while it works, so two people cannot apply at once.

## 7. The main configuration (1.5 min)

**On screen:** in `infra/main`, create `versions.tf`, `variables.tf`, `backend.tf` and `main.tf`. 

`variables.tf`, the same as in `bootstrap`, because each folder is a separate configuration with its own variables:

```hcl
variable "location" {
  description = "Azure region for all resources"
  type        = string
  default     = "westeurope"
}
```

`versions.tf`:

```hcl
terraform {
  required_version = ">= 1.15"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 5.16"
    }
  }
}

provider "azurerm" {
  features {}
}
```

`backend.tf`:

```hcl
terraform {
  backend "azurerm" {
    storage_account_name = "stbricksharetf1a2b3c4d" # your name here
    container_name       = "tfstate"
    key                  = "brickshare.tfstate"
    use_azuread_auth     = true
  }
}
```

`main.tf`:

```hcl
resource "azurerm_resource_group" "main" {
  name     = "rg-brickshare"
  location = var.location
}
```

> Same account, same container, different `key`. Each configuration has its own state file.

```bash
cd ../main
terraform init
terraform validate
terraform plan -out=main.tfplan
terraform apply main.tfplan
```

> One empty resource group. From the next episodes on, everything goes in here.

## 8. Check it, and wrap up (1 min)

```bash
az storage account show \
  --name <your-account> \
  --resource-group rg-brickshare-tfstate \
  --query allowSharedKeyAccess

az storage blob list \
  --account-name <your-account> \
  --container-name tfstate \
  --auth-mode login \
  --query "[].name" --output tsv
```

```text
false
bootstrap.tfstate
brickshare.tfstate
```

> Keys are off, and both state files are there.

One more thing before the commit:

```bash
terraform providers lock -platform=linux_amd64 -platform=darwin_arm64 -platform=windows_amd64
```

Run it in both `infra/bootstrap` and `infra/main`.

> The lock file holds checksums for the provider. This adds them for the other platforms, including the Linux machines our pipeline runs on.

**On screen:** what we have.

- Infrastructure described in two folders, `bootstrap` and `main`
- State in Azure Storage, versioned and locked, with account keys disabled
- Access to state through a role, on one container

> Commit this. Today Terraform ran as us, from our laptop. A pipeline has no browser to sign in with, and we will not hand it a password. In the next episode GitHub gets its own identity, with no secret at all. See you there.
