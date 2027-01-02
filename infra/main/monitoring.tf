resource "azurerm_log_analytics_workspace" "main" {
  name                = "log-brickshare"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  sku                 = "PerGB2018"
  retention_in_days   = 30
  daily_quota_gb      = 1

  local_authentication_enabled = false
}

resource "azurerm_application_insights" "main" {
  name                = "appi-brickshare"
  resource_group_name = data.azurerm_resource_group.main.name
  location            = data.azurerm_resource_group.main.location
  workspace_id        = azurerm_log_analytics_workspace.main.id
  application_type    = "web"

  local_authentication_enabled = false
}

resource "azurerm_role_assignment" "catalog_telemetry" {
  scope                = azurerm_application_insights.main.id
  role_definition_name = "Monitoring Metrics Publisher"
  principal_id         = azurerm_linux_web_app.catalog.identity[0].principal_id
  principal_type       = "ServicePrincipal"
}
