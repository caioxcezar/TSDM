#!/usr/bin/env bash
set -eu
for year in 2017 2022 2025; do
 docker exec "tsdm-f01-sql$year-1" sh -ec 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; for p in /opt/mssql-tools*/bin/sqlcmd; do exec "$p" -S localhost -U sa -C -b -i /fixture/setup.sql; done'
done
