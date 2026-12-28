# BrickShare: episode plan

A course that teaches .NET developers to provision and run resources on Azure by building the backend of a LEGO set rental shop. No UI.

48 episodes of 10–15 minutes. Each episode script is written separately, with code samples. You write the source code. Progress is tracked in [../Progress.md](../Progress.md).

## Stack
.NET 11, EF Core 11 with migration bundles, Central Package Management, `Directory.Build.props`, warnings as errors, SonarAnalyzer.CSharp, `.editorconfig` from `dotnet new editorconfig`, xUnit, AwesomeAssertions, NSubstitute (where a test needs a substitute) and Testcontainers (TDD), Terraform, GitHub Actions. Keyless wherever Azure allows it.

## Services
| Service | Hosting | Owns | Uses |
|---|---|---|---|
| Catalog API | App Service (Docker container) | sets, instances (Postgres `catalog`) | Rebrickable, Redis, Key Vault, Event Hubs, Service Bus |
| Rentals API | Container Apps | reservations, rentals (Postgres `rentals`) | Stripe, Catalog API, Service Bus |
| Workers | Azure Functions | rental history, popular sets (Cosmos DB) | Stripe webhook, timers, Service Bus, Event Hubs |

No service reads or writes another service's database. They talk over HTTP or messages.

## Messaging
| | Service Bus | Event Hubs |
|---|---|---|
| Use case | Payment confirmed, set picked up, set returned, no-show and overdue checks | Stream of set views, aggregated into "popular sets" |
| Why | Every message must be handled: retries, dead letters, duplicate detection, several subscribers | High volume, losing one event is fine, partitioned and replayable |

## Business rules (assumed, correct any that are wrong)
- Expected amount = the instance's daily price × days; days ≥ the set's minimum.
- Reservation fee = 10% of expected, paid through Stripe, and credited against the expected amount.
- Deposit = the instance's value, charged through Stripe at pickup.
- On-time return: refund = deposit − (expected − fee) − damage, never below 0.
- Early return: the full expected amount is still due.
- Overdue: the whole deposit is kept. The set is still expected back.
- No-show (not picked up by the end of the pickup day): the fee is kept and the instance is released.
- Damage is entered by the store manager and capped by the deposit.
- An instance has one open rental at a time.

## Episodes
"Done when" is what gets checked when you ask for verification.

### Foundations
| # | Episode | Content | Done when |
|---|---|---|---|
| 01 | The business and the architecture | Rules, services, why microservices here, course roadmap | No code |
| 02 | Solution setup | `global.json`, `.slnx`, build props, central packages, editorconfig, Sonar, warnings as errors | Build passes; health test passes |
| 03 | First endpoint with TDD | Add and read a set, stored in memory | Endpoint tests pass |

### First deployment
| # | Episode | Content | Done when |
|---|---|---|---|
| 04 | Terraform basics | Bootstrap, remote state in Storage without account keys | `terraform validate` passes |
| 05 | GitHub OIDC | Managed identity with federated credential, scoped roles | No client secret anywhere |
| 06 | App Service | Plan and web app, code deployment first | Terraform creates the app |
| 07 | CI/CD | Build and test on pull request, deploy on `main` | `/health` answers in Azure |

### Docker and observability
| # | Episode | Content | Done when |
|---|---|---|---|
| 08 | Dockerize the API | Multi-stage build, chiseled image | Container answers `/health` locally |
| 09 | Container Registry | Pull with managed identity, pipeline pushes the image | App Service runs the container |
| 10 | Application Insights | OpenTelemetry, shared service defaults, Entra-only ingestion | Requests show in Azure |

### Postgres
| # | Episode | Content | Done when |
|---|---|---|---|
| 11 | Catalog domain | Sets and instances: price, value, condition, availability | Domain tests pass |
| 12 | EF Core 11 | DbContext, first migration, Testcontainers | API tests run on real Postgres |
| 13 | Postgres Flexible Server | Entra-only authentication | No database password exists |
| 14 | Managed identity access | Token-based data source, database role for the app | App has data access only, no schema rights |
| 15 | Migration bundles | Bundle built and applied by the pipeline, temporary firewall rule | Deploy migrates the database |

### Rebrickable and Key Vault
| # | Episode | Content | Done when |
|---|---|---|---|
| 16 | Rebrickable client | Typed client, resilience, fake in tests | Manager adds a set by number |
| 17 | Key Vault | Secret reference in app settings; values never in Terraform | App reads the API key |

