#!/usr/bin/env bash
set -euo pipefail

API_BASE_URL="${API_BASE_URL:-http://localhost:8080}"
SMOKE_USERNAME="${SMOKE_USERNAME:-1650121748}"
SMOKE_PASSWORD="${SMOKE_PASSWORD:-${SEED_ADMIN_PASSWORD:-}}"
CLAIM_SMOKE_RUN_CLAIMS="${CLAIM_SMOKE_RUN_CLAIMS:-0}"
CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_1="${CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_1:-m4-stub-smoke-1}"
CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_2="${CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_2:-m4-stub-smoke-2}"
CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_3="${CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_3:-m4-stub-smoke-3}"

if [[ -z "$SMOKE_PASSWORD" ]]; then
  printf 'SMOKE_PASSWORD or SEED_ADMIN_PASSWORD is required.\n' >&2
  exit 1
fi

if ! command -v jq >/dev/null 2>&1; then
  printf 'jq is required for claiming smoke checks.\n' >&2
  exit 1
fi

curl_opts=(--noproxy '*' -g -fsS)
tmpdir="$(mktemp -d)"

cleanup() {
  rm -rf "$tmpdir"
}
trap cleanup EXIT

request_json() {
  local method="$1"
  local path="$2"
  local output="$3"
  local token="${4:-}"
  local body="${5:-}"

  local args=("${curl_opts[@]}" -X "$method" "$API_BASE_URL$path" -H 'Content-Type: application/json' -o "$output")
  if [[ -n "$token" ]]; then
    args+=(-H "Authorization: Bearer $token")
  fi
  if [[ -n "$body" ]]; then
    args+=(-d "$body")
  fi

  curl "${args[@]}"
}

login_user() {
  local username="$1"
  local password="$2"
  local output="$3"

  request_json POST /api/auth/login "$output" "" "$(jq -nc --arg username "$username" --arg password "$password" '{username:$username,password:$password}')"
  jq -r '.access_token' "$output"
}

invite_and_login_normal_user() {
  local suffix="$1"
  local qq_id="88$(date +%s)$RANDOM$suffix"
  local invite_output="$tmpdir/invite-$suffix.json"
  local login_output="$tmpdir/login-$suffix.json"

  request_json POST /api/users/invitations "$invite_output" "$admin_token" "$(jq -nc --arg qq_id "$qq_id" '{qq_id:$qq_id,role:"normal"}')"
  local password
  password="$(jq -r '.default_password // empty' "$invite_output")"
  if [[ -z "$password" ]]; then
    password="${qq_id: -6}"
  fi

  login_user "$qq_id" "$password" "$login_output"
}

submit_single_role_claim() {
  local token="$1"
  local role_id="$2"
  local captcha_verify_param="$3"
  local output="$4"
  local body

  body="$(jq -nc \
    --arg captcha_verify_param "$captcha_verify_param" \
    --argjson role_id "$role_id" \
    '{captcha_verify_param:$captcha_verify_param,role_choices:[{task_role_id:$role_id,preference_order:1}]}')"
  request_json POST "/api/claiming/tasks/$task_id/claim" "$output" "$token" "$body"
}

admin_login="$tmpdir/admin-login.json"
admin_token="$(login_user "$SMOKE_USERNAME" "$SMOKE_PASSWORD" "$admin_login")"
test -n "$admin_token"
jq -e '.current_tenant.id != null' "$admin_login" >/dev/null

request_json GET /api/internal-services/health "$tmpdir/internal-health.json" "$admin_token"
jq -e '.services[] | select(.service == "claim-service" and .status == "healthy")' "$tmpdir/internal-health.json" >/dev/null

request_json GET /api/claiming/server-time "$tmpdir/server-time.json" "$admin_token"
jq -e '.server_time | type == "string"' "$tmpdir/server-time.json" >/dev/null

request_json GET /api/claiming/captcha/config "$tmpdir/captcha-config.json" "$admin_token"
jq -e '.provider == "aliyun" and .region != "" and .prefix != "" and .scene_id != "" and .script_url != "" and .mode == "popup" and has("encrypted_scene_id") and has("encrypted_scene_id_expires_at")' "$tmpdir/captcha-config.json" >/dev/null

request_json GET '/api/claiming/tasks?include_demo=false&page=1&page_size=5' "$tmpdir/tasks-without-demo.json" "$admin_token"
jq -e '.items != null and .page == 1 and .page_size == 5' "$tmpdir/tasks-without-demo.json" >/dev/null

request_json GET '/api/claiming/tasks?include_demo=true&page=1&page_size=20' "$tmpdir/tasks-with-demo.json" "$admin_token"
jq -e '.items | any(.is_demo == true and .status == "published" and (.roles | length == 5))' "$tmpdir/tasks-with-demo.json" >/dev/null

task_title="Claim smoke $(date -u +%Y%m%dT%H%M%SZ)"
unlock_at="$(jq -nr '(now - 60 | floor) | todateiso8601')"
deadline_at="$(jq -nr '(now + 604800 | floor) | todateiso8601')"
create_body="$(jq -nc \
  --arg title "$task_title" \
  --arg unlock_at "$unlock_at" \
  --arg deadline_at "$deadline_at" \
  '{title:$title,description:"Claiming deployment smoke task",word_count:1200,deadline_at:$deadline_at,unlock_at:$unlock_at,role_keys:["timing","proofreading"]}')"

