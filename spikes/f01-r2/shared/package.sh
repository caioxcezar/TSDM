#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
docker build -t tsdm-r2-jammy - <shared/Dockerfile.jammy
builder=$(docker create tsdm-r2-jammy sleep infinity)
trap 'docker rm -f "$builder" >/dev/null' EXIT
docker start "$builder" >/dev/null
tar --exclude=target --exclude=obj --exclude=bin -cf - rust csharp | docker exec -i "$builder" tar xf -
docker exec "$builder" bash -ec '
 cargo build --release --locked --manifest-path rust/Cargo.toml
 cargo build --release --locked --manifest-path rust/ui/Cargo.toml
 dotnet publish csharp/driver-probe.csproj -c Release -r linux-x64 --self-contained -o /work/pkg/csharp
 dotnet publish csharp/ui -c Release -r linux-x64 --self-contained -o /work/pkg/csharp
 mkdir -p pkg/rust
 cp rust/target/release/driver-probe rust/ui/target/release/tsdm-rust-ui pkg/rust/'
mkdir -p artifacts/jammy
docker cp "$builder:/work/pkg/." artifacts/jammy/
docker exec "$builder" dotnet publish csharp/ui -c Release -r linux-x64 -p:PublishAot=true -o /work/aot
