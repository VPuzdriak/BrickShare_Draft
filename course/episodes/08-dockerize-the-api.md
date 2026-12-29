# Episode 08: Dockerize the API

**Length:** 13–15 minutes
**Code:** `src/BrickShare.Catalog.Api/Dockerfile`, `.dockerignore` in the repository root, `.github/workflows/ci.yml`
**Goal:** the Catalog API runs in a small container on our machine and answers `/health`, and every pull request builds the image.

**You need:** Docker Desktop, or Docker Engine with BuildKit, running.

---

## 1. Opening (1 min)

**On screen:** `.github/workflows/ci.yml`, the publish and zip steps.

> We ship a zip file of our application. Everything under it, the operating system and the .NET runtime, is chosen and updated by App Service. Our machine has one version, the build runner has another, Azure has a third.
>
> A container image holds the application and what it runs on. We build it once, and the same thing runs on our machine and in Azure. Today we build the image and run it here. Next episode it goes to Azure.

## 2. Multi-stage build (1.5 min)

**On screen:** two boxes.

```text
build stage      .NET SDK            restore, compile, publish
                                          │  copy the published files
final stage      ASP.NET runtime     the image we ship
```

> To build the API we need the SDK: compiler, NuGet, MSBuild. To run it we need only the runtime. Everything extra in the image we ship is more to download, and more that can have a security hole.
>
> So our Dockerfile, `src/BrickShare.Catalog.Api/Dockerfile`, has two stages. The first one compiles. The second one starts from a clean runtime image and copies in the result. The first stage is thrown away.
>
> The .NET SDK can also build an image without a Dockerfile, with `dotnet publish /t:PublishContainer`. We write the Dockerfile, because you will meet them in every language, and it shows each step.

## 3. The build stage (3 min)

**On screen:** create `src/BrickShare.Catalog.Api/Dockerfile`.

```dockerfile
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG TARGETARCH
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/BrickShare.Catalog.Api/BrickShare.Catalog.Api.csproj src/BrickShare.Catalog.Api/
RUN dotnet restore src/BrickShare.Catalog.Api -a $TARGETARCH
```

> We start from Microsoft's SDK image and call the stage `build`.
>
> Next we copy only the files that decide which packages we need: the SDK version in `global.json`, the shared properties in `Directory.Build.props`, the central package versions in `Directory.Packages.props`, all three in the repository root, and the project file, `src/BrickShare.Catalog.Api/BrickShare.Catalog.Api.csproj`. Then we restore.
>
> Why not copy everything at once? Docker keeps the result of each line, and runs a line again only when its input changed. Our code changes all day. Our packages rarely do. In this order, a code change reuses the restore.
>
> The paths start at the repository root. `Directory.Build.props` and `Directory.Packages.props` live there, so the build needs to see the root, even though `src/BrickShare.Catalog.Api/Dockerfile` sits next to the project.

```dockerfile
COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/BrickShare.Catalog.Api --no-restore -c Release -a $TARGETARCH -o /app
```

> Now the code in `src/`, and `.editorconfig` from the repository root, so the analyzers in the container follow the same rules as on our machine. Warnings are errors here too.
>
> `--no-restore` uses the packages from the line above.
>
> About `BUILDPLATFORM` and `TARGETARCH`. Docker sets both. Many of us have an ARM machine, and App Service runs x64. `--platform=$BUILDPLATFORM` runs the SDK natively on whatever builds the image, and `-a $TARGETARCH` tells .NET which processor to compile for. No emulation.

## 4. The final stage (2 min)

**On screen:** add the second stage to `src/BrickShare.Catalog.Api/Dockerfile`.

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "BrickShare.Catalog.Api.dll"]
```

> Four lines. Start from the ASP.NET runtime, copy the published files out of the `build` stage, say what to run.
>
> `resolute` is Ubuntu 26.04. **Chiseled** means Ubuntu cut down to the files .NET needs. No shell, no package manager, and the app does not run as root. If someone finds a way to run a command through our API, there is very little to run.
>
> It has one cost. There is no ICU library, so .NET runs in **globalization invariant mode**: no culture-specific formatting or sorting. There is no time zone database either. Our API needs neither today. When yours does, use the `-chiseled-extra` tag, which has both.
>
> The tag `11.0-resolute-chiseled` moves: each rebuild picks up the latest patched runtime. If you need the exact same base every time, pin the image digest, and then updating it is your job.

## 5. `.dockerignore` (1 min)

**On screen:** create `.dockerignore` in the repository root, next to `BrickShare.slnx`, not next to `src/BrickShare.Catalog.Api/Dockerfile`.

```text
BrickShare_Draft/                  repository root = build context
├── .dockerignore                  here
├── BrickShare.slnx
└── src/
    └── BrickShare.Catalog.Api/
        └── Dockerfile
