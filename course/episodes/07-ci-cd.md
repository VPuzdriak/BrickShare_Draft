# Episode 07: CI/CD

**Length:** 13–15 minutes
**Code:** in `.github/workflows`: `ci.yml`, `cd.yml`, `infrastructure.yml`, `deploy.yml` (together they replace `azure.yml`)
**Goal:** every pull request is built and tested, and every merge to `main` puts the new code in Azure.

**You need:** what you had in episode 06.

---

## 1. Opening (1 min)

**On screen:** last episode's terminal history: `dotnet publish`, `zip`, `az webapp deploy`.

> Last time we deployed by copying a zip file from our own machine. That works once. It does not check that the tests pass, and nobody can tell which code is running.
>
> Today the pipeline takes over. A pull request is built and tested. A merge to `main` is built, tested and deployed.

## 2. The workflows (1 min)

**On screen:**

```text
ci.yml               pull request   build            restore, format, build, test
                                    terraform-check  fmt, validate

cd.yml               push to main   ci               calls ci.yml, asks for the package
                                    infrastructure   calls infrastructure.yml
                                    deploy           calls deploy.yml

infrastructure.yml   called by CD                    plan, apply
deploy.yml           called by CD                    push the package, check /health
```

> Two workflows do something on their own. CI answers one question: is this change good? CD runs CI again on what was merged, then changes Azure and deploys.
>
>
>
> CI needs nothing from Azure. CD does, and Azure trusts tokens from our `main` branch and nothing else. A pull request could not sign in if it tried. It also means a pull request shows no Terraform plan: a plan needs to read the state, so it needs an identity. We read the plan in the log after the merge.

## 3. CI: triggers (1 min)

**On screen:** create `.github/workflows/ci.yml`.

```yaml
name: CI

on:
  pull_request:
    branches:
      - main
  workflow_call:
    inputs:
      package:
        description: Publish the API and upload it as an artifact
        type: boolean
        default: false

permissions:
  contents: read
```

> `pull_request` runs it for every pull request into `main`.
>
> `workflow_call` lets another workflow run it. The caller can ask for a package. A pull request has nothing to deploy, so the default is no.
>
> The only permission is to read the code.

## 4. CI: build and test (2 min)

**On screen:** add the first job.

```yaml
jobs:
  build:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7

      - uses: actions/setup-dotnet@v6
        with:
          global-json-file: global.json

      - run: dotnet restore
      - run: dotnet format whitespace --verify-no-changes --no-restore
      - run: dotnet build --no-restore -c Release
      - run: dotnet test --no-build -c Release

      - if: inputs.package
        run: dotnet publish src/BrickShare.Catalog.Api --no-build -c Release -o artifacts/publish

      - if: inputs.package
        run: zip -r ../catalog.zip .
        working-directory: artifacts/publish

      - if: inputs.package
        uses: actions/upload-artifact@v7
        with:
          name: catalog
          path: artifacts/catalog.zip
```

> `global-json-file` installs the SDK our repository asks for, so the version is written in one place.
>
> After restore, `dotnet format whitespace` compares the files with `.editorconfig`: indentation, line endings, spaces. `--verify-no-changes` means it changes nothing and fails if it would have. It is quick, so it goes before the build.
>
> Build, then test. Warnings are errors, so an analyzer finding fails the build here, as it does on our machine.
>
> The last three steps run only when a package was asked for. `publish` and `zip` are the commands we typed last time, and `--no-build` means we package the binaries we tested.
>
> Each job runs on a fresh machine. `upload-artifact` keeps the zip file with the run, under the name `catalog`, so a later job can fetch it.

## 5. CI: check the Terraform (2 min)

**On screen:** add two more jobs.

```yaml
  changes:
    runs-on: ubuntu-latest
    permissions:
      pull-requests: read
    outputs:
      infra: ${{ steps.filter.outputs.infra }}
    steps:
      - id: filter
        if: github.event_name == 'pull_request'
        uses: dorny/paths-filter@v4
        with:
          filters: |
            infra:
              - 'infra/**'

  terraform-check:
    needs: changes
    if: github.event_name != 'pull_request' || needs.changes.outputs.infra == 'true'
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7

      - uses: hashicorp/setup-terraform@v4
        with:
          terraform_version: "~1.15"

      - run: terraform fmt -check -recursive infra

      - run: terraform -chdir=infra/bootstrap init -backend=false -input=false -lockfile=readonly
      - run: terraform -chdir=infra/bootstrap validate

      - run: terraform -chdir=infra/main init -backend=false -input=false -lockfile=readonly
      - run: terraform -chdir=infra/main validate
```

