# Runs the tests.
#   scripts/test.ps1                all tests
#   scripts/test.ps1 -Concurrency   only the concurrency tests (scenarios A, B, C and the other races)
#   scripts/test.ps1 -Coverage      all tests with a coverage report in ./coverage
# Integration tests start PostgreSQL in Docker. To use a server you already have instead:
#   $env:OMS_TEST_POSTGRES = "Host=127.0.0.1;Port=5432;Username=postgres;Password=..."
param([switch]$Concurrency, [switch]$Coverage)
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

if ($Concurrency) {
    dotnet test --project tests/OrderManagement.IntegrationTests -- --filter-trait "Category=Concurrency"
}
elseif ($Coverage) {
    dotnet test -- --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet tool restore
    dotnet reportgenerator `
        "-reports:tests/*/bin/*/*/TestResults/coverage.cobertura.xml" `
        "-targetdir:coverage" `
        "-reporttypes:Html;TextSummary" `
        "-assemblyfilters:+OrderManagement.*;-OrderManagement.*Tests;-OrderManagement.Testing" `
        "-classfilters:-*.Migrations.*;-Program;-Microsoft.*;-System.*"
    Get-Content coverage/Summary.txt
}
else {
    dotnet test
}
exit $LASTEXITCODE
