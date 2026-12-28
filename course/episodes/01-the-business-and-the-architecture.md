# Episode 01: The business and the architecture

**Length:** 12–14 minutes
**Code:** none
**Goal:** the viewer understands what BrickShare does, what we will build, why it is split this way, and in what order.

---

## 1. Opening (1 min)

**On screen:** course title, then a shelf of boxed LEGO sets.

> A big LEGO set costs a few hundred dollars. You build it once, maybe twice, and then it collects dust.
>
> So let's open a shop that rents them. You reserve a set online, pick it up in the store, build it at home, and bring it back.
>
> In this course we build the backend of that shop, and we run it on Azure. There is no user interface. We build APIs and background processing, the infrastructure they run on, and the pipeline that ships them.
>
> It is for .NET developers who can write an API but have not provisioned and operated one on Azure. By the end you will have done it yourself, with Terraform, GitHub Actions, and as few secrets as Azure allows.

## 2. The business (4 min)

### Sets and instances

**On screen:** one set number at the top, three physical boxes under it.

> First, one distinction that shapes the whole model. A **set** is the catalog entry: a number, a name, a list of parts. An **instance** is one physical box on our shelf.
>
> We can own three boxes of the same set. Each has its own condition, its own daily price, and its own value. Customers look at sets, but they rent instances. An instance has one open rental at a time.

### The life of a rental

**On screen:** draw the states one by one.

```mermaid
stateDiagram-v2
    [*] --> Reserved: fee paid
    Reserved --> PickedUp: deposit paid
    Reserved --> NoShow: pickup day ends
    PickedUp --> Returned: set comes back
    PickedUp --> Overdue: due date passes
    Overdue --> Returned: set comes back late
```

> A customer reserves a box and pays a small fee. They pick it up and pay a deposit. They return it and get money back. Two things can go wrong: they never show up, or they never come back.

### The money

**On screen:** a table that fills in line by line.

| Item | Rule | Example |
|---|---|---|
| Expected amount | daily price × days | $4 × 10 = $40 |
| Reservation fee | 10% of expected, credited against it | $4 |
| Deposit | the instance's value, charged at pickup | $250 |
| Refund | deposit − (expected − fee) − damage | $250 − $36 = $214 |

> Say a box is worth 250 dollars and rents for 4 dollars a day, with a minimum of 7 days. You want it for 10.
>
> The expected amount is 40 dollars. You pay 4 now, to reserve. At pickup you pay the 250 dollar deposit. When you return it in good shape, you still owe 36 of the 40, so we take that from the deposit and refund 214.
>
> Add it up: 4 plus 250, minus 214. You paid exactly 40.

**On screen:** the unhappy paths, one card each.

| Case | What happens | Customer pays in total |
|---|---|---|
| Returned after 6 days | the full expected amount is still due | $40 |
| Returned with $30 of damage | damage comes out of the deposit | $70 |
| Not picked up by the end of the pickup day | fee kept, box released | $4 |
| Not returned on time | whole deposit kept, set still expected back | $254 |

> The store manager enters the damage, and it can never exceed the deposit. The refund never goes below zero.
>
> Notice that two of these cases happen because nobody does anything. No request arrives when a customer fails to show up. Something in our system has to watch the clock. Remember that; it decides part of the architecture.

## 3. Who uses the system (1 min)

**On screen:** three figures with their actions.

> Three kinds of callers.
>
> The **customer** browses, reserves, and pays, and signs in with a social account.
>
> The **store manager** adds sets and boxes, hands them over, takes them back, and records damage. Staff sign in through our company directory.
>
> The third caller is not a person. **Stripe** takes the payments and calls us back to say what happened.

## 4. The architecture (4 min)

**On screen:** build the diagram up in three steps, one service at a time.

