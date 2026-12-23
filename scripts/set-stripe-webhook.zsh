#!/bin/zsh
emulate -L zsh
set -eu
cd "${0:A:h}/.."
read -rs 'secret?Paste the Stripe CLI signing secret (hidden), then press Return: '
print
if [[ ! "$secret" =~ '^whsec_[a-zA-Z0-9]+$' ]]; then
  print -u2 'Expected a webhook signing secret starting with whsec_. Nothing was saved.'
  exit 1
fi
printf '{"Stripe:WebhookSecret":"%s"}' "$secret" | dotnet user-secrets set --project backend/StockPilot.Api
unset secret
