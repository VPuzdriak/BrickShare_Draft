variable "location" {
  description = "Azure region for all resources"
  type        = string
  default     = "westeurope"
}

variable "github_repository" {
  description = "Repository as GitHub writes it in the token subject: owner@owner-id/repo@repo-id"
  type        = string
  default     = "VPuzdriak@20270523/BrickShare_Draft@1514375579"
}
