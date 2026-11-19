#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dc=tsdm-f01-dc
server=tsdm-r2-adsql
dc_ip=$(docker inspect "$dc" --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')
if ! docker inspect "$server" >/dev/null 2>&1; then
  docker exec tsdm-f01-sql2022-1 sh -c 'printf "MSSQL_SA_PASSWORD=%s\n" "$MSSQL_SA_PASSWORD"' |
    docker run --env-file /dev/stdin -d --name "$server" --network tsdm-f01_default --dns "$dc_ip" \
      --hostname sql2022.f01.test --network-alias sql2022.f01.test \
      -e ACCEPT_EULA=Y mcr.microsoft.com/mssql/server:2022-latest
fi
ip=$(docker inspect "$server" --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')
if ! docker exec "$dc" samba-tool dns query localhost f01.test sql2022 A -P | grep -Fq "$ip "; then
  docker exec "$dc" samba-tool dns add localhost f01.test sql2022 A "$ip" -P
fi
docker exec "$dc" samba-tool domain exportkeytab /tmp/r2-service.keytab --principal=sqlsvc
docker exec "$dc" samba-tool domain exportkeytab /tmp/r2-service.keytab --principal=MSSQLSvc/sql2022.f01.test:1433
docker exec "$dc" cat /tmp/r2-service.keytab | docker exec -i -u 0 "$server" sh -ec 'umask 077; cat >/var/opt/mssql/secrets/service.keytab; chown mssql /var/opt/mssql/secrets/service.keytab'
docker cp krb5.conf "$server:/etc/krb5.conf"
docker exec -u 0 "$server" chmod 644 /etc/krb5.conf
docker exec -u 0 "$server" sh -ec '/opt/mssql/bin/mssql-conf set network.disablesssd true; /opt/mssql/bin/mssql-conf set network.kerberoskeytabfile /var/opt/mssql/secrets/service.keytab; /opt/mssql/bin/mssql-conf set network.privilegedadaccount sqlsvc'
docker restart "$server"
