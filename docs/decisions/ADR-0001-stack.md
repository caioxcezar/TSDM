# ADR-0001 · Linux desktop and SQL driver stack

**Decision — rejected as tested.** Rust and egui remain candidates. The tested
tiberius-ng adapter misses required cancellation and batch telemetry. The highlighted
TextEdit also missed the editor latency budget on this workstation. Keep F-01 open.
Evaluate ODBC behind the same interface before committing F-04 through F-06. A driver
change alone leaves the editor performance issue open.

TSDM needs a dockable Linux shell, a query editor that remains responsive on large scripts,
and faithful SQL Server session semantics from 2017 onward. The relevant contracts are
[SH-006](../shell/SH-006-docking-windows.md), [QE-002](../query-editor/QE-002-editing-coloring.md),
[QE-003](../query-editor/QE-003-execute.md) and [RS-001](../results/RS-001-grid.md).

## Options

**Rust + egui + tiberius-ng.** Direct TDS access makes a compact driver possible and the UI
can consume results on a bounded channel. Rapid streaming, plan retrieval and dock layout
provided working foundations. Attention acknowledgement and discarded tokens prevent adoption
of version 0.13.1 as tested.

**Rust + egui + ODBC Driver 18.** Implement the same event contract with odbc-api. Check
SQLCancel, SQLMoreResults, diagnostic records, SQLRowCount, wide columns and GSSAPI against
the existing fixture. Driver installation and packaging become explicit prerequisites.

**C# + Avalonia + Microsoft.Data.SqlClient.** This is the fallback if neither Rust driver
meets session semantics, or if the Linux editor cannot meet latency and input-method gates
within the estimated implementation budget. Repeat native docking, clipboard and accessibility
checks before switching.

**Tauri.** A web editor could supply mature editing primitives. It adds a renderer boundary
for the grid and native integrations. The million-row scrolling result here measures egui only.

**Qt.** Native text, docking and platform integration are attractive for this shell.
A Rust binding or C++ component changes the build, packaging and maintenance work. No Qt
prototype was part of this comparison.

## Results

Release build on Linux x86_64, rustc 1.97.1. Methods are in the [runbook](../../spikes/f01/README.md).
Timing uses wall time. UNTESTED includes implemented interactions awaiting an end-to-end check.

| ID | Status | Observation and method |
| --- | --- | --- |
| D1 | PASS | SQL login and version query succeeded on 2017, 2022 and 2025. Run measure.sh on all three ports. |
| D2 | FAIL | Across 18 TLS attempts, optional and mandatory returned FALSE and TRUE for encrypt_option with trust enabled. Both surfaced a typed certificate error with trust disabled. Strict returned TLS EOF even on 2022 and 2025 with trust enabled. Valid-chain Strict remains open. |
| D3 | PASS | 1,000,000 × 20, first row under 1 ms, 212,749 rows/s. VmRSS was 12,748 KiB at every 100k-row boundary. Run measure.sh D3. |
| D4 | FAIL | After 500 ms of WAITFOR, cancel_query returned a missing DONE_ATTN protocol error. A bounded reuse attempt also returned a protocol error. Run driver-probe 15422 cancel. |
| D5 | FAIL | PRINT and severity 10 produced no message events. The procedure error carried text, severity 16, state 3, line 1 and procedure #bad. Run measure.sh D5. |
| D6 | FAIL | Both SELECT schemas and rows arrived in order. INSERT and UPDATE counts were absent from the public query stream. Run measure.sh D6. |
| D7 | PASS | The 2025 SELECT returned 32 values per row, including an all-NULL row. Decimal retained 38 digits. Variant int became 42, JSON/vector arrived as text, hierarchyid, geography and geometry as binary. Debug rendering exposes temporal internals and byte arrays. Run measure.sh D7. |
| D8 | PASS | USE TsdmSpike followed by SELECT returned SPID, TsdmSpike and engine version together. Run measure.sh D8. |
| D9 | PASS | One-second deadline returned Elapsed. Stopping the disposable 2017 container during WAITFOR returned SQL error 596, severity 21; process exited. Run both D9 commands in the runbook. |
| D10 | UNTESTED | Compiled GSSAPI and acquired an isolated Samba-domain ticket. SQL integrated login remains unverified. See Kerberos experiment below. |
| D11 | SKIPPED | Four Entra settings absent. The loopback unittest exercised S256, state rejection, redirect URI binding and mock exchange. |
| D12 | PASS | Both separate-batch SHOWPLAN_XML and STATISTICS XML produced ShowPlanXML text. Actual plan contained runtime counters. Run measure.sh. |
| U1 | UNTESTED | SH-002 supplies the eight query-context menus. Mouse controls and Alt navigation are present. Native traversal through nested menus awaits verification. |
| U2 | PASS | The captured shell shows Execute and disabled Stop at idle. Source binds Stop to an active receiver and attaches tooltips to both controls. |
| U3 | UNTESTED | egui_dock initially splits three panes and serializes DockState in eframe storage. Drag, split and persistence across a normal close await joint verification. |
| U4 | PASS | Documented limitation: egui_dock floats tabs within the native viewport. Independent X11/Wayland tool windows require eframe child viewports and ownership transfer. |
| U5 | PASS | Properties can collapse into an edge control with hover content. Allow 3–5 engineering days for an interactive slide-out, focus retention, pinning and restoring the original dock location. |
| U6 | UNTESTED | Captures show real database names. Tables and columns load on worker threads with refresh and stop controls. Nested refresh and cancellation during slow metadata requests need interaction testing. |
| U7 | PASS | Captured both themes on the desktop GPU. Theme controls are available at runtime. See the two images below. |
| U8 | UNTESTED | Ctrl+K sets a status hint; Ctrl+C comments the first line. Native two-key sequence awaits verification. |
| G1 | PASS | Automatic scrolling during the 1,000,000 × 20 stream at exactly 1920×1080 gave 5.69 ms p95 over 3,903 update intervals. TSDM_SCROLL=1, X11 via XWayland, Vulkan. UI retains row strings. |
| G2 | UNTESTED | Row numbers visible, italic NULL and header drag handles implemented. Resize and NULL presentation together await verification. |
| G3 | UNTESTED | Cell, range, row, column, select-all and TSV copy paths exist. Native clipboard round trips on both backends remain open. |
| G4 | UNTESTED | Each metadata event creates a stacked table. Drag the divider after running the D6 batch in the UI. Divider interaction awaits verification. |
| E1 | PASS | Custom layouter colors identifiers, keywords, numbers, comments and quoted strings. The screenshots show the SELECT/FROM and numeric styles. |
| E2 | FAIL | Release CPU input-to-layout p95 was 19.17 ms at 10k lines and 209.21 ms at 100k over 20 measured insertions each. This excludes presentation latency. Run typing_cost. |
| E3 | UNTESTED | TextEdit handles selection and history; the prototype paints line numbers and current line. Multiline undo/redo and wrapped-line geometry need interaction testing. |
| E4 | UNTESTED | Ctrl+Space opens four suggestions at the caret, arrows and Enter are consumed before TextEdit. Focus and insertion await native verification. |
| E5 | UNTESTED | No verified native preedit/commit or dead-key sequences on either display backend. See the runbook for both cases. |
| E6 | PASS | Feasibility estimate: store anchor/head per caret, translate visual columns to character offsets, apply edits in reverse offset order as one undo transaction. Budget 1–2 weeks after virtualized editing. |
| P1 | PASS | The app produced framebuffers on the Wayland desktop and with WAYLAND_DISPLAY unset through XWayland. Standalone Xorg remains untested. Xvfb/default EGL panicked during startup. |
| P2 | UNTESTED | Rendered at UI zoom 1, 1.5 and 2 and inspected the captures. Physical monitor scale, pointer mapping and native fractional-scale changes remain unverified. |
| P3 | BLOCKED | AccessKit enabled. Orca executable absent. Button and tree announcements remain unverified. |
| P4 | FAIL | Release UI 24,411,760 bytes and CLI 2,107,160 bytes. Main to app creation took 179 ms. ldd listed libssl.so.4, libcrypto.so.4 and libgssapi_krb5.so.2. Clean ubuntu:24.04 loader failed on libssl.so.4. |

