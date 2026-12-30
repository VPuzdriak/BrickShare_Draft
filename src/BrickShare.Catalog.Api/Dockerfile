FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG TARGETARCH
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/BrickShare.Catalog.Api/BrickShare.Catalog.Api.csproj src/BrickShare.Catalog.Api/
COPY src/BrickShare.ServiceDefaults/BrickShare.ServiceDefaults.csproj src/BrickShare.ServiceDefaults/
RUN dotnet restore src/BrickShare.Catalog.Api -a $TARGETARCH

COPY .editorconfig ./
COPY src/ src/
RUN dotnet publish src/BrickShare.Catalog.Api --no-restore -c Release -a $TARGETARCH -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "BrickShare.Catalog.Api.dll"]