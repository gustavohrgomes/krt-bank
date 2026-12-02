# Build context: repository root (docker build -f src/KrtBank.Consumers.Sample/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY src/KrtBank.Consumers.Sample/KrtBank.Consumers.Sample.csproj src/KrtBank.Consumers.Sample/
COPY src/KrtBank.Accounts.Contracts/KrtBank.Accounts.Contracts.csproj src/KrtBank.Accounts.Contracts/
COPY src/KrtBank.ServiceDefaults/KrtBank.ServiceDefaults.csproj src/KrtBank.ServiceDefaults/
RUN dotnet restore src/KrtBank.Consumers.Sample/KrtBank.Consumers.Sample.csproj

COPY src/ src/
RUN dotnet publish src/KrtBank.Consumers.Sample/KrtBank.Consumers.Sample.csproj -c Release --no-restore -o /app/publish

# aspnet, not runtime: ServiceDefaults references the ASP.NET Core shared framework (health checks).
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "KrtBank.Consumers.Sample.dll"]
