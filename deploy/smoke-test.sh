#!/usr/bin/env bash
# End-to-end smoke test against a running system (docker compose up). Used by the CD workflow and locally.
#   register tenant -> create project -> add task -> complete it -> poll Notifications until it appears
# Needs only bash and curl (no jq). Exits non-zero at the first failing step.
#
# Usage: deploy/smoke-test.sh [api-url] [notifications-url]
set -euo pipefail

API="${1:-http://localhost:8080}"
NOTIFICATIONS="${2:-http://localhost:8081}"
READY_TIMEOUT="${READY_TIMEOUT:-180}"

pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; [ -n "${2:-}" ] && echo "      $2"; exit 1; }

# Extracts a top-level string/number field from a flat JSON object.
json_field() { sed -n "s/.*\"$1\":\"\{0,1\}\([^\",}]*\)\"\{0,1\}.*/\1/p" <<<"$2"; }

wait_ready() {
  local name="$1" url="$2" deadline=$((SECONDS + READY_TIMEOUT))
  until curl -fsS "$url/health/ready" >/dev/null 2>&1; do
    [ "$SECONDS" -ge "$deadline" ] && fail "$name ready" "$(curl -sS "$url/health/ready" 2>&1 || true)"
    sleep 3
  done
  pass "$name /health/ready"
}

wait_ready "api" "$API"
wait_ready "notifications" "$NOTIFICATIONS"

suffix="$(date +%s)$RANDOM"
register=$(curl -fsS -X POST "$API/api/auth/register-tenant" -H 'Content-Type: application/json' -d "{
  \"companyName\": \"Smoke $suffix\", \"slug\": \"smoke-$suffix\", \"adminFullName\": \"Smoke Admin\",
  \"adminEmail\": \"admin-$suffix@smoke.example.com\", \"adminPassword\": \"Str0ng-Passw0rd!\" }") \
  || fail "register tenant"
token=$(json_field accessToken "$register")
[ -n "$token" ] || fail "register tenant" "no accessToken in: $register"
pass "register tenant"

auth=(-H "Authorization: Bearer $token" -H 'Content-Type: application/json')

project=$(curl -fsS -X POST "$API/api/projects" "${auth[@]}" -d '{"name":"Smoke project"}') || fail "create project"
project_id=$(json_field id "$project")
[ -n "$project_id" ] || fail "create project" "no id in: $project"
pass "create project $project_id"

task=$(curl -fsS -X POST "$API/api/projects/$project_id/tasks" "${auth[@]}" -d '{"title":"Smoke task","priority":"High"}') \
  || fail "add task"
task_id=$(json_field id "$task")
[ -n "$task_id" ] || fail "add task" "no id in: $task"
pass "add task $task_id"

status=$(curl -sS -o /dev/null -w '%{http_code}' -X POST "$API/api/projects/$project_id/tasks/$task_id/complete" "${auth[@]}")
[ "$status" = "204" ] || fail "complete task" "HTTP $status"
pass "complete task"

# API outbox -> RabbitMQ -> Notifications consumer -> its database -> its HTTP API, with the API's token.
deadline=$((SECONDS + 60))
until curl -fsS "$NOTIFICATIONS/api/notifications" -H "Authorization: Bearer $token" | grep -q "$task_id"; do
  [ "$SECONDS" -ge "$deadline" ] && fail "notification delivered" "task $task_id not in /api/notifications after 60 s"
  sleep 2
done
pass "notification delivered"

echo "Smoke test passed."
