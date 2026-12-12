# Sets the project up from a fresh clone and starts it: database, schema, seed data and accounts.
#   scripts/setup.ps1          do everything, then run the application on http://localhost:5080
#   scripts/setup.ps1 -NoRun   do everything, but do not start the application
# Needs the .NET SDK and PostgreSQL. The database is, in this order:
#   - the server named by PGHOST, PGPORT, PGUSER, PGPASSWORD and PGDATABASE, when PGHOST is set (needs psql):
#       $env:PGHOST = "127.0.0.1"; $env:PGPASSWORD = "..."
#   - PostgreSQL started with Docker, when Docker is installed
#   - the PostgreSQL server on localhost:5432, user postgres, password postgres (needs psql)
# The settings and the generated passwords are written to .env, which git ignores. Running the script again
# reuses that file and changes no existing data, so it is also the command that starts the application later.
param([switch]$NoRun)
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

function Random([int]$Bytes) {
    $buffer = New-Object byte[] $Bytes
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($buffer)
    -join ($buffer | ForEach-Object { $_.ToString("x2") })
}

function Check { if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE } }

function Or([string]$Value, [string]$Default) { if ($Value) { $Value } else { $Default } }

if (-not (Test-Path .env)) {
    $docker = if (-not $env:PGHOST -and (Get-Command docker -ErrorAction SilentlyContinue)) { 1 } else { 0 }
    $pgHost = Or $env:PGHOST "localhost"
    $port = Or $env:PGPORT "5432"
    $user = Or $env:PGUSER "postgres"
    $password = Or $env:PGPASSWORD "postgres"
    $database = Or $env:PGDATABASE "oms"
    @(
        "SETUP_DOCKER='$docker'"
        "PGHOST='$pgHost'"
        "PGPORT='$port'"
        "PGUSER='$user'"
        "PGPASSWORD='$password'"
        "PGDATABASE='$database'"
        "ConnectionStrings__Default='Host=$pgHost;Port=$port;Database=$database;Username=$user;Password=$password'"
        "Auth__Jwt__SigningKey='$(Random 48)'"
        "Seed__SuperAdminPassword='$(Random 12)'"
        "Seed__DemoPassword='$(Random 12)'"
    ) | Set-Content .env
    Write-Host "Wrote .env with new passwords."
}
foreach ($line in Get-Content .env) {
    $name, $value = $line -split "=", 2
    Set-Item "env:$name" $value.Trim("'")
}

function Sql([string]$File) {
    if ($env:SETUP_DOCKER -eq "1") {
        Get-Content $File -Raw | docker compose exec -T postgres psql -U $env:PGUSER -d $env:PGDATABASE -q -v ON_ERROR_STOP=1
    }
    else {
        psql -q -v ON_ERROR_STOP=1 -f $File
    }
    Check
}

if ($env:SETUP_DOCKER -eq "1") { docker compose up -d --wait; Check }
else {
    psql -d postgres -qc "select 1" | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Cannot reach PostgreSQL at $($env:PGHOST):$($env:PGPORT) as $($env:PGUSER). Delete .env, then set PGHOST, PGPORT, PGUSER and PGPASSWORD and run this again."
    }
}
dotnet tool restore; Check
dotnet build; Check
dotnet ef database update -p src/Database -s src/Api --no-build; Check
Sql "database/seed.sql"
dotnet run --project src/Api --no-build -- create-superadmin --email owner@example.com; Check
dotnet run --project src/Api --no-build -- seed-demo-users; Check
Sql "database/seed-demo.sql"

Write-Host @"

Ready.
  UI       http://localhost:5080/app
  Lab      http://localhost:5080/app/lab#$($env:Seed__DemoPassword)
  Swagger  http://localhost:5080/swagger

  owner@example.com (SuperAdmin)                    $($env:Seed__SuperAdminPassword)
  admin1..3, warehouse1..2, customer1..5 @demo.local  $($env:Seed__DemoPassword)
"@

if (-not $NoRun) { dotnet run --project src/Api --no-build }
