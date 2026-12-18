# ADR-0001 · Linux desktop and SQL driver stack

**Status: Accepted (with conditions)** · 19 November 2026

TSDM will use C# on .NET 10 LTS, Avalonia 12 for the Linux shell, Dock.Avalonia for docking, AvaloniaEdit for editing, Microsoft.Data.SqlClient 7.x for database sessions, and SQL Server Management Objects (SMO) for scripting where its output fits OE-006. The owner closed F-01 and ended work on the Rust/egui and ODBC candidates.

## Results after desktop review

| Area | Rust + egui + ODBC | C# + Avalonia + SqlClient | Human checks and follow-up |
|---|---|---|---|
| Overall | 2.90/5 | 3.65/5 | Owner accepted C#. Scores are the original round-two weights. |
| Driver and scripting | Recovered sessions after cancel, 30/32 display types | Recovered sessions, 32/32 display types, SMO catalog replay passed | Both failed Strict on the 2022 fixture. Kerberos still needs a joined server. |
| Shell | Menus, toolbar and themes worked. Pin unavailable | Menus, toolbar and themes worked. KDE drag worked on both backends | C# Float lost the pane on both backends. Native-Wayland unpin needed a restart. Hyprland drag failed and the edge tab was absent. See docking experiment below. |
| Editor and input | Editor basics passed, rectangular selection absent | Highlighting, editing, history and completion passed. Rectangular selection worked but copy failed | Both composed á, ã and ç on native Wayland. F-20 verified XWayland dead keys and IME commit and cancel on both backends. Inline preedit at the caret is absent. See IME verification below. |
| Execution and explorer | Late output after Stop or tab close | Same defect. First expansion lost the arrow and columns never loaded | Both missed GO splitting and Ctrl+K, Ctrl+C in desktop use. |
| Grid | Software p95 54.16 ms. Column resize failed | Software p95 67.32 ms. Real-GPU million-row rerun passed | C# copied results but lacked selection highlighting and individual set resizing. No corresponding real-GPU Rust rerun. |
| Display | Native Wayland passed at 100% and 120% | Same | XWayland at 120% blurred on Hyprland and was sharp on KDE. 150% and 200% await inspection. |
| Accessibility | Orca spoke editor lines on KDE, missed controls and was silent on Hyprland | Owner heard no control announcements on either desktop | Automated follow-up passed on XWayland and failed on native Wayland. |

The owner used Hyprland 0.57.2, KDE Plasma 6.8.3, a Brazilian keyboard and an RTX 4060 Ti. Full checklist and observations are in [Human checks](../../spikes/f01-r2/HUMAN-CHECKS.md).

## Accessibility gate

**FAIL on native Wayland. PASS on XWayland.** On the owner's Hyprland session, the original self-contained publish launched with a valid session bus and the AT-SPI assembly present. Only the separate experimental NativeAOT build requests trimming. The session initially reported accessibility disabled. With `org.a11y.Status.IsEnabled` set to true, the AT-SPI registry was live, but neither the original nor the rebuilt native Wayland probe registered. The test restored the original disabled setting on exit.

The rebuilt untrimmed executable registered immediately when launched through XWayland under the same compositor. The PID-filtered dump included the TSDM frame, Execute with AT-SPI role PUSH_BUTTON, the Object Explorer tree and its collapsed TsdmSpike tree item. A deterministic one-row query bridge populated the actual TreeView; the SQL containers were stopped. The X11 assembly in 12.1.6 contains the AT-SPI watcher and server startup integration. The native Wayland assembly has no corresponding AT-SPI reference. This isolates the observed failure to native-backend registration. The owner's earlier KDE speech failure has no separate diagnosis. Use XWayland for accessibility today and confirm Orca focus speech manually. [Tree checker](../../spikes/f01-r2/shared/a11y-tree.py) · [Avalonia Linux documentation](https://docs.avaloniaui.net/docs/platform-specific-guides/linux) · [AT-SPI package tested](https://www.nuget.org/packages/Avalonia.FreeDesktop.AtSpi/12.1.6)

The following lines are from the XWayland dump, with intermediate layout containers omitted.