> A pull request that only touches C# has no reason to check Terraform. So the first job finds out what changed.
>
> `dorny/paths-filter` is a community action. We give it a name, `infra`, and a path pattern, and its output is `true` when the pull request touches a matching file.
>
> On a pull request it asks GitHub for the list of changed files, so there is no checkout. The only right it needs is `pull-requests: read`.
>
> It is code from outside, running in our pipeline. `@v4` follows whatever the author publishes under that tag. To freeze it, pin a full commit SHA instead.
>
> On a pull request, `terraform-check` runs only if something did. In CD it always runs.
>
> You might think of a `paths` filter on the trigger. That filters the whole workflow, and we always want the build.
>
> `-backend=false` downloads the providers and leaves the state alone, so no sign-in is needed. `validate` catches a misspelled argument or a reference to something that does not exist. We check `bootstrap` too, although the pipeline never applies it.

## 6. CD: the order of things (1.5 min)

**On screen:** replace `azure.yml` with `cd.yml`.

```yaml
name: CD

on:
  push:
    branches:
      - main
  workflow_dispatch:

permissions:
  contents: read

concurrency:
  group: cd

jobs:
  ci:
    permissions:
      contents: read
      pull-requests: read
    uses: ./.github/workflows/ci.yml
    with:
      package: true

  infrastructure:
    needs: ci
    if: github.ref == 'refs/heads/main'
    permissions:
      contents: read
      id-token: write
    uses: ./.github/workflows/infrastructure.yml

  deploy:
    needs: infrastructure
    permissions:
      id-token: write
    uses: ./.github/workflows/deploy.yml
    with:
      artifact-name: catalog
      app-name: ${{ needs.infrastructure.outputs.catalog_app_name }}
      app-url: ${{ needs.infrastructure.outputs.catalog_url }}
```

> Each job has no steps, only `uses`. GitHub calls these **reusable workflows**: CD says what runs and in which order, build and test are written once, and each file stays short. The files must sit directly in `.github/workflows`; subfolders don't work.
>
> `needs` means nothing in Azure changes until CI passes, and nothing is deployed until the infrastructure is in place. `if` keeps a manual run from another branch away from Azure. When `infrastructure` is skipped, `deploy` is skipped too.
>
> A called workflow can never have more rights than its caller gives it, so every right is granted here. `id-token: write` is the right to ask GitHub for a token. Last episode the whole workflow had it. Now only the two jobs that sign in do.
>
> `ci.yml` asks for `pull-requests: read` for its filter step. That step does not run on `main`, but without the grant GitHub refuses to start the run.

## 7. Infrastructure (1 min)

**On screen:** create `.github/workflows/infrastructure.yml`.

```yaml
name: Infrastructure

on:
  workflow_call:
    outputs:
      catalog_app_name:
        value: ${{ jobs.apply.outputs.catalog_app_name }}
      catalog_url:
        value: ${{ jobs.apply.outputs.catalog_url }}

env:
  ARM_USE_OIDC: true
  ARM_CLIENT_ID: ${{ vars.AZURE_CLIENT_ID }}
  ARM_TENANT_ID: ${{ vars.AZURE_TENANT_ID }}
  ARM_SUBSCRIPTION_ID: ${{ vars.AZURE_SUBSCRIPTION_ID }}

jobs:
  apply:
    runs-on: ubuntu-latest
    outputs:
      catalog_app_name: ${{ steps.terraform.outputs.catalog_app_name }}
      catalog_url: ${{ steps.terraform.outputs.catalog_url }}
    defaults:
      run:
        working-directory: infra/main
    steps:
      - uses: actions/checkout@v7

      - uses: hashicorp/setup-terraform@v4
        with:
          terraform_version: "~1.15"
          terraform_wrapper: false

      - run: terraform init -input=false -lockfile=readonly
      - run: terraform plan -input=false -out=main.tfplan
      - run: terraform apply -input=false main.tfplan

      - id: terraform
        run: |
          echo "catalog_app_name=$(terraform output -raw catalog_app_name)" >> "$GITHUB_OUTPUT"
          echo "catalog_url=$(terraform output -raw catalog_url)" >> "$GITHUB_OUTPUT"
```

