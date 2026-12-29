data "azurerm_client_config" "current" {}

data "azurerm_resource_group" "main" {
  name = "rg-brickshare"
}

locals {
  # Some resource names are global
  suffix = substr(sha1(data.azurerm_client_config.current.subscription_id), 0, 8)
}
