#!/usr/bin/env bash
# Runs the tests.
#   scripts/test.sh                all tests
#   scripts/test.sh --concurrency  only the concurrency tests (scenarios A, B, C and the other races)
#   scripts/test.sh --coverage     all tests with a coverage report in ./coverage
# Integration tests start PostgreSQL in Docker. To use a server you already have instead:
#   OMS_TEST_POSTGRES="Host=127.0.0.1;Port=5432;Username=postgres;Password=..." scripts/test.sh
set -euo pipefail
cd "$(dirname "$0")/.."

case "${1:-}" in
  --concurrency)
    dotnet test --project tests/OrderManagement.IntegrationTests -- --filter-trait "Category=Concurrency"
    ;;
  --coverage)
    dotnet test -- --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
    dotnet tool restore
    dotnet reportgenerator \
      "-reports:tests/*/bin/*/*/TestResults/coverage.cobertura.xml" \
      "-targetdir:coverage" \
      "-reporttypes:Html;TextSummary" \
      "-assemblyfilters:+OrderManagement.*;-OrderManagement.*Tests;-OrderManagement.Testing" \
      "-classfilters:-*.Migrations.*;-Program;-Microsoft.*;-System.*"
    cat coverage/Summary.txt
    ;;
  *)
    dotnet test
    ;;
esac
