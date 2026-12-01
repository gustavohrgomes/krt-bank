# Build context: repository root (docker build -f src/KrtBank.Accounts.Api/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from the project files only, so the layer is cached until a dependency changes.
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/KrtBank.Accounts.Api/KrtBank.Accounts.Api.csproj src/KrtBank.Accounts.Api/
COPY src/KrtBank.Accounts.Application/KrtBank.Accounts.Application.csproj src/KrtBank.Accounts.Application/
COPY src/KrtBank.Accounts.Contracts/KrtBank.Accounts.Contracts.csproj src/KrtBank.Accounts.Contracts/
COPY src/KrtBank.Accounts.Domain/KrtBank.Accounts.Domain.csproj src/KrtBank.Accounts.Domain/
COPY src/KrtBank.Accounts.Infrastructure/KrtBank.Accounts.Infrastructure.csproj src/KrtBank.Accounts.Infrastructure/
COPY src/KrtBank.ServiceDefaults/KrtBank.ServiceDefaults.csproj src/KrtBank.ServiceDefaults/
RUN dotnet restore src/KrtBank.Accounts.Api/KrtBank.Accounts.Api.csproj

COPY src/ src/
RUN dotnet publish src/KrtBank.Accounts.Api/KrtBank.Accounts.Api.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
# curl backs the compose healthcheck on /health/ready.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "KrtBank.Accounts.Api.dll"]
