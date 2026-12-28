data "azurerm_client_config" "current" {}

locals {
  suffix = substr((sha1(data.azurerm_client_config.current.subscription_id)), 0, 8)
}

resource "azurerm_resource_group" "state" {
  name     = "rg-brickshare-tfstate"
  location = var.location
}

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

resource "azurerm_storage_container" "state" {
  name               = "tfstate"
  storage_account_id = azurerm_storage_account.state.id
}

resource "azurerm_role_assignment" "state_writer" {
  scope                = azurerm_storage_container.state.id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = data.azurerm_client_config.current.object_id
}

resource "azurerm_resource_group" "main" {
  name     = "rg-brickshare"
  location = var.location
}
