terraform {
  backend "azurerm" {
    storage_account_name = "stbricksharetfb9473f09"
    container_name       = "tfstate-bootstrap"
    key                  = "bootstrap.tfstate"
    use_azuread_auth     = true
  }
}
