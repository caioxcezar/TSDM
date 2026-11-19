#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
client=tsdm-r2-client
docker build -t "$client" - <shared/Dockerfile
if ! docker inspect "$client" >/dev/null 2>&1; then
  docker run -d --name "$client" --network tsdm-f01_default "$client" sleep infinity
fi
docker start "$client" >/dev/null
tar --exclude=target --exclude=bin --exclude=obj -cf - rust csharp | docker exec -i "$client" tar xf -
docker cp shared/cases "$client:/work/"
docker cp shared/pki/ca.crt "$client:/usr/local/share/ca-certificates/tsdm.crt"
docker exec "$client" update-ca-certificates
docker exec "$client" bash -ec '
  cargo build --manifest-path rust/Cargo.toml --locked --release
  dotnet restore csharp/driver-probe.csproj --locked-mode
  dotnet publish csharp/driver-probe.csproj --no-restore -c Release -o /work/c-bin
  dotnet publish csharp/ui -r linux-x64 -c Release --self-contained -o /work/ui-bin'
mkdir -p artifacts/csharp
docker cp "$client:/work/ui-bin/." artifacts/csharp/