> These are the steps from last episode. The `ARM_` variables come with them: `env` in the caller does not reach a called workflow.
>
> Plan and apply run every time, even when `infra` did not change. With nothing to do, Terraform changes nothing. In return, a run that failed halfway is picked up by the next one, and a setting changed by hand in the portal is usually put back.
>
> Deployment needs the app's name, and Terraform knows it. The value travels from the step to the job, and from the job to the workflow. `terraform_wrapper: false` turns off a helper script that the setup action puts around `terraform`, so `output -raw` gives us the bare value.

## 8. Deploy (1.5 min)

**On screen:** create `.github/workflows/deploy.yml`.

```yaml
name: Deploy

on:
  workflow_call:
    inputs:
      artifact-name:
        required: true
        type: string
      app-name:
        required: true
        type: string
      app-url:
        required: true
        type: string

jobs:
  web-app:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/download-artifact@v8
        with:
          name: ${{ inputs.artifact-name }}

      - uses: azure/login@v3
        with:
          client-id: ${{ vars.AZURE_CLIENT_ID }}
          tenant-id: ${{ vars.AZURE_TENANT_ID }}
          subscription-id: ${{ vars.AZURE_SUBSCRIPTION_ID }}

      - run: >
          az webapp deploy
          --resource-group rg-brickshare
          --name ${{ inputs.app-name }}
          --src-path catalog.zip
          --type zip

      - run: >
          curl --fail --silent --show-error
          --retry 10 --retry-delay 15 --retry-all-errors
          ${{ inputs.app-url }}/health
```

> No checkout and no .NET SDK: this job does not build anything. It is told which artifact to take, and downloads the package that CI built and tested in this run.
>
> `azure/login` signs the Azure CLI in with the same identity, again with no secret. A called workflow from our own repository, on `main`, gets the same token subject, so Azure accepts it. The identity already has **Contributor** on the resource group, so no new role is needed.
>
> The last step is our check. If `/health` does not answer after ten retries, the run fails. It tells us the app is up. It does not tell us which version answered.

## 9. Watch it work (2 min)

**On screen:** commit on a branch, push, open a pull request.

> `build` and `changes` run. We changed only workflow files, so `terraform-check` is skipped.

**On screen:** in `tests/BrickShare.Catalog.Api.Tests/HealthTests.cs`, change `HttpStatusCode.OK` to `HttpStatusCode.NotFound`, commit, push.

> Let's break a test on purpose. The build goes red, and the pull request says so.

**On screen:** revert the change, push, wait for green, merge, open the CD run.

```text
Healthy
```

> CI runs again, then infrastructure, then deploy, and the last line of the log comes from our API in Azure.

## 10. Make the check count (1 min)

**On screen:** repository **Settings** → **Rules** → **Rulesets** → **New branch ruleset**.

- Target: the default branch
- Enforcement status: **Active**
- **Require a pull request before merging**
- **Require status checks to pass**: add `build`, `changes` and `terraform-check`

> A red check is only advice until the branch requires it. Now nothing reaches `main` without a pull request that builds and passes its tests.
>
> A skipped job counts as passed, so a pull request without Terraform changes is not stuck. That is also why `changes` is on the list: if it failed, `terraform-check` would be skipped.
>
> The check names are the job names, and GitHub offers them once they have run. On a free plan, rulesets are enforced on public repositories only.

## 11. Wrap up (0.5 min)

- Pull requests are formatted, built and tested, without any access to Azure
- Terraform is checked when it changes
- `main` runs CI again, applies the infrastructure and deploys the package that was tested
- The run fails if `/health` does not answer

> We now have the full path from a commit to a running API. But we are deploying loose files onto a runtime that Azure chooses. Next episode we put the API in a container, so what runs in Azure is exactly what we built.
