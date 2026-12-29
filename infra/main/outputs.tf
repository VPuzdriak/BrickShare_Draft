output "catalog_app_name" {
  value = azurerm_linux_web_app.catalog.name
}

output "catalog_url" {
  value = "https://${azurerm_linux_web_app.catalog.default_hostname}"
}

output "registry_name" {
  value = azurerm_container_registry.main.name
}

output "registry_server" {
  value = azurerm_container_registry.main.login_server
}