```text
frame 'TSDM'
            button 'Execute'
                                                                  tree 'Object Explorer'
                                                                                tree item 'TsdmSpike' collapsed
```

## Hyprland docking experiment

Dock 12.1.5 already draws drop targets inside the window by default. Native floating hosts and drag previews can still create top-level surfaces. A tiling compositor controls placement of those surfaces. Misplaced indicators alone therefore do not establish the cause of the failed drag. The probe selected managed floating hosts on Hyprland, kept drop adorners in the window and used the slide-out panel for auto-hide. An instrumented native launch invoked the Properties pin command and produced a visible 32 × 85 edge tab without a restart. Managed hosts are confined to their main window. [Dock settings](https://wieslawsoltes.github.io/Dock/articles/dock-settings.html) · [Managed windows](https://wieslawsoltes.github.io/Dock/articles/dock-managed-windows-guide.html) · [Dock package](https://www.nuget.org/packages/Dock.Avalonia/12.1.5)

F-17 verified the product on Hyprland 0.57.2 at 100% scale using the default XWayland backend
and the opt-in native Wayland backend. Pointer events exercised Object Explorer floating inside
the shell, redocking via its grip, and the left, right and bottom guides with live previews.
The right auto-hide tab appeared immediately, expanded on hover and collapsed when the pointer
left the overlay with focus outside. After redocking to the bottom, a normal close and relaunch
with the same profile restored the tool at the bottom. The shell initializes Dock's host
factory so a drop away from the guides presents the managed floating pane.
Restored layouts use observable edge collections so auto-hide and repin update the edge strip
immediately, including when the saved layout starts with the default left dock.

F-19 registered separate tool windows for the Float command and kept managed overlays for
in-window dragging on Hyprland. Hyprland 0.57.2 reported the initial title
`TSDM Tool - Object Explorer` on XWayland (class `TSDM`) and native Wayland (app ID `org.tsdm.TSDM`).
On two 100% displays, the compositor moved the tool from eDP-1 to HDMI-A-1 and back on both
backends. The tool's Dock command returned it to the main shell, and the active query accepted
typing without another click on both backends. Users can match the class and initial-title pattern
`^TSDM Tool - .+$` in a Hyprland rule to make those windows float on map. The monitor test used
compositor move commands. [Hyprland window rules](https://wiki.hypr.land/Configuring/Window-Rules/)

A follow-up XWayland test on Hyprland 0.57.2 reproduced a separate-window caption drag that
left the tool in place even after the compositor made it floating. Hyprland advertises
`_NET_WM_MOVERESIZE` but its XWayland client-message handler lacks an implementation for it.
Use the compositor's move binding for the separate window. Dragging the docked caption to an
in-window guide worked on the same backend. [Hyprland 0.57.2 handler](https://github.com/hyprwm/Hyprland/blob/v0.57.2/src/xwayland/XWM.cpp#L359)
· [Upstream report](https://github.com/hyprwm/Hyprland/discussions/16982)

## Auto-hide edge refresh

F-18 isolated the missing edge tab to the Dock 12.1.5 JSON round trip. The restored
pinned lists accept tools but do not notify the Fluent edge strip's Count binding.
A fresh layout and a restored layout with observable pinned lists both refresh
immediately on native Wayland and XWayland on Hyprland 0.57.2. TSDM already converts
all four restored edge lists to observable collections in its shell dock factory.
Keep that conversion until a Dock upgrade passes the reproduction and the shell
regression test. [Standalone reproduction](../../spikes/f18/README.md) ·
[Dock issue #1209](https://github.com/wieslawsoltes/Dock/issues/1209)

## Key repeat after a modal dialog

F-27 traced a loop on the native Wayland backend: a key whose key-down opens a modal dialog kept
repeating. Avalonia 12.1.6 repeated keys with its own timer, and a disabled window dropped the
key-up and keyboard-leave events that would stop it. In the standalone reproduction, one F2 opened
81 dialogs in 6 seconds. Avalonia 12.2.2 stops the repeat itself
([#22318](https://github.com/AvaloniaUI/Avalonia/pull/22318)), so TSDM no longer works around it.
[Standalone reproduction](../../spikes/f27/README.md) · [Avalonia issue #22317](https://github.com/AvaloniaUI/Avalonia/issues/22317)

## ListBox container order after re-realization

Avalonia 12.2.2 can leave a `ListBox`'s realized containers in reverse order in its items panel
after it re-realizes rows, for example after an item is added. Rows still render and Tab in item
order. Automation peers list children in panel order, so screen readers can read those rows in
reverse. Tests that read rows must order them by item index, not by visual-tree position.

## IME verification

F-20 verified the product query editor on Hyprland 0.57.2 with Avalonia 12.1.6, AvaloniaEdit
12.0.0 and Fcitx5 5.1.23 with Mozc 3.35.6354.2, on the default XWayland backend and the opt-in
native Wayland backend. On both, typing `kana` in Hiragana showed かな in the input method's
candidate window, Enter inserted かな once, and Escape discarded a second composition while
keeping the first. With the input method disabled and the Brazilian layout, dead acute + a,
Space, dead tilde + a produced exactly `á ã` under XWayland. Headless tests cover the editor
side: a commit inserts at the caret as one undo step, a cancelled composition leaves the
document unchanged, and the pinned editor still reports no preedit support.

**Limitation:** no inline preedit appears at the caret on either backend, so preedit caret
movement cannot be checked. AvaloniaEdit 12.0.0 does not render preedit text; the input
method's own window shows the composition instead. Composition remains usable, which meets
QE-002 §10. [AvaloniaEdit PR #592](https://github.com/AvaloniaUI/AvaloniaEdit/pull/592)
proposes inline preedit for TextArea. Q-44 adopts it and reruns the two-backend check.

## Conditions

- Expose the native Wayland accessibility tree and confirm speech with Orca. [F-16](../backlog.md#f-16)
- Verify independent floating tool windows and multi-monitor return. [F-19](../backlog.md#f-19)
- Render IME preedit inline at the caret once AvaloniaEdit supports it. [Q-44](../backlog.md#q-44)

## Consequences
F-15 builds the x86-64 AppImage with app-local ICU. See the [build and desktop verification steps](../../packaging/linux/README.md).

F-01 is done and F-10 is retired. F-04–F-06 retain the ordered-event and typed display fixtures on SqlClient. F-14 closed the Entra registration gate (below). F-12, F-13, Q-02 and S-11 integrate AvaloniaEdit and Dock. F-15 packages a self-contained publish with ICU, and Q-18 profiles the row store on deployment hardware. R-03, R-05 and Q-25 cover selection highlighting, per-set splitters and rectangular copy. QE-001/QE-003 and OE-001/OE-002 now require late callbacks to be discarded. QE-003 and SH-007 already test GO and two-step chords. [Backlog](../backlog.md)

F-14 verified D11 live on 2026-11-20. A secretless public client (redirects
`http://127.0.0.1/callback` and `http://127.0.0.1`, delegated Azure SQL Database
`user_impersonation`) completed authorization code with S256 PKCE through the system browser
and the loopback callback. Entra matches loopback redirects on host and path and ignores the
port. A new tenant needs the Azure SQL Database service principal created before the
permission can be added. Microsoft.Data.SqlClient 7.1.2 opened an encrypted connection to an
Entra-only Azure SQL Database with the token as `AccessToken`. The D11 query returned the
tenant member, the database, engine edition 5 and auth scheme FEDERATED. Run `python3 spikes/f01-r2/shared/entra.py --sqlclient`
with the four TSDM_ENTRA_ settings and optional TSDM_ENTRA_LOGIN_HINT.

F-22 selects ScriptDom for editor syntax analysis and records the separate batch-splitting
and formatter requirements in [ADR-0003](ADR-0003-sql-parser.md).

F-11 verified Linux Microsoft.Data.SqlClient 7.1.2 against SQL Server 2022 CU28
(16.0.4325.4) configured for the Samba AD 4.24.7 test domain. The client started with a
ticket-granting ticket in an isolated cache. SqlClient acquired the SQL service ticket, and
SQL Server reported `F01\probe` as the original login and `KERBEROS` as the authentication
scheme. The fixture used Mandatory encryption with explicit trust of its self-signed certificate.
Direct AD DNS and a reverse record for the domain controller resolved the earlier domain lookup
failure. See the [fixture and integration test steps](../../spikes/f01-r2/README.md#f-11-kerberos-verification).

F-21 tested Strict encryption with Microsoft.Data.SqlClient 7.1.2 through `SqlConnections`,
using the opt-in `tls` Compose services. On SQL Server 2025 (17.0.5065.9), Strict with a
certificate from a trusted test CA opened an encrypted session. A certificate from an untrusted
CA failed with `CertificateValidationException`, including when Trust server certificate was
requested, because Strict forces it off. SQL Server 2022 CU28 (16.0.4325.4) on Linux accepted the
same trusted certificate under Mandatory but closed every Strict (TDS 8) connection before
certificate validation and logged error 17821. A full chain, an RSA key, `network.forcestrict`
and a trusted self-signed leaf all gave the same result.
[mssql-docker#878](https://github.com/microsoft/mssql-docker/issues/878) was closed when 2025
added TDS 8, with no fix for 2022. This is an engine limitation, not a TSDM limitation: DLG-001
keeps the reference label because SQL Server 2022 on Windows supports Strict. An integration
test pins the 2022 refusal and starts failing if a later 2022 update accepts TDS 8. See the
[fixture steps](../../spikes/f01/README.md#strict-tls-fixtures).

F-23 pins SMO 181.38.1 and adds a batch scripting entry point in `Tsdm.Scripting`.
Linux integration tests replay scripts into empty databases on SQL Server 2017, 2022 and 2025.
They compare columns, identity, defaults, keys, a descending index with an included column,
module settings, permissions and extended properties. They also verify database context,
dependency ordering, schema-only and data-only output, and a guarded drop.

SMO dependency discovery rejects schema and role roots. The replay scripts those prerequisites in
a separate call before scripting dependent objects. For data reads, give SMO a dedicated source
connection before the first open so its cloned connection can authenticate. O-26–O-33 and
D-34–D-38 cover product option mapping, UI, output targets and further catalog replay.
See [OE-006](../object-explorer/OE-006-script-as.md).

## F-12 product editor validation

The disconnected editor uses AvaloniaEdit with a starter T-SQL highlighting definition.
Q-03 owns the versioned tokenizer specified in QE-002. The headless caret check clicks a
character on a wrapped line after scrolling and verifies the resulting document offset.

The Release headless test measured **2.133 ms p95** at 10,000 SQL lines and **4.962 ms p95**
at 100,000 SQL lines. Each corpus repeats `SELECT 1;` with a newline. The test warms up with
10 insertions, then times 50 insertions at offset zero through visible-line regeneration and
window layout. The threshold is 16 ms p95 (24 ms when `CI=true`, to absorb shared-runner noise). This measures CPU work through layout. Display
presentation latency is outside the measurement. CI runs this check in its own step after the
other suites. Sharing the runner with the SQL integration tests produced p95 values up to 39 ms
that did not track document size. [F-26](../backlog.md#f-26)

Reproduce with `dotnet test -c Release tests/Tsdm.UiTests --filter FullyQualifiedName~SqlEditorTests --logger "console;verbosity=detailed"`.

## Round-two measurements (historical)

Read round-one verdicts under their original criteria. In particular, its D7 checked
retrieval and its E2 used 20 edits. Frame timings from its hardware-backed desktop and this
round's private Xvfb display have different rendering costs. HUMAN means that a specific
observable outcome remains on the owner's checklist.

| ID | tiberius-ng / egui, round 1 | R · ODBC / egui | C · SqlClient / Avalonia |
|---|---|---|---|
| D1 | PASS · 3 engines | PASS · 2017, 2022, 2025 | PASS · 2017, 2022, 2025 |
| D2 | FAIL · Strict EOF | FAIL · Strict works on 2025, rejected on 2022 | FAIL · same 2025 success and 2022 rejection |
| D3 | PASS · 212,749 rows/s, 12,748 KiB | PASS · 89,977 rows/s, first 0.335 ms, 14,416–14,472 KiB | PASS · 284,126 rows/s, first 52.7 ms, 99,452–100,088 KiB |
| D4 | FAIL · missing DONE_ATTN | PASS · WAITFOR 501 ms, stream 150 ms, SPID reused twice | PASS · 511 ms and 223 ms, SPID reused twice |
| D5 | FAIL · PRINT and severity 10 absent | PASS · exact oracle, NOWAIT at 1,001 of 2,002 ms | PASS · exact oracle, NOWAIT at 58 of 2,033 ms |
| D6 | FAIL · two DML counts missing | PASS · 2 sets, counts 0/2/2/2 | PASS · 2 sets, counts 0/2/2/2 after buffering read callbacks |
| D7 | PASS · 32 values retrieved, display partial | FAIL · 30/32 display types matched, 32 NULLs preserved | PASS · 32/32 including vector, canonical hierarchyid and pt-BR money |
| D8 | PASS · SPID/db/version | PASS · 3 fields after USE | PASS · 3 fields after USE |
| D9 | PASS · timeout and loss | PASS · 1 s deadline and server stop returned errors | PASS · 1 s deadline and server stop returned errors |
| D10 | UNTESTED · ticket, 15401/18452 | UNTESTED · server rejected CREATE LOGIN 15401 | UNTESTED · same fixture, post-login timeout |
| D11 | SKIPPED · no registration | SKIPPED · four settings absent | SKIPPED · four settings absent |
| D12 | PASS · 2 plan modes | PASS · ShowPlanXML in both modes | PASS · ShowPlanXML in both modes |
| E1 | PASS · highlighting visible | HUMAN · visible highlighting, multiline edits pending | HUMAN · highlighting loaded, multiline edits pending |
| E2 | FAIL · 19.17 / 209.21 ms | PASS · 0.039 / 0.030 ms, 50 edits each | PASS · 0.022 / 0.023 ms, 50 edits each |
| E3 | UNTESTED · native selection/history | HUMAN · X11 edit/undo verified, cross-viewport selection open | HUMAN · X11 edit/undo verified, redo and across-view selection open |
| E4 | UNTESTED · focus/insertion | HUMAN · X11 insertion FROM verified, native Wayland focus open | HUMAN · X11 insertion SELECT verified, native Wayland focus open |
| E5 | UNTESTED · IME | HUMAN · preedit/commit/cancel/dead keys on 2 backends | HUMAN · same 2 backends |
| E6 | PASS · 1–2 weeks estimated | PASS · estimate 1–2 weeks for box/multicaret transactions | PASS · estimate 3–6 days to verify rectangular selection and extend multi-caret editing |
| U1 | UNTESTED · nested Alt navigation | HUMAN · 10 menus, nested New, keyboard traversal open | HUMAN · 10 menus, nested New, keyboard traversal open |
| U2 | PASS · idle Stop | HUMAN · idle capture, running state/tooltip pending | HUMAN · idle capture, running state/tooltip pending |
| U3 | UNTESTED · drag and restore | HUMAN · DockState persisted, drag/split/restart pending | HUMAN · serialized Dock model, drag/split/restart pending |
| U4 | PASS · documented viewport limit | PASS · floats within main viewport, external windows need child viewports | HUMAN · verify native floating, both backends |
| U5 | PASS · estimate 3–5 days | PASS · edge hover control, 3–5 days for interactive pin and return to saved location | HUMAN · Dock tool pin controls, verify focus and return position |
| U6 | UNTESTED · metadata stop/refresh | HUMAN · database list populated, stale-load cancellation pending | HUMAN · database list populated, table refresh/cancellation pending |
| U7 | PASS · 2 themes | PASS · both theme captures, runtime control | PASS · both theme captures, runtime button |
| U8 | UNTESTED · native chord | HUMAN · chord status and comment command implemented | HUMAN · chord status and comment command implemented |
| G1 | PASS · 5.69 ms, 3,903 intervals | FAIL · 54.16 ms p95, 3,902 intervals, 1,696,364 KiB peak | FAIL · 67.32 ms p95, 156 intervals, 1,500,688,384 bytes peak |
| G2 | UNTESTED · resize/NULL | HUMAN · 1-based rows, yellow NULL visible, drag width pending | HUMAN · 1-based rows, yellow NULL visible, drag width pending |
| G3 | UNTESTED · clipboard | FAIL · X11 TSV verified, native Wayland clipboard empty | FAIL · X11 TSV verified, native Wayland clipboard empty |
| G4 | UNTESTED · divider drag | HUMAN · two result sets, verify draggable divider | HUMAN · two result sets, verify draggable divider |
| P1 | PASS · Wayland and XWayland captures | PASS · native Wayland and X11 windows, queried fixture | PASS · native Wayland and X11 windows, queried fixture |
| P2 | UNTESTED · physical scale | HUMAN · compositor switched 1/1.5/2, inspect targets and sharpness | HUMAN · same 3 compositor scales |
| P3 | BLOCKED · Orca absent | HUMAN · Orca installed, AT-SPI exposes explorer nodes as buttons, speech open | HUMAN · Orca installed, spoken roles open |
| P4 | FAIL · libssl.so.4 missing on Ubuntu | PASS · Jammy build launched and queried on Noble and Bookworm | PASS · self-contained Jammy publish launched and queried on both |
| P5 | UNTESTED · 24.4 MB UI, 179 ms to creation | PASS · about 24 MB, first visible frame ≤375 ms | PASS · about 115 MB, first visible frame ≤1,333 ms |
| P6 | UNTESTED · distribution | PASS · assessed 3 distros, driver license and both bundle formats below | PASS · assessed 3 distros and both bundle formats below |
| X1 | SKIPPED · C# only | SKIPPED · C# only | PASS · SMO script replay preserved tested catalog properties |

**Evidence.** The [runbook](../../spikes/f01-r2/README.md) defines timing boundaries and
workarounds. The [verification report](../../spikes/f01-r2/evidence/driver-checks.txt) and
[driver traces](../../spikes/f01-r2/evidence/) retain native diagnostics. For example,
SqlClient's StatementCompleted can fire for following DML during Read() on an empty result.
The C adapter stages those callbacks until it can emit set_end. R uses statement-level ODBC
calls under odbc-api to inspect diagnostics before another ODBC call overwrites them.
Severity 10 is delivered by these servers as severity 0. Both drivers rejected untrusted
Strict on 2025 even with the trust-server-certificate switch on.

**Visuals.** [R light](adr-0001/round2-R-light.png) · [R dark](adr-0001/round2-R-dark.png)
· [C light](adr-0001/round2-C-light.png) · [C dark](adr-0001/round2-C-dark.png).

## Round-two scoring before human checks

At the end of round two, both candidates still had open gates. Reserve **1–2 days** to isolate the 2022
Strict-certificate refusal with the server team. A successful 2025 connection gives a
positive control. Reserve **1–2 days** to isolate Wayland clipboard ownership on a physical
session, with a second application receiving the TSV. Rust D7 needs a canonical UDT
decoder and shortest round-trip float formatting, estimated **2–5 days**, followed by a
broader UDT corpus. G1 has no demonstrated bounded fix on either stack. The heavy UI row
store, JSONL transport, per-frame ingestion and software rendering are separate variables.
Use the same physical display for the next paired measurement before attributing the
whole gap to a UI toolkit.

Scores use 0 for no usable evidence, 3 for a viable prototype with material gaps and 5
for measured parity with low remaining effort. They rank the next investment. The table preserves the pre-review scores.

| Area | Weight | R (0–5) | C (0–5) | Basis |
|---|---:|---:|---:|---|
| Driver correctness | 25% | 4 | 4 | Both recover the session and preserve D5/D6, C has stronger type fidelity |
| Editor | 20% | 3 | 4 | Both meet E2, R owns the viewport, lexer-state and selection seams |
| Shell and docking | 15% | 2 | 3 | R lacks native floating and full auto-hide, C has library support pending human tests |
| Grid | 10% | 2 | 2 | Both exceed 16 ms and have open clipboard and selection gates |
| Packaging | 10% | 3 | 4 | R is smaller, C avoids a separately installed SQL driver |
| Ecosystem/maintenance | 10% | 3 | 4 | Microsoft drivers on both, C also has SMO and a maintained editor |
| Effort to Phase 1 parity | 10% | 2 | 4 | R needs more custom editor, docking and scripting work |
| **Weighted total / 5** | **100%** | **2.90** | **3.65** | R = (100+60+30+20+30+30+20)/100. C = (100+80+45+20+40+40+40)/100 |

The stock egui_code_editor needed **25.34 / 238.46 ms** at 10k / 100k lines. The custom
R editor was **294 source lines**, including its benchmark. It keeps a rope and per-line lexer
states, with TextEdit handling visible text input. Core R source totals about **1,243 lines**
including the alternative editor benchmark and reused shell. About 450 lines of the shell
came directly from round one. Core C totals about **479 lines** including highlighting,
plus **41** for optional SMO. Counts include blank lines, exclude generated files, and use
different language formatting conventions. These are prototype costs, not production estimates.

Elapsed effort was not instrumented per edit. From the overlapping implementation/build
intervals, estimate **0.25–0.4 active hours per candidate**, including **0.08–0.15 hours**
for R editor implementation and measurement. Shared fixture work, builds, validation,
reporting and the pause between work sessions are excluded. For planning, R's editor alone
still merits the round-one **3–5 week** allowance for arbitrary selection, IME, wrapping
and accessibility. Budget **1–2 weeks** on C editor integration before estimating product
features. SMO's single fixture supports extending that experiment to OE-006's remaining
object types before counting a full scripter saving.

## Distribution findings

Count user actions from a compatible x86-64 graphical desktop with its graphics libraries
already installed. Download, unpack and launch the application are three common actions.
Counts below are installation-path estimates. The clean-image executions were on Ubuntu
and Debian. On both, C uses its self-contained runtime with invariant globalization disabled.

| Distribution | Candidate R | Candidate C |
|---|---|---|
| Ubuntu | 6 actions: configure Microsoft package source, refresh index, install msodbcsql18/unixODBC accepting terms, then the 3 common actions | 3 common actions |
| Fedora | 3 common actions plus driver provisioning. At least 5 actions with a separately validated compatible RPM and its dependencies. An official Fedora-specific ODBC route was not verified | 3 common actions, desktop dependencies assumed |
| Arch | About 6: obtain and inspect the community PKGBUILD, build/install it and dependencies, then the 3 common actions | 3 common actions, desktop dependencies assumed |

R's UI executable links glibc, libm and libgcc_s; its probe also links libodbc and
libltdl and loads msodbcsql18 at runtime. Both UIs load additional desktop libraries at
runtime, including X11/Wayland, text/font and rendering support. A clean winit startup
first failed on libXcursor.so.1. Adding it to the fixture made the X11 run reproducible.
C packages the runtime, managed assemblies and bundled native assets. The C UI NativeAOT
publish produced native code and trimming/AOT warnings from style loading and Dock. The
self-contained build is the one exercised on both distributions.

The installed Ubuntu image strips documentation. We extracted the same 18.7.1.1-1
Debian package and read its LICENSE.txt. Section 2 conditions distribution of object code
on its REDIST listing and imposes end-user/distributor terms. No REDIST file was found in
that package. The R install estimate assumes driver installation from a package source.
[Microsoft installation guide](https://learn.microsoft.com/en-us/sql/connect/odbc/linux-mac/installing-the-microsoft-odbc-driver-for-sql-server)
· [Arch community package metadata](https://aur.archlinux.org/rpc/v5/info/msodbcsql).

A C AppImage can stage the self-contained publish in an AppDir. A C Flatpak can stage the
same publish with a compatible runtime, network, graphics and display access. For R,
an AppImage needs a compatible driver manager and discoverable external driver; a Flatpak
also needs a driver available inside the sandbox. Host ODBC registration alone does not
demonstrate that path. Neither bundle format was built in this round. These are feasibility
assessments. [Flatpak permissions](https://docs.flatpak.org/en/latest/sandbox-permissions.html)
· [AppImage packaging](https://docs.appimage.org/packaging-guide/from-source/linuxdeploy-user-guide.html).

# Round-one evidence (historical)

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

## Round-one backlog proposal (historical)

F-10 compares the ODBC adapter on failed protocol gates. F-11 provisions a reproducible
Kerberos environment. F-12 benchmarks a virtualized editor and Linux IME. F-13 implements
auto-hide and native floating. F-14 covers Entra public-client registration. F-15 verifies
distribution packaging and native desktop integrations. See [backlog](../backlog.md).