### Identity
| # | Episode | Content | Done when |
|---|---|---|---|
| 18 | Staff sign-in | Entra ID app registration, `StoreManager` role | Anonymous writes get 401 |
| 19 | Customers | Entra External ID tenant, social login | A social login returns a token |
| 20 | Authorization | Policies per audience, testing with signed test tokens | Anonymous, customer and staff cases tested |

### Redis
| # | Episode | Content | Done when |
|---|---|---|---|
| 21 | Caching the catalog | HybridCache, tag invalidation | A new set appears despite caching |
| 22 | Azure Managed Redis | Second-level cache with managed identity | No access keys enabled |

### Rentals on Container Apps
| # | Episode | Content | Done when |
|---|---|---|---|
| 23 | Pricing | Expected amount, 10% fee, minimum duration | Quote tests pass |
| 24 | Rental state machine | Reserve, pick up, return, no-show, overdue, settlement | Money rules covered by tests |
| 25 | Persistence | Unique filtered index against double booking | Second reservation fails |
| 26 | Calling Catalog | Service-to-service with managed identity, reservation endpoint | Only Rentals and staff read instances |
| 27 | Container Apps environment | Environment, identity, `rentals` database | Terraform creates the app |
| 28 | Deploy and scale | Pipeline, revisions, traffic split, scale rules | Rentals answers in Azure |

### Stripe and Functions
| # | Episode | Content | Done when |
|---|---|---|---|
| 29 | Reservation checkout | Stripe Checkout for the 10% fee, fake gateway in tests | Reservation returns a payment URL |
| 30 | Stripe secrets | Restricted key in Key Vault | No key in code or settings |
| 31 | Functions project | Isolated worker, running locally | A function runs locally |
| 32 | Flex Consumption | Terraform, identity-based storage, pipeline | Function is deployed |

### Service Bus
| # | Episode | Content | Done when |
|---|---|---|---|
| 33 | Choosing a messaging service | Service Bus, Event Hubs, Event Grid, queues; provision Service Bus | Namespace with local auth disabled |
| 34 | Stripe webhook | Verify the signature, publish to a queue | Bad signatures are rejected |
| 35 | Confirming the reservation | Rentals consumes the message, idempotently | A repeated message changes nothing |
| 36 | Outbox | Save state and event in one transaction, publish to a topic | No event lost if publishing fails |
| 37 | Subscribers and failures | Catalog updates availability; retries and dead letters | Availability follows the rental |

### Money and timers
| # | Episode | Content | Done when |
|---|---|---|---|
| 38 | Deposit at pickup | Charge the set's value | Pickup requires a paid deposit |
| 39 | Return and refund | Damage, partial refund | Refund matches the rules |
| 40 | No-show | Timer function sends a command, Rentals decides | Instance is released |
| 41 | Overdue | Same pattern, deposit forfeited | Late return refunds nothing |

### Cosmos DB
| # | Episode | Content | Done when |
|---|---|---|---|
| 42 | Modelling rental history | Why a document store, partition key | Design agreed |
| 43 | Provisioning | Serverless account, data-plane RBAC | No account keys enabled |
| 44 | Writing and querying history | Project events, query by customer | History survives redelivery |

### Event Hubs
| # | Episode | Content | Done when |
|---|---|---|---|
| 45 | Publishing catalog activity | Why a stream, provision, send views without slowing requests | Events arrive with managed identity |
| 46 | Popular sets | Batch consumer, checkpoints, aggregate into Cosmos DB | Popular list updates |

### Wrap-up
| # | Episode | Content | Done when |
|---|---|---|---|
| 47 | Tracing across services | One trace through HTTP and messages | End-to-end transaction visible |
| 48 | Hardening, cost, teardown | Least-privilege and network review, `terraform destroy` | Resources removed |

## Notes for the scripts
Found while trying out the code for the early episodes:

| Episode | Watch out for |
|---|---|
| 02 | Analyzers reject underscores in test names (CA1707); tests need their own `.editorconfig` rule |
| 05 | Repositories created after 15 July 2026 use `owner@id/repo@id` in the OIDC subject |
| 12 | Sonar rejects generated migration class names (S101) |
| 12 | Pin `Microsoft.EntityFrameworkCore.Relational`, or tests report "no migrations found" |
| 16 | A hard-coded base URL fails the build (S1075); put it in `appsettings.json` |
| 18 | JWT bearer pulls a vulnerable `Microsoft.Bcl.Cryptography`; pin it with transitive pinning |
| 22 | Use Azure Managed Redis; Azure Cache for Redis is being retired |
