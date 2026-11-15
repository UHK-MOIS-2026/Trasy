#!/usr/bin/env sh
# Starts the whole Trasy backend (PostgreSQL/PostGIS + API) in Docker. Usage: ./start-backend.sh
set -u
cd "$(dirname "$0")"

fail() {
  printf '\nERROR: %s\n' "$1" >&2
  exit 1
}

if ! command -v docker >/dev/null 2>&1; then
  fail "Docker is not installed. Install Docker Desktop from https://www.docker.com/products/docker-desktop/ , start it once, then run this script again."
fi

if ! docker info >/dev/null 2>&1; then
  if [ "$(uname)" = "Darwin" ]; then
    echo "Starting Docker Desktop (this can take a minute)..."
    open -a Docker || fail "Could not start Docker Desktop. Start it manually and run this script again."
  else
    fail "Docker is installed but not running. Start Docker and run this script again."
  fi
  waited=0
  until docker info >/dev/null 2>&1; do
    [ "$waited" -ge 180 ] && fail "Docker did not start within 3 minutes. Start it manually and run this script again."
    sleep 3
    waited=$((waited + 3))
  done
fi

echo "Building and starting database + API (first run downloads images, ~2-5 minutes)..."
if ! docker compose -f compose.development.yaml up -d --build --wait; then
  echo
  echo "Last API log lines:"
  docker compose -f compose.development.yaml logs --tail 40 api
  fail "Backend did not start. Common causes: port 5073 or 5433 is already used by another program, or Docker has too little memory. See the log above."
fi

cat <<'EOF'

Backend is running.
  API:            http://localhost:5073
  Swagger (docs): http://localhost:5073/swagger
  Demo login:     demo@trasy.demo / Demo123!  (also anna@trasy.demo, petr@trasy.demo)
  Stop:           ./stop-backend.sh   (or: docker compose -f compose.development.yaml down)
  Logs:           docker compose -f compose.development.yaml logs -f api
EOF
