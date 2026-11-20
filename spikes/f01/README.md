# F-01 stack probes

Run these commands from this directory. The fixture scripts use the Compose project name
`tsdm-f01` and its default container names. Each database port binds to loopback. The 2022
service enables Agent. Supply a dedicated SA password through the environment.

```sh
export MSSQL_SA_PASSWORD="$(openssl rand -base64 30)Aa1!"
docker compose up -d
# After all three engines report readiness in docker compose logs
./load.sh
cargo build --locked --release
./measure.sh
cargo test --locked --release -- --nocapture
python -m unittest test_entra
```

The CLI accepts PORT and one SQL batch, or the special arguments `plan` and `cancel`.
The D1–D9 and D12 commands are in measure.sh. Read individual exit codes. The matrix
deliberately includes rejected TLS handshakes. D3 samples Linux VmRSS every 100,000 rows,
times the first delivered row, and divides the total by elapsed wall time. For D9 loss,
start the following from the same shell and restart the dedicated fixture afterwards.

```sh
export TSDM_TRUST=1
target/release/driver-probe 15417 "WAITFOR DELAY '00:01:00'" &
probe=$!
sleep 1
docker compose stop -t 1 sql2017
wait "$probe"
docker compose start sql2017
```

D10 uses `klist -s && TSDM_KRB_SERVER=host,port target/release/driver-probe` with a trusted
SQL certificate, an MSSQLSvc SPN and a login for the principal. D11 uses `python entra.py`
with TSDM_ENTRA_SERVER (hostname), DATABASE, TENANT and CLIENT_ID (all with the TSDM_ENTRA_
prefix). Register a public client with an HTTP loopback redirect. The mock exercises an
invalid state, the real callback socket and the token exchange challenge/verifier binding.

## Strict TLS fixtures

The opt-in `tls` profile runs three engines with certificates for `localhost` and `127.0.0.1`.
Ports 15432 (2022) and 15435 (2025) use a certificate from the fixture CA. Port 15436 (2025)
uses a certificate from a second CA that the client never trusts. `tls/certs.sh` writes the keys
to the git-ignored `tls/pki` directory and prints a CA bundle with the system roots plus the
fixture CA.

```sh
export SSL_CERT_FILE="$(tls/certs.sh | sed -n 's/^SSL_CERT_FILE=//p')"
docker compose --profile tls up -d sql2022-tls sql2025-tls sql2025-untrusted
# From the repository root, once the engines accept logins
TSDM_STRICT_TLS_FIXTURE=1 dotnet test tests/Tsdm.IntegrationTests
```

SQL Server 2022 on Linux refuses Strict (TDS 8) connections with error 17821, so
`StrictTlsTests` pins that refusal instead of testing 2022 Strict validation (ADR-0001, F-21).

## Desktop

```sh
export TSDM_TRUST=1 WGPU_BACKEND=vulkan
TSDM_RUN=1 target/release/ui-probe
printf 'SELECT * FROM TsdmSpike.dbo.Mixed\n' > /tmp/f01-grid.sql
env -u WAYLAND_DISPLAY WINIT_X11_SCALE_FACTOR=1 TSDM_SCROLL=1 TSDM_RUN=1 target/release/ui-probe /tmp/f01-grid.sql
```

G1 advances the scroll offset with incoming rows and reports the interval between updates,
physical viewport size and sample count. Confirm 1920×1080 in stdout. Each window owns a
bounded delivery channel. The UI retains rendered strings for every row so peak UI memory
can substantially exceed the streaming driver's RSS.

| IDs | Interaction or measurement |
| --- | --- |
| U1–U2 | With a query open, traverse menus by mouse, then Alt, right and down. Inspect toolbar tooltips and the Stop button before and during a query. |
| U3–U5 | Drag a tab onto each docking target, float it, close the app normally, and reopen it. Toggle Window → Edge Properties, hover the edge, then restore the tab. Try dragging outside the native window. |
| U6–U8 | Expand TsdmSpike → dbo.Mixed → columns, refresh from the context menu and stop loading. Switch themes, then press Ctrl+K followed by Ctrl+C and check the hint and document. |
| G2–G4 | Execute two SELECT statements including NULLs. Resize a column and the horizontal divider. Select individual cells, shift ranges, rows, headers and Ctrl+A. Copy and paste into a plain-text editor on each display backend. |
| E1–E4 | Open a SQL file as the UI's first argument. Exercise keywords, quotes, comments and numbers, undo/redo, line highlight and numbering. Ctrl+Space opens completions, arrows navigate and Enter inserts. The release typing_cost test injects 20 measured text edits at each script size. |
| E5–E6 | With a native input method active, test composition, candidate commit, cancellation and a dead acute followed by a. Inspect whether the widget can represent a second caret and rectangular selection. |
| P1–P3 | Start with DISPLAY unset for Wayland and WAYLAND_DISPLAY unset for X11. Run with TSDM_ZOOM set to 1, 1.5 and 2. For device-scale verification also change compositor scale and inspect text and pointer targets. Enable Orca and focus Execute and a database node. |
| P4 | Run stat and ldd on both release executables. The UI logs milliseconds from main to eframe creation. Mount the release directory read-only in ubuntu:24.04 and run /probe/ui-probe. |

Capture the app framebuffer with TSDM_RUN=1, TSDM_THEME=light or dark and
TSDM_CAPTURE=/tmp/light.ppm or /tmp/dark.ppm. Convert with ImageMagick.
The host used Vulkan on the desktop GPU. Xvfb with the default EGL backend panicked
during initialization on this host. Stop the fixtures with `docker compose stop`.
