#!/usr/bin/env bash
# Generates certificates for the opt-in `tls` Compose services (F-21) under tls/pki (git-ignored):
#   trusted/    server certificate from the fixture CA, which trust-bundle.pem includes
#   untrusted/  server certificate from a second CA that no client trusts
# Each directory also holds the mssql.conf that loads its certificate. The keys are test-only and
# world-readable so the container's mssql user can read them through the read-only bind mount.
# Prints the SSL_CERT_FILE value for the test process.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p pki
cd pki

issue() { # <dir> <CA common name>
  local dir=$1
  mkdir -p "$dir"
  if [[ ! -s $dir/ca.crt ]]; then
    openssl req -x509 -newkey rsa:3072 -nodes -days 365 -subj "/CN=$2" -keyout "$dir/ca.key" -out "$dir/ca.crt" \
      -addext 'basicConstraints=critical,CA:TRUE' -addext 'keyUsage=critical,keyCertSign,cRLSign' 2>/dev/null
    rm -f "$dir/server.crt"
  fi
  if [[ ! -s $dir/server.crt ]] || ! openssl x509 -in "$dir/server.crt" -noout -checkend 86400 >/dev/null; then
    openssl req -new -newkey rsa:2048 -nodes -subj '/CN=localhost' -keyout "$dir/server.key" -out "$dir/server.csr" 2>/dev/null
    openssl x509 -req -in "$dir/server.csr" -CA "$dir/ca.crt" -CAkey "$dir/ca.key" -CAcreateserial -days 90 \
      -out "$dir/server.crt" 2>/dev/null -extfile <(printf '%s\n' 'basicConstraints=CA:FALSE' \
        'subjectAltName=DNS:localhost,IP:127.0.0.1' 'extendedKeyUsage=serverAuth' \
        'keyUsage=critical,digitalSignature,keyEncipherment')
    rm -f "$dir/server.csr"
  fi
  chmod 600 "$dir/ca.key"
  chmod 644 "$dir/ca.crt" "$dir/server.crt" "$dir/server.key"
  printf '%s\n' '[network]' 'tlscert = /fixture-tls/server.crt' 'tlskey = /fixture-tls/server.key' \
    'tlsprotocols = 1.2' 'forceencryption = 0' > "$dir/mssql.conf"
  chmod 644 "$dir/mssql.conf"
  chmod 755 "$dir"
}

issue trusted 'TSDM test fixture CA'
issue untrusted 'TSDM untrusted test CA'

system_bundle=""
for candidate in /etc/ssl/certs/ca-certificates.crt /etc/pki/tls/certs/ca-bundle.crt /etc/ssl/cert.pem; do
  if [[ -s $candidate ]]; then system_bundle=$candidate; break; fi
done
{ if [[ -n $system_bundle ]]; then cat "$system_bundle"; fi; cat trusted/ca.crt; } > trust-bundle.pem
echo "SSL_CERT_FILE=$PWD/trust-bundle.pem"
