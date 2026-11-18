#!/usr/bin/env bash
set -euo pipefail
dc=tsdm-f01-dc
if ! docker inspect "$dc" >/dev/null 2>&1; then
  docker run -d --name "$dc" --network tsdm-f01_default --hostname dc1.f01.test \
    --entrypoint sh quay.io/samba.org/samba-ad-server:latest -ec '
      samba-tool domain provision --realm=F01.TEST --domain=F01 --server-role=dc --option=acl_xattr:security_acl_name=user.NTACL >/var/tmp/provision.log 2>&1
      cp /var/lib/samba/private/krb5.conf /etc/krb5.conf
      exec samba -i --no-process-group'
fi
docker start "$dc" >/dev/null
for i in {1..60}; do docker exec "$dc" samba-tool domain info 127.0.0.1 >/dev/null 2>&1 && break; sleep 1; done
for principal in sqlsvc probe; do
  if ! docker exec "$dc" samba-tool user show "$principal" >/dev/null 2>&1; then
    docker exec "$dc" samba-tool user create "$principal" --random-password
  fi
done
if ! docker exec "$dc" samba-tool spn list sqlsvc | grep -Fq MSSQLSvc/sql2022.f01.test:1433; then
  docker exec "$dc" samba-tool spn add MSSQLSvc/sql2022.f01.test:1433 sqlsvc
fi
