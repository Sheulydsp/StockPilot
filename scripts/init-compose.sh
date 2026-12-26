#!/usr/bin/env bash
# Create local-only credentials once. Never overwrite an existing configuration.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -e .env || -L .env ]]; then
  echo 'Keeping the existing .env file. Run docker compose config --quiet to validate it.'
  exit 0
fi
umask 077
set -C
db_password=$(openssl rand -hex 24)
admin_password="Sp9$(openssl rand -hex 16)"
{
  printf 'STOCKPILOT_DB_PASSWORD=%s\n' "$db_password"
  printf 'STOCKPILOT_ADMIN_EMAIL=admin@stockpilot.test\n'
  printf 'STOCKPILOT_ADMIN_PASSWORD=%s\n' "$admin_password"
} > .env
echo 'Local credentials saved in .env. Keep this file private and retain it with the database volume.'
