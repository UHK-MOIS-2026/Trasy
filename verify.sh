#!/usr/bin/env sh
# Build and test the complete project without regenerating its API contract.
set -u
TRASY_ROOT=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd) || exit 1
cd "$TRASY_ROOT" || exit 1
. "$TRASY_ROOT/scripts/check-common.sh"
TRASY_DOTNET=dotnet

while [ "$#" -gt 0 ]; do
    case "$1" in
        --help|-h)
            cat <<'EOF'
Usage: ./verify.sh [--dotnet PATH]

Checks .NET 10 SDK/runtimes and Docker, builds Trasy.sln (Debug), then runs
the full test project, including the OpenAPI freshness check. Existing API,
database containers and Ollama need not be running; tests use Testcontainers.
This command never regenerates docs/openapi.json. UPDATE_OPENAPI=1 is rejected.
--dotnet PATH  Select a dotnet executable when PATH points to another installation.
EOF
            exit 0 ;;
        --dotnet)
            [ "$#" -ge 2 ] || { trasy_fail '--dotnet requires an executable path.'; exit 2; }
            TRASY_DOTNET=$2; shift 2 ;;
        *) trasy_fail 'Unknown option. Run ./verify.sh --help.'; exit 2 ;;
    esac
done

if [ "${UPDATE_OPENAPI:-}" = 1 ]; then
    trasy_fail 'UPDATE_OPENAPI=1 would rewrite the contract. Unset it before verification; regenerate the contract separately.'
    exit 1
fi
trasy_check_dotnet || exit 1
trasy_check_docker || exit 1

printf '\nBuilding solution (Debug)...\n'
if ! "$TRASY_DOTNET" build Trasy.sln --configuration Debug --nologo --disable-build-servers -p:UseSharedCompilation=false; then
    trasy_fail 'Solution build failed; tests were not run.'
    exit 1
fi
printf '\nRunning all tests, including the OpenAPI freshness check...\n'
if ! "$TRASY_DOTNET" test tests/Trasy.Tests/Trasy.Tests.csproj --configuration Debug --no-build --no-restore --nologo; then
    trasy_fail 'Tests failed. Resolve the reported failure before treating this change as verified.'
    exit 1
fi
trasy_ok 'Verification complete: solution build and all tests passed.'
