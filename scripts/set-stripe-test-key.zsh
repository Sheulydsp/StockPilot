#!/bin/zsh
emulate -L zsh
set -eu
cd "${0:A:h}/.."
read -rs 'key?Paste your Stripe test secret key (hidden), then press Return: '
print
if [[ ! "$key" =~ '^sk_test_[a-zA-Z0-9]+$' ]]; then
  print -u2 'Expected a test secret key starting with sk_test_. Nothing was saved.'
  exit 1
fi
printf '{"Stripe:SecretKey":"%s"}' "$key" | dotnet user-secrets set --project backend/StockPilot.Api
unset key
