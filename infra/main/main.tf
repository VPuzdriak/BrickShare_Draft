resource "azurerm_resource_group" "main" {
  name     = "rg-brickshare"
  location = var.location
}
