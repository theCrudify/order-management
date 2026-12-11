#!/usr/bin/env bash
# Runs the tests.
#   scripts/test.sh                unit, integration and web component tests
#   scripts/test.sh --concurrency  only the concurrency tests (scenarios A, B, C and the other races)
#   scripts/test.sh --web          only the web component tests (no database needed)
#   scripts/test.sh --e2e          browser tests against the running application
#   scripts/test.sh --all          everything, browser tests included
#   scripts/test.sh --coverage     unit, integration and web tests with a coverage report in ./coverage
# Integration and browser tests start PostgreSQL in Docker. To use a server you already have instead:
#   OMS_TEST_POSTGRES="Host=127.0.0.1;Port=5432;Username=postgres;Password=..." scripts/test.sh
# Browser tests need a browser. Either download Playwright's Chromium once after building:
#   pwsh tests/OrderManagement.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium
# or use the Chrome already installed:
#   E2E_BROWSER_CHANNEL=chrome scripts/test.sh --e2e
# HEADED=1 shows the browser window.
set -euo pipefail
cd "$(dirname "$0")/.."

run() {
  local project=$1
  shift
  dotnet test --project "tests/OrderManagement.$project" "$@"
}

without_browser() {
  for project in UnitTests IntegrationTests Web.Tests; do run "$project" "$@"; done
}

case "${1:-}" in
  --concurrency) run IntegrationTests -- --filter-trait "Category=Concurrency" ;;
  --web) run Web.Tests ;;
  --e2e) run E2ETests ;;
  --all)
    without_browser
    run E2ETests
    ;;
  --coverage)
    for project in UnitTests IntegrationTests; do
      run "$project" -- --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
    done
    run Web.Tests
    dotnet tool restore
    dotnet reportgenerator \
      "-reports:tests/*/bin/*/*/TestResults/coverage.cobertura.xml" \
      "-targetdir:coverage" \
      "-reporttypes:Html;TextSummary" \
      "-assemblyfilters:+OrderManagement.*;-OrderManagement.*Tests;-OrderManagement.Testing" \
      "-classfilters:-*.Migrations.*;-Program;-Microsoft.*;-System.*"
    cat coverage/Summary.txt
    ;;
  *) without_browser ;;
esac
