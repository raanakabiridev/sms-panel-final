#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

if [[ -f .env ]]; then
  set -a
  source .env
  set +a
fi

: "${SMS_SQL_PASSWORD:?Set SMS_SQL_PASSWORD}"
: "${SMS_RABBIT_PASSWORD:?Set SMS_RABBIT_PASSWORD}"
: "${SMS_SIGNING_KEY:?Set SMS_SIGNING_KEY}"
: "${SMS_ADMIN_PHONE:?Set SMS_ADMIN_PHONE}"
: "${SMS_DEVELOPMENT_OTP:?Set SMS_DEVELOPMENT_OTP}"

docker compose up --wait
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS="http://localhost:5080"
export Auth__SigningKey="$SMS_SIGNING_KEY"
export Auth__DevelopmentOtp="$SMS_DEVELOPMENT_OTP"
export Auth__KeyPath="$PWD/keys"
export Bootstrap__AdminPhone="$SMS_ADMIN_PHONE"
export Database__Migrate=true
export ConnectionStrings__Panel="Server=localhost,1433;Database=SmsPanel;User Id=sa;Password=$SMS_SQL_PASSWORD;TrustServerCertificate=True"
export ConnectionStrings__Redis="localhost:6379,abortConnect=false"
export Rabbit__Username="${SMS_RABBIT_USER:-sms_panel}"
export Rabbit__Password="$SMS_RABBIT_PASSWORD"

exec dotnet run --project src/SmsPanel.Api --no-launch-profile
