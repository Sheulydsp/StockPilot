#!/usr/bin/env bash
# Run against an isolated, empty PostgreSQL instance, never the developer database.
set -euo pipefail
image=${1:?Pass a locally built StockPilot image}
network=$(docker network create "stockpilot-check-$$-$RANDOM")
db='' app=''
cleanup() {
  if [[ -n "$app" ]]; then docker rm -f "$app" >/dev/null; fi
  if [[ -n "$db" ]]; then docker rm -f "$db" >/dev/null; fi
  docker network rm "$network" >/dev/null
}
trap cleanup EXIT
password=$(openssl rand -hex 24)
db=$(docker run -d --network "$network" --network-alias db -e POSTGRES_PASSWORD="$password" -e POSTGRES_DB=ci postgres:17)
for _ in {1..45}; do
  if docker exec "$db" pg_isready -h 127.0.0.1 -U postgres -d ci >/dev/null; then break; fi
  sleep 1
done
docker exec "$db" pg_isready -h 127.0.0.1 -U postgres -d ci
app=$(docker run -d --network "$network" -p 127.0.0.1::8080 \
  -e "ConnectionStrings__StockPilotDb=Host=db;Database=ci;Username=postgres;Password=$password" "$image")
base="http://$(docker port "$app" 8080/tcp)"
for _ in {1..60}; do
  if curl -fs --max-time 3 "$base/health/ready" | grep -qx Healthy; then break; fi
  if [[ $(docker inspect -f '{{.State.Running}}' "$app") != true ]]; then break; fi
  sleep 1
done
if ! curl -fsS --max-time 10 "$base/health/ready" | grep -qx Healthy; then
  docker logs --tail 40 "$app" 2>&1 | sed "s/$password/[redacted]/g"
  exit 1
fi
curl -fsS "$base/health/live" | grep -qx Healthy
curl -fsS "$base/" | grep -q 'id="root"'
[[ $(curl -sS -o /dev/null -w '%{http_code}' "$base/api/auth/me") == 401 ]] || exit 1
echo 'StockPilot passed readiness, liveness, React and signed-out API checks.'
