#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
umask 077
mkdir -p pki
if [[ ! -s pki/ca.crt ]]; then
  openssl req -x509 -newkey rsa:3072 -nodes -days 365 -subj '/CN=TSDM spike CA' -keyout pki/ca.key -out pki/ca.crt -addext 'basicConstraints=critical,CA:TRUE' -addext 'keyUsage=critical,keyCertSign,cRLSign'
fi
for name in sql2017 sql2022 sql2025; do
  container="tsdm-f01-$name-1"
  hostname=$(docker inspect "$container" --format '{{.Config.Hostname}}')
  if ! openssl x509 -in "pki/$name.crt" -noout -checkhost "$hostname" 2>/dev/null | grep -q "does match"; then
    openssl req -new -newkey rsa:2048 -nodes -subj "/CN=$name" -keyout "pki/$name.key" -out "pki/$name.csr"
    openssl x509 -req -in "pki/$name.csr" -CA pki/ca.crt -CAkey pki/ca.key -CAcreateserial -days 180 -out "pki/$name.crt" -extfile <(printf 'subjectAltName=DNS:%s,DNS:%s.tsdm.test,DNS:%s\nextendedKeyUsage=serverAuth\nkeyUsage=digitalSignature,keyEncipherment\n' "$name" "$name" "$hostname")
  fi
  container="tsdm-f01-$name-1"
  docker cp pki/ca.crt "$container:/usr/local/share/ca-certificates/tsdm.crt"
  docker exec -u 0 "$container" update-ca-certificates
  docker cp "pki/$name.crt" "$container:/var/opt/mssql/server.crt"
  docker cp "pki/$name.key" "$container:/var/opt/mssql/server.key"
  docker exec -u 0 "$container" sh -ec '
    cd /var/opt/mssql
    chown "$(stat -c %u:%g data)" server.key server.crt
    chmod 600 server.key
    /opt/mssql/bin/mssql-conf set network.tlscert /var/opt/mssql/server.crt
    /opt/mssql/bin/mssql-conf set network.tlskey /var/opt/mssql/server.key'
  docker restart "$container"
done
