#!/usr/bin/env bash
# Desktop launcher bridge. The actual database client lives in the Ubuntu fixture.
set -euo pipefail
case "${1:-}" in
  R) probe=/work/rust/target/release/driver-probe ;;
  C) probe=/work/c-bin/driver-probe ;;
  *) exit 2 ;;
esac
{ docker exec tsdm-f01-sql2022-1 printenv MSSQL_SA_PASSWORD; cat; } |
  docker exec -i tsdm-r2-client "$probe" sql2022 -