```mermaid
flowchart LR
    Customer --> Catalog
    Customer --> Rentals
    Manager[Store manager] --> Catalog
    Manager --> Rentals

    Catalog["Catalog API<br/>App Service"]
    Rentals["Rentals API<br/>Container Apps"]
    Workers["Workers<br/>Azure Functions"]

    Catalog --> CatalogDb[("Postgres<br/>catalog")]
    Catalog --> Redis[(Redis)]
    Catalog --> Rebrickable
    Rentals --> RentalsDb[("Postgres<br/>rentals")]
    Rentals -- HTTP --> Catalog
    Rentals --> Stripe
    Stripe -- webhook --> Workers
    Workers -- commands --> Bus{{Service Bus}}
    Bus <--> Rentals
    Bus -- rental events --> Catalog
    Bus -- rental events --> Workers
    Catalog -- set views --> Hubs{{Event Hubs}}
    Hubs --> Workers
    Workers --> Cosmos[("Cosmos DB")]
```

### Catalog API

> **Catalog** knows what we have: sets, boxes, prices, condition, availability. It gets set details from Rebrickable, a public LEGO database, so the manager only types a set number. It is read far more than written, so it caches in Redis. It runs as a container on App Service.

### Rentals API

> **Rentals** knows who has what: reservations, pickups, returns, and the money rules. It asks Catalog for a box's price and value over HTTP, and asks Stripe to charge. It runs on Container Apps.

### Workers

> **Workers** react. They receive Stripe's webhooks, run the timers that notice no-shows and overdue rentals, and build two read models in Cosmos DB: rental history and popular sets. They are Azure Functions.
>
> A timer never changes a rental directly. It sends a message, and Rentals decides what it means. The rules live in one place.

### One rule

> No service reads or writes another service's database. If Rentals needs a price, it asks Catalog. If Catalog needs to know a box is out, it hears about it in a message.

### Two kinds of messaging

**On screen:** two columns.

| Service Bus | Event Hubs |
|---|---|
| Payment confirmed, set picked up, set returned | A stream of set views |
| Every message must be handled | Losing one event is fine |
| Retries, dead letters, duplicate detection | High volume, partitioned, replayable |

> We use both, for different jobs. If we lose "payment confirmed", a customer paid and got nothing. If we lose one page view, nobody will ever know.

### Secrets

> One more principle. Wherever Azure allows it, services prove who they are with an identity instead of a password or a key. No database password, no storage account key, no client secret in the pipeline. The few secrets we cannot avoid, such as the Stripe key, go into Key Vault.

## 5. Why microservices? (1.5 min)

**On screen:** "Should this be a monolith?"

> Honest answer: for a real shop of this size, probably yes. One application with clear modules and one database would be cheaper and simpler to run.
>
> We split it because this is a course, and the split lets us practise things you meet at work: three ways to host .NET on Azure, data owned by one service, calls between services, messages that arrive twice or not at all.
>
> It does have a cost. We cannot join across databases or wrap two services in one transaction. We pay for that with an outbox, idempotent consumers, and distributed tracing, and we will build all three.

## 6. Roadmap (1.5 min)

**On screen:** the phases appear as a timeline.

> There are 48 short episodes. We deploy early and then grow what is deployed.
>
> | Episodes | What we do |
> |---|---|
> | 01–03 | Set up the solution and write the first endpoint, test first |
> | 04–07 | Terraform, GitHub sign-in without secrets, first deployment, CI/CD |
> | 08–10 | Docker, Container Registry, Application Insights |
> | 11–17 | Postgres, migrations, Rebrickable, Key Vault |
> | 18–22 | Staff and customer sign-in, caching, Redis |
> | 23–28 | The Rentals service on Container Apps |
> | 29–32 | Stripe and Azure Functions |
> | 33–41 | Service Bus, the webhook, the outbox, deposits, refunds, timers |
> | 42–46 | Cosmos DB and Event Hubs |
> | 47–48 | Tracing, hardening, cost, teardown |

## 7. Before the next episode (0.5 min)

**On screen:** checklist.

- .NET 11 SDK
- Docker
- Terraform and the Azure CLI
- A GitHub account
- An Azure subscription (needed from episode 04)
- A Rebrickable API key (episode 16) and a Stripe account in test mode (episode 29)

> Some of these Azure resources cost money while they exist. The last episode tears everything down, but set a budget alert on your subscription before you create anything.
>
> Next episode we write our first lines: a solution where warnings are errors from the very first build. See you there.