[Light capture](adr-0001/light.png) · [Dark capture](adr-0001/dark.png)

## Editor options

| Option | Evidence and trade-off |
| --- | --- |
| TextEdit + T-SQL layouter | Selected for the prototype. Existing selection, undo and IME paths keep the first experiment small. Whole-document relayout exceeded 16 ms. |
| Existing egui editor crates | Evaluate egui_code_editor for completion and line decorations. Benchmark its actual editing path before assuming a performance improvement. |
| Custom rope-backed widget | A rope plus incremental lexing and visible-line layout can bound work per edit. Requires selection, IME, undo, caret geometry, accessibility and clipboard work. Budget 3–5 weeks for a second spike. |

## Driver contract and risks

The [implemented trait](../../spikes/f01/driver-probe/src/lib.rs) exposes async connect,
batch with a fallible streaming callback, cancel and consuming close. Events carry column
names, nullable display cells, structured messages and counts. Version 0.13.1 exposes
metadata and rows through QueryItem. The last two event variants are requirements for
the next adapter. F-04 should take a typed connection profile. F-06 needs a cancellation
handle usable by another task and a session-health result after timeout.

1. **Kerberos.** No user endpoint or ticket was present. A disposable Samba AD DC on the
   Compose network initially failed provisioning with NT_STATUS_ACCESS_DENIED. Retrying with
   acl_xattr:security_acl_name=user.NTACL worked. The MIT KDC exited until Samba's generated
   krb5.conf was installed. Created sqlsvc and probe, registered MSSQLSvc SPNs, exported
   keytabs, configured network.kerberoskeytabfile and network.privilegedadaccount, restarted
   the SQL fixture and obtained a probe ticket in a separate cache. CREATE LOGIN returned 15401 and the integrated connection returned 18452 (untrusted domain). Validate a fully joined
   Linux SQL Server, including service principal, realm mapping and certificate trust.
2. **Driver maintenance and coverage.** A single-maintainer dependency owns protocol details.
   Compare ODBC on D2, D4–D7 and D10 before depending on upstream fixes. Never silently
   downgrade Strict or continue using a session after failed Attention recovery.
3. **Editor latency.** Incrementally relex changed lines, keep layout proportional to the
   viewport, then rerun E2 and native IME tests. If both driver options or the editor
   still fail must-pass tests, evaluate C# + Avalonia + Microsoft.Data.SqlClient.
4. **Docking and distribution.** Test persisted tool identity, native floating and auto-hide
   focus. Build on the oldest supported distribution and exercise the packaged binaries
   in a clean image with a display backend.

## Backlog consequences

F-10 compares the ODBC adapter on failed protocol gates. F-11 provisions a reproducible
Kerberos environment. F-12 benchmarks a virtualized editor and Linux IME. F-13 implements
auto-hide and native floating. F-14 covers Entra public-client registration. F-15 verifies
distribution packaging and native desktop integrations. See [backlog](../backlog.md).
