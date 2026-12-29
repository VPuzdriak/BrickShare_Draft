# Progress

- **Script**: Claude ticks it when the episode script is written. Work resumes at the first unticked one.
- **Implemented**: you tick it when the code is written.
- **Verified**: Claude ticks it after checking your code against the episode's "Done when" in [course/README.md](course/README.md). Gaps are noted under Notes.

| #   | Episode                           | Script | Implemented | Verified |
| --- | --------------------------------- | ------ | ----------- | -------- |
| 01  | The business and the architecture | [x]    | [x]         | [x]      |
| 02  | Solution setup                    | [x]    | [x]         | [x]      |
| 03  | First endpoint with TDD           | [x]    | [x]         | [x]      |
| 04  | Terraform basics                  | [x]    | [x]         | [x]      |
| 05  | GitHub OIDC                       | [x]    | [x]         | [x]      |
| 06  | App Service                       | [x]    | [x]         | [x]      |
| 07  | CI/CD                             | [x]    | [ ]         | [ ]      |
| 08  | Dockerize the API                 | [ ]    | [ ]         | [ ]      |
| 09  | Container Registry                | [ ]    | [ ]         | [ ]      |
| 10  | Application Insights              | [ ]    | [ ]         | [ ]      |
| 11  | Catalog domain                    | [ ]    | [ ]         | [ ]      |
| 12  | EF Core 11                        | [ ]    | [ ]         | [ ]      |
| 13  | Postgres Flexible Server          | [ ]    | [ ]         | [ ]      |
| 14  | Managed identity access           | [ ]    | [ ]         | [ ]      |
| 15  | Migration bundles                 | [ ]    | [ ]         | [ ]      |
| 16  | Rebrickable client                | [ ]    | [ ]         | [ ]      |
| 17  | Key Vault                         | [ ]    | [ ]         | [ ]      |
| 18  | Staff sign-in                     | [ ]    | [ ]         | [ ]      |
| 19  | Customers                         | [ ]    | [ ]         | [ ]      |
| 20  | Authorization                     | [ ]    | [ ]         | [ ]      |
| 21  | Caching the catalog               | [ ]    | [ ]         | [ ]      |
| 22  | Azure Managed Redis               | [ ]    | [ ]         | [ ]      |
| 23  | Pricing                           | [ ]    | [ ]         | [ ]      |
| 24  | Rental state machine              | [ ]    | [ ]         | [ ]      |
| 25  | Persistence                       | [ ]    | [ ]         | [ ]      |
| 26  | Calling Catalog                   | [ ]    | [ ]         | [ ]      |
| 27  | Container Apps environment        | [ ]    | [ ]         | [ ]      |
| 28  | Deploy and scale                  | [ ]    | [ ]         | [ ]      |
| 29  | Reservation checkout              | [ ]    | [ ]         | [ ]      |
| 30  | Stripe secrets                    | [ ]    | [ ]         | [ ]      |
| 31  | Functions project                 | [ ]    | [ ]         | [ ]      |
| 32  | Flex Consumption                  | [ ]    | [ ]         | [ ]      |
| 33  | Choosing a messaging service      | [ ]    | [ ]         | [ ]      |
| 34  | Stripe webhook                    | [ ]    | [ ]         | [ ]      |
| 35  | Confirming the reservation        | [ ]    | [ ]         | [ ]      |
| 36  | Outbox                            | [ ]    | [ ]         | [ ]      |
| 37  | Subscribers and failures          | [ ]    | [ ]         | [ ]      |
| 38  | Deposit at pickup                 | [ ]    | [ ]         | [ ]      |
| 39  | Return and refund                 | [ ]    | [ ]         | [ ]      |
| 40  | No-show                           | [ ]    | [ ]         | [ ]      |
| 41  | Overdue                           | [ ]    | [ ]         | [ ]      |
| 42  | Modelling rental history          | [ ]    | [ ]         | [ ]      |
| 43  | Provisioning                      | [ ]    | [ ]         | [ ]      |
| 44  | Writing and querying history      | [ ]    | [ ]         | [ ]      |
| 45  | Publishing catalog activity       | [ ]    | [ ]         | [ ]      |
| 46  | Popular sets                      | [ ]    | [ ]         | [ ]      |
| 47  | Tracing across services           | [ ]    | [ ]         | [ ]      |
| 48  | Hardening, cost, teardown         | [ ]    | [ ]         | [ ]      |

## Notes

**07, checked 2026-12-29, not verified yet:**

- `ci.yml`, `cd.yml`, `infrastructure.yml` and `deploy.yml` are not committed, so they have never run on GitHub.
- `azure.yml` is still there. Delete it in the same pull request, or two workflows apply Terraform on `main`.
- `/health` answers in Azure (HTTP 200), but no pipeline run has deployed the app. Verify again after a green CD run.
