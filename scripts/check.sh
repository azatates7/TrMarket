#!/usr/bin/env bash
# Every check the pipeline runs, locally, before pushing. Stops at the first failure.
#   ./scripts/check.sh            # all
#   ./scripts/check.sh frontend   # only the Angular build
# Optional, once: run it before every push automatically:  git config core.hooksPath .githooks
set -euo pipefail
cd "$(dirname "$0")/.."
only="${1:-all}"

step() { printf '\n\033[1;34m== %s\033[0m\n' "$1"; }

step "Question mark spacing (comments and UI text)"
python3 scripts/question-spacing.py

step "Angular: build"
(cd frontend && npm ci --ignore-scripts --no-audit --no-fund && npm run build)

if [[ "$only" != "frontend" ]]; then
  step "Backend: dotnet test (includes the missing-migration check)"
  dotnet test tests/TrMarket.Tests/TrMarket.Tests.csproj -c Release
fi

printf '\n\033[1;32mAll checks passed.\033[0m\n'
