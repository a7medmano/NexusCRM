# syntax=docker/dockerfile:1
# Multi-stage build: the SDK never reaches the runtime image.

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, on its own layer: package restore is cached until a csproj changes.
COPY NexusCRM.sln Directory.Build.props ./
COPY src/NexusCRM.Domain/NexusCRM.Domain.csproj src/NexusCRM.Domain/
COPY src/NexusCRM.Infrastructure/NexusCRM.Infrastructure.csproj src/NexusCRM.Infrastructure/
COPY src/NexusCRM.Migrations.PostgreSql/NexusCRM.Migrations.PostgreSql.csproj src/NexusCRM.Migrations.PostgreSql/
COPY src/NexusCRM.Api/NexusCRM.Api.csproj src/NexusCRM.Api/
COPY tests/NexusCRM.Tests/NexusCRM.Tests.csproj tests/NexusCRM.Tests/
RUN dotnet restore src/NexusCRM.Api/NexusCRM.Api.csproj

# Then the code.
COPY . .
RUN dotnet publish src/NexusCRM.Api/NexusCRM.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Run as a non-root user: a container escape should not land as root.
RUN groupadd --gid 64198 app \
 && useradd --uid 64198 --gid app --create-home app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_NOLOGO=true

COPY --from=build --chown=app:app /app/publish .

USER app
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=20s --retries=3 \
  CMD ["dotnet", "--info"]

ENTRYPOINT ["dotnet", "NexusCRM.Api.dll"]
