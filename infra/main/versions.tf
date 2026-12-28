terraform {
  required_version = ">= 1.15"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~>5.16"
    }
  }
}

provider "azurerm" {
  features {}
}