request_json POST /api/claiming/admin/tasks "$tmpdir/task-create.json" "$admin_token" "$create_body"
task_id="$(jq -r '.task_id' "$tmpdir/task-create.json")"
timing_role_id="$(jq -r '.roles[] | select(.role_key == "timing") | .task_role_id' "$tmpdir/task-create.json")"
proofreading_role_id="$(jq -r '.roles[] | select(.role_key == "proofreading") | .task_role_id' "$tmpdir/task-create.json")"
test -n "$task_id"
test -n "$timing_role_id"
test -n "$proofreading_role_id"
jq -e '.status == "draft" and .is_demo == false and (.roles | length == 2)' "$tmpdir/task-create.json" >/dev/null

patch_body="$(jq -nc --arg description "Claiming deployment smoke task updated before publish" '{description:$description}')"
request_json PATCH "/api/claiming/admin/tasks/$task_id" "$tmpdir/task-patch.json" "$admin_token" "$patch_body"
jq -e '.description == "Claiming deployment smoke task updated before publish"' "$tmpdir/task-patch.json" >/dev/null

request_json POST "/api/claiming/admin/tasks/$task_id/publish" "$tmpdir/task-publish.json" "$admin_token"
jq -e '.status == "published"' "$tmpdir/task-publish.json" >/dev/null

request_json GET "/api/claiming/tasks/$task_id" "$tmpdir/task-detail.json" "$admin_token"
jq -e --argjson task_id "$task_id" '.task_id == $task_id and .status == "published" and (.roles | length == 2)' "$tmpdir/task-detail.json" >/dev/null

if [[ "$CLAIM_SMOKE_RUN_CLAIMS" == "1" ]]; then
  user1_token="$(invite_and_login_normal_user 1)"
  user2_token="$(invite_and_login_normal_user 2)"

  submit_single_role_claim "$user1_token" "$timing_role_id" "$CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_1" "$tmpdir/claim-1.json" &
  claim1_pid=$!
  submit_single_role_claim "$user2_token" "$timing_role_id" "$CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_2" "$tmpdir/claim-2.json" &
  claim2_pid=$!
  wait "$claim1_pid"
  wait "$claim2_pid"

  result1="$(jq -r '.result' "$tmpdir/claim-1.json")"
  result2="$(jq -r '.result' "$tmpdir/claim-2.json")"
  jq -s -e 'map(.result) | sort == ["no_available_role","succeeded"]' "$tmpdir/claim-1.json" "$tmpdir/claim-2.json" >/dev/null

  winner_token=""
  if [[ "$result1" == "succeeded" ]]; then
    winner_token="$user1_token"
  elif [[ "$result2" == "succeeded" ]]; then
    winner_token="$user2_token"
  fi
  test -n "$winner_token"

  submit_single_role_claim "$winner_token" "$proofreading_role_id" "$CLAIM_SMOKE_CAPTCHA_VERIFY_PARAM_3" "$tmpdir/claim-3.json"
  jq -e '.result == "succeeded"' "$tmpdir/claim-3.json" >/dev/null

  request_json GET '/api/claiming/my-assignments?page=1&page_size=20' "$tmpdir/my-assignments.json" "$winner_token"
  jq -e --argjson task_id "$task_id" '[.items[] | select(.task_id == $task_id)] | length >= 2' "$tmpdir/my-assignments.json" >/dev/null

  request_json GET "/api/claiming/tasks/$task_id" "$tmpdir/task-detail-after-claims.json" "$admin_token"
  jq -e '[.roles[] | select(.assignment != null)] | length == 2' "$tmpdir/task-detail-after-claims.json" >/dev/null

  request_json GET "/api/claiming/attempts?task_id=$task_id&page=1&page_size=20" "$tmpdir/public-attempts.json" "$admin_token"
  jq -e '.items | length >= 3' "$tmpdir/public-attempts.json" >/dev/null
  jq -e 'all(.items[]; (has("client_ip") | not) and (has("trace_id") | not) and (has("captcha_request_id") | not) and (has("captcha_code") | not))' "$tmpdir/public-attempts.json" >/dev/null

  request_json GET "/api/claiming/admin/attempts?task_id=$task_id&page=1&page_size=20" "$tmpdir/admin-attempts.json" "$admin_token"
  jq -e '.items | length >= 3' "$tmpdir/admin-attempts.json" >/dev/null
  jq -e '.items[0] | has("client_ip") and has("trace_id") and has("captcha_request_id") and has("captcha_code") and has("captcha_verify_code") and has("captcha_certify_id") and has("diagnostic_summary")' "$tmpdir/admin-attempts.json" >/dev/null
else
  printf 'Skipping claim submissions. Set CLAIM_SMOKE_RUN_CLAIMS=1 with valid captcha params to run queue and assignment checks.\n'
fi

printf 'Claiming smoke checks passed for %s task_id=%s\n' "$API_BASE_URL" "$task_id"
