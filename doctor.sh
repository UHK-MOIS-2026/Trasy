#!/usr/bin/env sh
# Read-only diagnosis. Never starts services, installs software or changes data.
set -u
TRASY_ROOT=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd) || exit 1
cd "$TRASY_ROOT" || exit 1
. "$TRASY_ROOT/scripts/check-common.sh"
TRASY_DOTNET=dotnet
trasy_require_backend=0
trasy_require_ai=0
trasy_api_url=http://localhost:5073
trasy_ollama_url=http://localhost:11434
trasy_model=qwen3:8b
trasy_compose_file=compose.development.yaml

while [ "$#" -gt 0 ]; do
    case "$1" in
        --help|-h)
            cat <<'EOF'
Usage: ./doctor.sh [--dotnet PATH] [--require-backend] [--require-ai]
                   [--api-url URL] [--ollama-url URL] [--model NAME] [--compose-file FILE]

Checks SDK/runtimes, Docker/Compose, database readiness, API /health,
the model in Ollama /api/tags, and the running API's recorded routing selection.
No inference, external ORS request, installation, startup or data change occurs.
HTTP probes run from this host and have a 5-second limit; they do not prove
backend-to-Ollama connectivity. URLs are host-accessible base URLs.

Default missing/stopped runtime services are WARN. --require-backend makes
missing DB/API a failure; --require-ai makes missing Ollama/model a failure.
Flags can be combined. Toolchain/Docker/configuration failures always exit 1.
Exit 0 may contain warnings: inspect the summary. Invalid arguments exit 2.
Defaults: API localhost:5073, Ollama localhost:11434, model qwen3:8b.
EOF
            exit 0 ;;
        --require-backend) trasy_require_backend=1; shift ;;
        --require-ai) trasy_require_ai=1; shift ;;
        --dotnet|--api-url|--ollama-url|--model|--compose-file)
            [ "$#" -ge 2 ] || { trasy_fail 'Option requires a value. Run ./doctor.sh --help.'; exit 2; }
            case "$1" in
                --dotnet) TRASY_DOTNET=$2 ;;
                --api-url) trasy_api_url=$2 ;;
                --ollama-url) trasy_ollama_url=$2 ;;
                --model) trasy_model=$2 ;;
                --compose-file) trasy_compose_file=$2 ;;
            esac
            shift 2 ;;
        *) trasy_fail 'Unknown option. Run ./doctor.sh --help.'; exit 2 ;;
    esac
done

case "$trasy_api_url" in http://?*|https://?*) ;; *) trasy_fail '--api-url must be an HTTP(S) base URL.'; exit 2 ;; esac
case "$trasy_ollama_url" in http://?*|https://?*) ;; *) trasy_fail '--ollama-url must be an HTTP(S) base URL.'; exit 2 ;; esac
case "$trasy_model" in ''|*[!A-Za-z0-9_.:/@-]*) trasy_fail '--model contains unsupported characters.'; exit 2 ;; esac

trasy_check_dotnet || :
trasy_docker_ready=0
if trasy_check_docker; then trasy_docker_ready=1; fi
trasy_api_running=0
if [ "$trasy_docker_ready" = 1 ]; then
    if trasy_services=$(docker compose -f "$trasy_compose_file" ps --status running --services 2>/dev/null); then
        if printf '%s\n' "$trasy_services" | grep -qx db && docker compose -f "$trasy_compose_file" exec -T db pg_isready -U trasy -d trasy >/dev/null 2>&1; then
            trasy_ok 'Database: Compose db accepts connections'
        else
            trasy_optional_failure "$trasy_require_backend" 'Database: Compose db is stopped or not ready. Start the backend using the README instructions.'
        fi
        if printf '%s\n' "$trasy_services" | grep -qx api; then trasy_api_running=1; fi
    else
        trasy_fail 'Compose service status: command failed; database and container state are UNKNOWN.'
    fi
else
    trasy_optional_failure "$trasy_require_backend" 'Database: UNKNOWN; Docker/Compose prerequisites did not pass.'
fi

if ! command -v curl >/dev/null 2>&1; then
    trasy_fail 'HTTP checks: curl is required but was not found.'
else
    trasy_health=$(curl --silent --fail --connect-timeout 2 --max-time 5 --max-filesize 1048576 "${trasy_api_url%/}/health" 2>/dev/null) || trasy_health=''
    if [ "$(printf '%s' "$trasy_health" | tr -d '\r\n')" = Healthy ]; then
        trasy_ok 'API: /health returned Healthy'
    else
        trasy_optional_failure "$trasy_require_backend" 'API: /health is unavailable or did not return Healthy.'
    fi
    trasy_tags=$(curl --silent --fail --connect-timeout 2 --max-time 5 --max-filesize 1048576 "${trasy_ollama_url%/}/api/tags" 2>/dev/null) || trasy_tags=''
    if [ -z "$trasy_tags" ]; then
        trasy_optional_failure "$trasy_require_ai" 'Ollama: /api/tags is unavailable.'
    else
        trasy_model_status=0
        printf '%s\n' "$trasy_tags" | awk -v expected="$trasy_model" -f "$TRASY_ROOT/scripts/check-ollama-tags.awk" || trasy_model_status=$?
        case "$trasy_model_status" in
            0) trasy_ok "Ollama: model $trasy_model is available (host probe only)" ;;
            1) trasy_optional_failure "$trasy_require_ai" 'Ollama: expected model not found. Check the model name and download it using Ollama.' ;;
            *) trasy_optional_failure "$trasy_require_ai" 'Ollama: UNKNOWN; /api/tags did not return a recognized models array.' ;;
        esac
    fi
fi

trasy_routing=''
if [ "$trasy_api_running" = 1 ]; then
    # Only known class names are converted to constant labels. Raw logs and
    # configuration/environment values are never printed.
    if trasy_log_lines=$(docker compose -f "$trasy_compose_file" logs --no-color --tail 200 api 2>/dev/null); then
        trasy_routing=$(printf '%s\n' "$trasy_log_lines" | awk '
            /Route generator: OpenRouteServiceRouteGenerator[[:space:]]*$/ { mode="ORS" }
            /Route generator: SyntheticLoopRouteGenerator[[:space:]]*$/ { mode="DEMO" }
            END { print mode }')
    fi
    unset trasy_log_lines
fi
case "$trasy_routing" in
    ORS) trasy_ok 'Routing: ORS selected by the running Compose API; no external request was made' ;;
    DEMO) trasy_warn 'Routing: demo loops selected by the running Compose API; real roads are not used' ;;
    *) trasy_warn 'Routing: UNKNOWN; no routing selection found for a running Compose API' ;;
esac

printf '\nDiagnosis: %s failure(s), %s warning(s). No services or data were changed.\n' "$TRASY_FAILURES" "$TRASY_WARNINGS"
[ "$TRASY_FAILURES" -eq 0 ]
