#!/bin/sh
# Applies all migrations in order, then exits 0. Any failure exits non-zero, so dependent services never start
# against a half-migrated database (docker compose: depends_on ... condition: service_completed_successfully).
#
# Required environment:
#   ConnectionStrings__Database       Catalog + tenant data (the API's database)
#   ConnectionStrings__Notifications  The Notifications service's own database
set -eu

: "${ConnectionStrings__Database:?ConnectionStrings__Database is required}"
: "${ConnectionStrings__Notifications:?ConnectionStrings__Notifications is required}"

# The bundles build each service's host only to create its DbContext. That host must not need a broker: use the
# in-memory transport. The app is never started, so nothing else (JWT secret, Redis) is read.
export Messaging__Transport=InMemory

cd /migrator

echo "==> Catalog (tenants, users)"
./catalog --connection "$ConnectionStrings__Database"

echo "==> Tenant data (projects, tasks, outbox)"
./tenant --connection "$ConnectionStrings__Database"

echo "==> Notifications"
./notifications --connection "$ConnectionStrings__Notifications"

echo "All migrations applied."
