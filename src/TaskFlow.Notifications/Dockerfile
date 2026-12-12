# syntax=docker/dockerfile:1
# Build context: the repository root (docker build -f src/TaskFlow.Notifications/Dockerfile .).

# ---- build: restore (cached on project files only) and publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# The service references TaskFlow.Contracts only.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/TaskFlow.Contracts/TaskFlow.Contracts.csproj src/TaskFlow.Contracts/
COPY src/TaskFlow.Notifications/TaskFlow.Notifications.csproj src/TaskFlow.Notifications/
RUN dotnet restore src/TaskFlow.Notifications/TaskFlow.Notifications.csproj

COPY src/TaskFlow.Contracts/ src/TaskFlow.Contracts/
COPY src/TaskFlow.Notifications/ src/TaskFlow.Notifications/
RUN dotnet publish src/TaskFlow.Notifications/TaskFlow.Notifications.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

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
ENTRYPOINT ["dotnet", "TaskFlow.Notifications.dll"]
