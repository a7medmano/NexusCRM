#!/usr/bin/env bash
# End-to-end check against a running instance.
#
#   scripts/e2e.sh http://localhost:5081
#
# It walks the whole product the way a person would: create a workspace, sign in, write with an
# idempotency key and replay it, move a deal through the pipeline, read the report, then prove that
# a second workspace cannot see any of it. Every step prints the status it expected and got, and the
# script exits non-zero on the first mismatch.
set -uo pipefail

BASE="${1:-http://localhost:5081}"
STAMP="$(date +%s)"
PASS=0
FAIL=0

check() {
  local label="$1" expected="$2" actual="$3"
  if [ "$expected" = "$actual" ]; then
    printf '  ok   %-52s %s\n' "$label" "$actual"
    PASS=$((PASS + 1))
  else
    printf '  FAIL %-52s expected %s, got %s\n' "$label" "$expected" "$actual"
    FAIL=$((FAIL + 1))
  fi
}

code() { # code METHOD PATH [BODY] [EXTRA HEADERS...]
  local method="$1" path="$2" body="${3:-}" ; shift 3 || true
  local args=(-s -o /tmp/nexuscrm-e2e-body.json -w '%{http_code}' -X "$method" "$BASE$path")
  if [ -n "$body" ]; then args+=(-H 'Content-Type: application/json' -d "$body"); fi
  for header in "$@"; do args+=(-H "$header"); done
  curl "${args[@]}"
}

json() { python3 -c "import json,sys;d=json.load(open('/tmp/nexuscrm-e2e-body.json'));print(eval(sys.argv[1],{'d':d}))" "$1" 2>/dev/null; }

echo "NexusCRM end-to-end against $BASE"

check "landing page" "200" "$(code GET /)"

A_EMAIL="e2e.a.$STAMP@nexuscrm.test"
B_EMAIL="e2e.b.$STAMP@nexuscrm.test"

check "register workspace A" "201" "$(code POST /api/v1/auth/register "{\"tenantName\":\"E2E Alpha $STAMP\",\"email\":\"$A_EMAIL\",\"password\":\"Sup3rSecret!42\",\"fullName\":\"Alpha Owner\"}")"
TOKEN_A="$(json "d['accessToken']")"
TENANT_A="$(json "d['user']['tenantId']")"

check "register workspace B" "201" "$(code POST /api/v1/auth/register "{\"tenantName\":\"E2E Beta $STAMP\",\"email\":\"$B_EMAIL\",\"password\":\"Sup3rSecret!42\",\"fullName\":\"Beta Owner\"}")"
TOKEN_B="$(json "d['accessToken']")"

check "login" "200" "$(code POST /api/v1/auth/login "{\"email\":\"$A_EMAIL\",\"password\":\"Sup3rSecret!42\"}")"
check "wrong password" "401" "$(code POST /api/v1/auth/login "{\"email\":\"$A_EMAIL\",\"password\":\"nope\"}")"
check "no token" "401" "$(code GET /api/v1/contacts)"

KEY="e2e-$STAMP-contact"
check "create contact" "201" "$(code POST /api/v1/contacts "{\"fullName\":\"Hassan Ibrahim\",\"email\":\"hassan.$STAMP@e2e.test\",\"company\":\"Cairo Metal Works\"}" "Authorization: Bearer $TOKEN_A" "Idempotency-Key: $KEY")"
CONTACT_A="$(json "d['id']")"

REPLAY_CODE="$(code POST /api/v1/contacts "{\"fullName\":\"Hassan Ibrahim\",\"email\":\"hassan.$STAMP@e2e.test\",\"company\":\"Cairo Metal Works\"}" "Authorization: Bearer $TOKEN_A" "Idempotency-Key: $KEY")"
check "replayed create" "200" "$REPLAY_CODE"

check "same key, other body" "409" "$(code POST /api/v1/contacts "{\"fullName\":\"Someone Else\",\"email\":\"other.$STAMP@e2e.test\"}" "Authorization: Bearer $TOKEN_A" "Idempotency-Key: $KEY")"
check "no idempotency key" "400" "$(code POST /api/v1/contacts "{\"fullName\":\"No Key\",\"email\":\"nokey.$STAMP@e2e.test\"}" "Authorization: Bearer $TOKEN_A")"

check "create deal" "201" "$(code POST /api/v1/deals "{\"title\":\"Fleet pilot\",\"contactId\":\"$CONTACT_A\",\"amountMinor\":18500000,\"currency\":\"EGP\"}" "Authorization: Bearer $TOKEN_A" "Idempotency-Key: e2e-$STAMP-deal")"
DEAL_A="$(json "d['id']")"

check "move deal to Won" "200" "$(code POST "/api/v1/deals/$DEAL_A/stage" '{"stage":"Won"}' "Authorization: Bearer $TOKEN_A" "Idempotency-Key: e2e-$STAMP-stage")"
check "closed deal cannot be edited" "409" "$(code PATCH "/api/v1/deals/$DEAL_A" "{\"title\":\"Changed\",\"amountMinor\":1,\"currency\":\"EGP\"}" "Authorization: Bearer $TOKEN_A")"

check "report" "200" "$(code GET /api/v1/reports/pipeline "" "Authorization: Bearer $TOKEN_A")"
check "jobs" "200" "$(code GET /api/v1/jobs "" "Authorization: Bearer $TOKEN_A")"

# ---- the isolation check: workspace B against workspace A's rows ----
check "B lists contacts" "200" "$(code GET /api/v1/contacts "" "Authorization: Bearer $TOKEN_B")"
B_TOTAL="$(json "d['totalItems']")"
check "B sees zero contacts" "0" "$B_TOTAL"
check "B reads A's contact" "404" "$(code GET "/api/v1/contacts/$CONTACT_A" "" "Authorization: Bearer $TOKEN_B")"
check "B reads A's deal" "404" "$(code GET "/api/v1/deals/$DEAL_A" "" "Authorization: Bearer $TOKEN_B")"
check "B patches A's contact" "404" "$(code PATCH "/api/v1/contacts/$CONTACT_A" "{\"fullName\":\"Hijack\",\"email\":\"hijack@e2e.test\"}" "Authorization: Bearer $TOKEN_B")"
check "B deletes A's contact" "404" "$(code DELETE "/api/v1/contacts/$CONTACT_A" "" "Authorization: Bearer $TOKEN_B")"
check "B cannot attach to A's contact" "404" "$(code POST /api/v1/deals "{\"title\":\"Injected\",\"contactId\":\"$CONTACT_A\",\"amountMinor\":1000,\"currency\":\"EGP\"}" "Authorization: Bearer $TOKEN_B" "Idempotency-Key: e2e-$STAMP-inject")"

echo
echo "passed $PASS, failed $FAIL (workspace A = $TENANT_A)"
[ "$FAIL" -eq 0 ]
