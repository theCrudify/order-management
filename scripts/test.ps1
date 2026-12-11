# Runs the tests.
#   scripts/test.ps1                unit, integration and web component tests
#   scripts/test.ps1 -Concurrency   only the concurrency tests (scenarios A, B, C and the other races)
#   scripts/test.ps1 -Web           only the web component tests (no database needed)
#   scripts/test.ps1 -E2E           browser tests against the running application
#   scripts/test.ps1 -All           everything, browser tests included
#   scripts/test.ps1 -Coverage      unit, integration and web tests with a coverage report in ./coverage
# Integration and browser tests start PostgreSQL in Docker. To use a server you already have instead:
#   $env:OMS_TEST_POSTGRES = "Host=127.0.0.1;Port=5432;Username=postgres;Password=..."
# Browser tests need a browser. Either download Playwright's Chromium once after building:
#   pwsh tests/OrderManagement.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium
# or use the Chrome already installed: $env:E2E_BROWSER_CHANNEL = "chrome"
# $env:HEADED = "1" shows the browser window.
param([switch]$Concurrency, [switch]$Web, [switch]$E2E, [switch]$All, [switch]$Coverage)
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

function Run([string]$Project, [string[]]$Extra = @()) {
    dotnet test --project "tests/OrderManagement.$Project" @Extra
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function WithoutBrowser([string[]]$Extra = @()) {
    foreach ($project in "UnitTests", "IntegrationTests", "Web.Tests") { Run $project $Extra }
}

if ($Concurrency) { Run "IntegrationTests" @("--", "--filter-trait", "Category=Concurrency") }
elseif ($Web) { Run "Web.Tests" }
elseif ($E2E) { Run "E2ETests" }
elseif ($All) { WithoutBrowser; Run "E2ETests" }
elseif ($Coverage) {
    foreach ($project in "UnitTests", "IntegrationTests") {
        Run $project @("--", "--coverage", "--coverage-output-format", "cobertura", "--coverage-output", "coverage.cobertura.xml")
    }
    Run "Web.Tests"
    dotnet tool restore
    dotnet reportgenerator `
        "-reports:tests/*/bin/*/*/TestResults/coverage.cobertura.xml" `
        "-targetdir:coverage" `
        "-reporttypes:Html;TextSummary" `
        "-assemblyfilters:+OrderManagement.*;-OrderManagement.*Tests;-OrderManagement.Testing" `
        "-classfilters:-*.Migrations.*;-Program;-Microsoft.*;-System.*"
    Get-Content coverage/Summary.txt
}
else { WithoutBrowser }
exit $LASTEXITCODE
