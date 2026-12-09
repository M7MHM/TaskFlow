# syntax=docker/dockerfile:1
# Migrator: applies every EF Core migration (Catalog, Tenant, Notifications) as an explicit deployment step, then exits.
# Build context: the repository root (docker build -f deploy/migrator/Dockerfile .).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src

# dotnet-ef comes from the repository's tool manifest, so the bundle is built by the pinned EF version.
COPY dotnet-tools.json global.json Directory.Build.props Directory.Packages.props .editorconfig ./
RUN dotnet tool restore

COPY src/ src/

# A migration bundle is a self-contained executable: the runtime image needs neither the SDK nor the source.
# The bundle builds the startup project's host to create the DbContext; it runs with a dummy configuration
# (see migrate.sh), never starts the app, and receives the real connection string through --connection.
# `dotnet ef` builds the projects but does not restore them, so restore first, for the bundle's runtime.
RUN RID="linux-$( [ "$TARGETARCH" = "arm64" ] && echo arm64 || echo x64 )" \
    && dotnet restore src/TaskFlow.Api -r $RID \
    && dotnet restore src/TaskFlow.Notifications -r $RID \
    && BUNDLE="dotnet ef migrations bundle --configuration Release --self-contained --target-runtime $RID --force" \
    && $BUNDLE --project src/TaskFlow.Infrastructure --startup-project src/TaskFlow.Api \
               --context CatalogDbContext --output /bundles/catalog \
    && $BUNDLE --project src/TaskFlow.Infrastructure --startup-project src/TaskFlow.Api \
               --context TenantDbContext --output /bundles/tenant \
    && $BUNDLE --project src/TaskFlow.Notifications --startup-project src/TaskFlow.Notifications \
               --context NotificationsDbContext --output /bundles/notifications

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0 AS runtime
WORKDIR /migrator
COPY --from=build /bundles/ ./
COPY deploy/migrator/migrate.sh ./migrate.sh

USER app
ENTRYPOINT ["/bin/sh", "/migrator/migrate.sh"]
