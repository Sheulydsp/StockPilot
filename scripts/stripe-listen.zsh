#!/bin/zsh
emulate -L zsh
set -euo pipefail
cd "${0:A:h}/.."
command -v stripe >/dev/null || { print -u2 'Install the Stripe CLI first.'; exit 1; }
project=backend/StockPilot.Api
events=checkout.session.completed,checkout.session.expired
endpoint=http://localhost:5080/api/payments/webhook
key=$(dotnet user-secrets list --project "$project" | sed -n 's/^Stripe:SecretKey = //p')
[[ "$key" =~ '^sk_test_[a-zA-Z0-9]+$' ]] || { print -u2 'Run zsh scripts/set-stripe-test-key.zsh first.'; exit 1; }
secret=$(STRIPE_API_KEY="$key" stripe listen --events "$events" --print-secret 2>/dev/null | sed -n 's/^\(whsec_[a-zA-Z0-9]*\)$/\1/p') || { print -u2 'Cannot authenticate Stripe test listener.'; exit 1; }
[[ "$secret" =~ '^whsec_[a-zA-Z0-9]+$' ]] || { print -u2 'Could not obtain the listener signing secret.'; exit 1; }
saved=$(dotnet user-secrets list --project "$project" | sed -n 's/^Stripe:WebhookSecret = //p')
if [[ "$saved" != "$secret" ]]; then
  printf '{"Stripe:WebhookSecret":"%s"}' "$secret" | dotnet user-secrets set --project "$project"
fi
unset secret saved
print "Forwarding Stripe test checkout events to $endpoint. Press Control-C to stop."
STRIPE_API_KEY="$key" stripe listen --events "$events" --forward-to "$endpoint" 2>&1 | while IFS= read -r line; do
  if [[ "$line" == *whsec_* ]]; then
    print 'Stripe listener ready.'
  elif [[ "$line" != *sk_* && "$line" != *rk_* ]]; then
    print -r -- "$line"
  fi
done
