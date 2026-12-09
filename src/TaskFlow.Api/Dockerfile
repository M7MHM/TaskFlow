# syntax=docker/dockerfile:1
# Build context: the repository root (docker build -f src/TaskFlow.Api/Dockerfile .).

# ---- build: restore (cached on project files only) and publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore inputs first, so the restore layer is reused until a project file or a package version changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/TaskFlow.Domain/TaskFlow.Domain.csproj src/TaskFlow.Domain/
COPY src/TaskFlow.Contracts/TaskFlow.Contracts.csproj src/TaskFlow.Contracts/
COPY src/TaskFlow.Application/TaskFlow.Application.csproj src/TaskFlow.Application/
COPY src/TaskFlow.Infrastructure/TaskFlow.Infrastructure.csproj src/TaskFlow.Infrastructure/
COPY src/TaskFlow.Api/TaskFlow.Api.csproj src/TaskFlow.Api/
RUN dotnet restore src/TaskFlow.Api/TaskFlow.Api.csproj

COPY src/TaskFlow.Domain/ src/TaskFlow.Domain/
COPY src/TaskFlow.Contracts/ src/TaskFlow.Contracts/
COPY src/TaskFlow.Application/ src/TaskFlow.Application/
COPY src/TaskFlow.Infrastructure/ src/TaskFlow.Infrastructure/
COPY src/TaskFlow.Api/ src/TaskFlow.Api/
RUN dotnet publish src/TaskFlow.Api/TaskFlow.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---- runtime: ASP.NET Core only, no SDK, non-root
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is used only by the container health check in docker-compose.yml.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/publish .

# The "app" user ships with the .NET images (non-root, UID 1654).
USER app
ENTRYPOINT ["dotnet", "TaskFlow.Api.dll"]