```

> Docker looks for `.dockerignore` in the root of the build context, the folder we give to `docker build`. Ours is the repository root. A `.dockerignore` next to `src/BrickShare.Catalog.Api/Dockerfile` would be silently ignored.

**On screen:** the content of `.dockerignore`.

```text
**/bin
**/obj
```

> `COPY src/ src/` copies everything in `src/`, including the `src/BrickShare.Catalog.Api/bin` and `src/BrickShare.Catalog.Api/obj` folders from our own machine. `src/BrickShare.Catalog.Api/obj` holds the result of **our** restore, and it would overwrite the one made in the container. Without `.dockerignore` in the repository root, the publish fails:

```text
error NETSDK1047: Assets file '/source/src/BrickShare.Catalog.Api/obj/project.assets.json'
doesn't have a target for 'net11.0/linux-arm64'.
```

> On an x64 machine it says `linux-x64`.

## 6. Build and run (2 min)

**On screen:** terminal, from the repository root.

```bash
docker build -f src/BrickShare.Catalog.Api/Dockerfile -t brickshare-catalog:local .
```

> `-f` points at `src/BrickShare.Catalog.Api/Dockerfile`. The dot at the end is the **build context**, the folder the `COPY` lines read from: the repository root. `-t` gives the image a name and a tag.

```bash
docker run --rm --name catalog -p 8080:8080 brickshare-catalog:local
```

```text
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://[::]:8080
info: Microsoft.Hosting.Lifetime[0]
      Hosting environment: Production
```

> Two things to notice. The .NET images listen on port **8080**, not the port from `src/BrickShare.Catalog.Api/Properties/launchSettings.json`, which is only for `dotnet run`. And the environment is **Production**, so `src/BrickShare.Catalog.Api/appsettings.Development.json` is not used.
>
> `-p 8080:8080` connects a port on our machine to the port in the container.

**On screen:** second terminal.

```bash
curl http://localhost:8080/health
```

```text
Healthy
```

```bash
curl -i http://localhost:8080/sets -H "Content-Type: application/json" \
  -d '{"number":"10294-1","name":"Titanic"}'
```

```text
HTTP/1.1 201 Created
```

> That is our API, running in a container.

## 7. Look inside (1.5 min)

```bash
docker exec catalog sh
```

```text
exec: "sh": executable file not found in $PATH
```

> No shell. That is what we asked for. It also means you cannot poke around in a running container; you read its logs with `docker logs`. For the same reason there is no `HEALTHCHECK` line in `src/BrickShare.Catalog.Api/Dockerfile`: there is no `curl` to run it. App Service calls `/health` from outside.

```bash
docker top catalog
```

```text
UID     ...     CMD
1654    ...     dotnet BrickShare.Catalog.Api.dll
```

> User 1654, the `app` user from the image. Not root.

```bash
docker images
```

```text
mcr.microsoft.com/dotnet/sdk:11.0       911MB
mcr.microsoft.com/dotnet/aspnet:11.0    287MB
brickshare-catalog:local                137MB
```

> The SDK is over 900 MB. The normal runtime image is under 300. Ours, with the application in it, is about half of that. Your numbers will differ a little. Pull the first two if you want to compare; the second is not on your machine yet.

**On screen:** change anything in `src/BrickShare.Catalog.Api/Program.cs`, build again, point at the `CACHED` lines. Then undo the change.

> Restore is cached. Only the publish runs again.

## 8. Build the image in CI (1.5 min)

**On screen:** in `.github/workflows/ci.yml`, add a job under `jobs`, after `build`.

```yaml
  image:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7

      - run: docker build -f src/BrickShare.Catalog.Api/Dockerfile -t brickshare-catalog:ci .
```

> `src/BrickShare.Catalog.Api/Dockerfile` is code, and nothing checks it yet. `dotnet build` can be green while the image no longer builds, for example after we add a project and forget its `COPY` line.
>
> So CI builds the image, with the same command we typed. There is no .NET SDK to install, because the SDK is in the build stage, and Docker is already on the runner.
>
> It is a job of its own, so it runs next to `build` and the pull request shows which one failed. CD calls this workflow too, so a broken image also stops a deployment.
>
> We build the image and throw it away. It is not pushed anywhere, and CD still deploys the zip file.

**On screen:** commit on a branch, push, open a pull request. Show the `image` check. Then **Settings** → **Rules** → **Rulesets**, open the ruleset from last episode and add `image` to the required status checks.

> Like last time, a check only blocks a merge once the branch requires it.

## 9. Wrap up (0.5 min)

**On screen:** `Ctrl+C` in the first terminal.

- A two-stage Dockerfile, `src/BrickShare.Catalog.Api/Dockerfile`: the SDK builds, a chiseled runtime runs
- Restore is cached until the packages change
- No shell, not root, listening on 8080
- `/health` answers from the container
- Every pull request builds the image

> One thing to remember: `src/BrickShare.Catalog.Api/Dockerfile` lists project files by name. When the API gets a reference to another project, add a `COPY` line for it. If you forget, CI tells you.
>
> We have nowhere to keep the image, and the pipeline still deploys a zip file. Next episode: a container registry, the pipeline pushes the image there, and App Service runs it.
