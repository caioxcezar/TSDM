#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
python3 shared/editor-corpus.py
export TSDM_EDITOR_CORPUS="$PWD/artifacts/editor"
mkdir -p measurements
cargo run --release --locked --manifest-path rust/editor-baseline/Cargo.toml >measurements/R-baseline-E2.log
CARGO_TARGET_DIR="$PWD/../f01/target" cargo test --release --locked --manifest-path rust/ui/Cargo.toml typing_cost -- --nocapture >measurements/R-E2.log
env -u WAYLAND_DISPLAY TSDM_E2=1 xvfb-run -a artifacts/csharp/TSDM >measurements/C-E2.log
