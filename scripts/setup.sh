#!/usr/bin/env bash
# Sets the project up from a fresh clone and starts it: database, schema, seed data and accounts.
#   scripts/setup.sh            do everything, then run the application on http://localhost:5080
#   scripts/setup.sh --no-run   do everything, but do not start the application
# Needs the .NET SDK and Docker. Without Docker, use a PostgreSQL server you already have (psql must be installed):
#   PGHOST=127.0.0.1 PGPORT=5432 PGUSER=postgres PGPASSWORD=... PGDATABASE=oms scripts/setup.sh
# The settings and the generated passwords are written to .env, which git ignores. Running the script again
# reuses that file and changes no existing data, so it is also the command that starts the application later.
set -euo pipefail
cd "$(dirname "$0")/.."

random() { od -An -tx1 -N"$1" /dev/urandom | tr -d ' \n'; }

if [ ! -f .env ]; then
  docker=1
  [ -n "${PGHOST:-}" ] && docker=0
  host=${PGHOST:-localhost} port=${PGPORT:-5432} user=${PGUSER:-postgres}
  password=${PGPASSWORD:-postgres} database=${PGDATABASE:-oms}
  cat > .env <<ENV
SETUP_DOCKER='$docker'
PGHOST='$host'
PGPORT='$port'
PGUSER='$user'
PGPASSWORD='$password'
PGDATABASE='$database'
ConnectionStrings__Default='Host=$host;Port=$port;Database=$database;Username=$user;Password=$password'
Auth__Jwt__SigningKey='$(random 48)'
Seed__SuperAdminPassword='$(random 12)'
Seed__DemoPassword='$(random 12)'
ENV
  echo "Wrote .env with new passwords."
fi
set -a
. ./.env
set +a

if [ "$SETUP_DOCKER" = 1 ]; then
  docker compose up -d --wait
  sql() { docker compose exec -T postgres psql -U "$PGUSER" -d "$PGDATABASE" -q -v ON_ERROR_STOP=1 < "$1"; }
else
  sql() { psql -q -v ON_ERROR_STOP=1 < "$1"; }
fi

dotnet tool restore
dotnet build
dotnet ef database update -p src/Database -s src/Api --no-build
sql database/seed.sql
dotnet run --project src/Api --no-build -- create-superadmin --email owner@example.com
dotnet run --project src/Api --no-build -- seed-demo-users
sql database/seed-demo.sql

cat <<DONE

Ready.
  UI       http://localhost:5080/app
  Lab      http://localhost:5080/app/lab#$Seed__DemoPassword
  Swagger  http://localhost:5080/swagger

  owner@example.com (SuperAdmin)                    $Seed__SuperAdminPassword
  admin1..3, warehouse1..2, customer1..5 @demo.local  $Seed__DemoPassword
DONE

[ "${1:-}" = "--no-run" ] || exec dotnet run --project src/Api --no-build
