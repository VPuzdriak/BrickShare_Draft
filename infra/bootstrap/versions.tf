terraform {
  required_version = ">=1.15"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~>5.16"
    }
  }
}

provider "azurerm" {
  features {
    storage {
      data_plane_available = false
    }
  }

  storage_use_azuread = true
  resource_providers_to_register = [
    "Microsoft.Storage",
    "Microsoft.ManagedIdentity",
    "Microsoft.Web",
    "Microsoft.ContainerRegistry",
    "Microsoft.OperationalInsights",
  "Microsoft.Insights"]
}
