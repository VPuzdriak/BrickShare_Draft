output "catalog_app_name" {
  value = azurerm_linux_web_app.catalog.name
}

output "catalog_url" {
  value = "https://${azurerm_linux_web_app.catalog.default_hostname}"
}
