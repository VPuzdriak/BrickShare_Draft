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
