# F-01 round two

The [decision record](../../docs/decisions/ADR-0001-stack.md) contains the gate matrix,
engineering estimates, and score. The [human session](HUMAN-CHECKS.md) takes about 40 minutes.
The compressed JSON documents in `evidence/` contain the observed driver events, diagnostics
and exit codes keyed by case. For example, `gzip -dc evidence/R-driver.json.gz | jq '.D6'`.

## Local fixtures

Run from the repository root. The scripts assume Linux x86-64, Docker Compose, Bash, OpenSSL
and Python 3. The desktop build needs stable Rust, Xvfb, xauth and ImageMagick. The client
container installs .NET, unixODBC and the Microsoft driver. Use a disposable fixture password.
These commands restart the three round-one SQL Server containers and replace their test
certificates. D9 intentionally stops and restarts the 2017 fixture.

```bash
read -rsp 'Local fixture SA password: ' MSSQL_SA_PASSWORD
export MSSQL_SA_PASSWORD
docker compose -f spikes/f01/compose.yaml up -d
# Wait for "ready for client connections" from each server.
spikes/f01/load.sh
cd spikes/f01-r2
shared/certs.sh
shared/client.sh
shared/measure.sh
shared/negative.sh
python3 shared/compare.py shared/cases/D5.jsonl measurements/C-D5.jsonl
python3 shared/compare.py shared/cases/D6.jsonl measurements/R-D6.jsonl
python3 shared/verify.py measurements
```

The final verifier exits nonzero for a recorded gate failure. Each process writes JSON Lines
to stdout and timings/RSS to stderr. The harness keeps the exit code separately. Arguments are
a fixture hostname and a SQL file path inside the container. The first line of stdin supplies
the credential. A SQL path of `-` consumes the remaining stdin as SQL. The desktop bridge
uses the local container password without placing it on the command line. Keep the generated
CA private key in the ignored `shared/pki` directory. Only the CA certificate enters clients.

Optional S2 uses the Samba DC from round one, or bootstraps that role on the Compose network.
The separate SQL instance uses the DC as DNS, a matching hostname/SPN, a service keytab and
the privileged account sqlsvc. After provisioning, test CREATE LOGIN with the local SA session.

```bash
shared/bootstrap-dc.sh
shared/kerberos.sh
docker exec tsdm-r2-adsql sh -ec 'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; /opt/mssql-tools18/bin/sqlcmd -b -S localhost -C -U sa -Q "CREATE LOGIN [F01\probe] FROM WINDOWS"'
```

The round-two S2 run issued both tickets. SQL Server returned 15401 for CREATE LOGIN, and
the SqlClient connection timed out after authentication. F-11 corrected the fixture and
verified SqlClient using the steps below. The SQL configuration follows the
[Microsoft container tutorial](https://learn.microsoft.com/en-us/sql/linux/sql-server-linux-containers-ad-auth-adutil-tutorial).

D11 runs only with TSDM_ENTRA_SERVER, TSDM_ENTRA_DATABASE, TSDM_ENTRA_TENANT and
TSDM_ENTRA_CLIENT_ID set. Use the project's own public-client registration. Run
`python3 shared/entra.py` to reuse the round-one browser/PKCE helper and pass its token
to each probe through stdin. With the four settings absent it prints SKIPPED. Add `--sqlclient`
to run the host Microsoft.Data.SqlClient probe (`dotnet build -c Release` in csharp) with
cases/D11.sql instead. TSDM_ENTRA_LOGIN_HINT preselects the test account.

## F-11 Kerberos verification

Start the ordinary `sql2022` Compose fixture, then run the S2 commands above from
`spikes/f01-r2/`. Wait for SQL Server to accept connections before running `CREATE LOGIN`.
The revised script sends DNS directly to Samba and registers a PTR for the controller.
SQL Server resolves `F01` via the `test` search suffix and gets `dc1.f01.test` from the
reverse lookup when discovering the LDAP domain. Rerun `shared/kerberos.sh` if the SQL
container is restarted outside the script, since Docker regenerates its resolver file.

From the repository root, build the integration tests and run the following Bash block on the
Linux Docker host with `kinit` and `unshare`. It keeps the credential cache on the host and
uses a private mount namespace for the fixture hostname.

```bash
dotnet build tests/Tsdm.IntegrationTests
(
  set -eu
  fixture_dir=$(mktemp -d)
  trap 'rm -rf -- "$fixture_dir"' EXIT
  dc_ip=$(docker inspect tsdm-f01-dc --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')
  sql_ip=$(docker inspect tsdm-r2-adsql --format '{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}')
  sed "s/dc1.f01.test/$dc_ip/g" spikes/f01-r2/shared/krb5.conf >"$fixture_dir/krb5.conf"
  cp /etc/hosts "$fixture_dir/hosts"
  printf '\n%s sql2022.f01.test\n' "$sql_ip" >>"$fixture_dir/hosts"
  sed 's/^hosts:.*/hosts: files dns/' /etc/nsswitch.conf >"$fixture_dir/nsswitch.conf"

  docker exec tsdm-f01-dc samba-tool domain exportkeytab /tmp/f11-probe.keytab --principal=probe
  docker cp tsdm-f01-dc:/tmp/f11-probe.keytab "$fixture_dir/probe.keytab"
  docker exec tsdm-f01-dc rm -f /tmp/f11-probe.keytab
  chmod 600 "$fixture_dir/probe.keytab"
  export KRB5_CONFIG="$fixture_dir/krb5.conf" KRB5CCNAME="FILE:$fixture_dir/ccache"
  kinit -kt "$fixture_dir/probe.keytab" probe@F01.TEST
  rm "$fixture_dir/probe.keytab"

  export TSDM_KERBEROS_SERVER=tcp:sql2022.f01.test,1433
  export TSDM_KERBEROS_LOGIN='F01\probe' TSDM_KERBEROS_TRUST_FIXTURE_CERTIFICATE=1
  unshare --user --map-root-user --mount --propagation private bash -ec '
    mount --bind "$1/hosts" /etc/hosts
    mount --bind "$1/nsswitch.conf" /etc/nsswitch.conf
    dotnet test --no-build tests/Tsdm.IntegrationTests --filter FullyQualifiedName~F11_ExistingLinuxKerberosTicket
  ' bash "$fixture_dir"
)
```

The test also runs against an existing domain-enabled server. Obtain a ticket first, set
`TSDM_KERBEROS_SERVER` to the host and port that match its SQL service principal, and set
`TSDM_KERBEROS_LOGIN` to the expected `DOMAIN\user`. The test validates the server certificate
by default. The trust override above is for the self-signed disposable fixture.

## Event and timing definitions

- D5 and D6 use separate, hand-written SQL and JSONL oracles. Set ordinals and reportable
  statement ordinals start at zero. A SELECT count follows its set_end. JSON null is SQL NULL.
  Preserve order, field types and empty strings. The comparator ignores only top-level
  elapsed_ms. D1, D4, D7–D9 and D12 use predicates for dynamic values such as SPIDs and GUIDs.
- D2 crosses three encryption modes with the trust-server-certificate switch for each
  engine. The negative control uses a fresh Ubuntu client without the test CA against both
  newer engines. Check encrypt_option, the exit code and chain diagnostics. Strict on 2017
  must reject. The 2022 log said its certificate could not accept TDS 8 after successful
  initialization of that certificate for TLS. Adding its container hostname to the SAN and
  installing the CA in the server trust store did not resolve it.
- D3 uses the existing million-row, twenty-column Mixed table. Both readers convert every
  cell and suppress per-row stdout after the first sample in SUMMARY mode. Time starts on
  a connected session before execution. Capture time of first converted row, wall time to
  batch end, and VmRSS at each 100,000 rows. R measures at its bounded-channel consumer,
  C on its synchronous reader. Throughput includes adapter costs. D4 cancels after 500 ms
  or after 10,000 rows, and brackets execution with SELECT @@SPID on one open connection.
  Reported durations include the time leading up to cancellation. D9 has an outer watchdog.
- D7 uses pt-BR and checks the Types fixture, fixed-scale strings, GUID shape, binary,
  Unicode, the all-NULL row, actual vector elements and canonical hierarchyid. C handles
  high-precision decimals as SqlDecimal and reads spatial UDTs as serialized bytes. R
  receives some newer server types as driver-converted text.
- E2 uses exactly the same two UTF-8 files, 10,000 or 100,000 repetitions of SELECT 1 plus
  semicolon and newline. After initialization insert one ASCII a at offset zero 50 times.
  Start immediately before the mutation, stop after widget layout returns (R), or after
  EnsureVisualLines and UpdateLayout return (C). Sort the 50 samples and take the 48th.
  This measures document mutation through CPU layout. Presented-frame latency was not
  instrumented. R uses rope snapshots for undo, caches the incoming lexer state per line
  and edits a visible slice. Cross-viewport selection and viewport-local caret state need
  particular attention.
- G1 drives automatic scrolling while receiving real rows. The shared Xvfb screen is
  1920×1080. R samples app update intervals and reads VmHWM. C samples animation
  callbacks and reads PeakWorkingSet64. Both are frame-scheduling proxies. The desktop
  uses a subprocess and JSONL transport to its candidate driver. Include that transport
  and the per-frame row consumption limit when interpreting the results.

## Editors, shell, packaging and desktop checks

From this directory, after shared/client.sh, run the following. The Rust UI target location
reuses the round-one Cargo cache. The desktop bridge starts its corresponding release CLI
inside Ubuntu and talks only to the fixture. The UI opens a new session for each submitted
document batch. Same-session reuse after cancellation is verified by the driver CLI.

```bash
export CARGO_TARGET_DIR="$PWD/../f01/target"
cargo build --release --locked --manifest-path rust/ui/Cargo.toml
unset CARGO_TARGET_DIR
shared/editor.sh
shared/capture.sh
shared/grid.sh
shared/package.sh
shared/runtime.sh
docker build -t tsdm-r2-desktop - <shared/Dockerfile.desktop
shared/desktop.sh
```

shared/package.sh builds on Ubuntu 22.04 and publishes the C# UI and driver self-contained.
It also attempts an AOT publish of the UI. shared/runtime.sh copies packages into fresh
Ubuntu 24.04 and Debian 12 containers, adds their desktop dependencies, runs ldd and requires
a mapped window and two completed database batches. Its R image adds unixODBC and
msodbcsql18. dotnet invariant globalization is false. shared/desktop.sh uses a private
X11 server and a private Sway Wayland compositor. It installs Orca in the desktop image.
The automation reports the clipboard contents, scale transitions and accessible roles.
Use the human checklist for real IME, spoken output and unresolved interaction results.

To launch a probe manually from this directory:

```bash
export TSDM_QUERY="$PWD/shared/query.sh"
export TSDM_SQL="$PWD/shared/session.sql"
../f01/target/release/tsdm-rust-ui "$TSDM_SQL"
artifacts/csharp/TSDM
```

On a Wayland desktop unset WAYLAND_DISPLAY for an XWayland comparison. For native
Wayland keep it set. A Wayland compositor offering xdg_wm_base v3 or later is required by
this Avalonia build. For P5 run each binary under a fresh Xvfb instance with
`python3 shared/first-frame.py APP`. The timer stops at the first sampled nonuniform
framebuffer, so its value is an upper bound. For X1, publish csharp/smo in the client
container in Release mode and pipe the fixture SA password into its executable. It
creates a unique database, scripts and recreates Child, compares its catalog, then
drops that database. Package license MIT.

## Versions and source references

Test host AMD Ryzen 7 5700X, 16 hardware threads, x86-64. Client Ubuntu 24.04, Rust/Cargo
1.100.0, .NET SDK 10.0.115 and runtime 10.0.15, unixODBC 2.3.12, msodbcsql18 18.7.1.1,
OpenSSL 3.0.13, Python 3.12.3. Jammy builds use .NET SDK 10.0.403 and Rust 1.100.0.
Host Rust UI build used 1.97.1. Desktop automation used Sway 1.11, Orca 50.3, xdotool
3.20160805.1, wtype 0.4 and wlrctl 0.2.2. Xvfb uses software rendering. Engine build
strings and every 100k RSS sample are available in the evidence archives. Cargo.lock and
packages.lock.json pin transitive dependencies for each executable.

R uses odbc-api 30.1.0, eframe/egui 0.31.1, egui_dock 0.16.0, ropey 1.6.1 and the
off-the-shelf comparison egui_code_editor 0.5.0 with egui 0.37.0. See the
[ODBC APIs](https://docs.rs/odbc-api/30.1.0/odbc_api/) and
[editor crate](https://docs.rs/egui_code_editor/0.5.0/egui_code_editor/).

C uses SqlClient 7.1.2, SQL Server Types 170.1000.7, Avalonia 12.1.6, AvaloniaEdit 12.0.0,
Dock 12.1.5 and optional SMO 181.38.1. The LTS line is .NET 10. See the
[Microsoft support table](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core),
[SqlClient](https://www.nuget.org/packages/Microsoft.Data.SqlClient/7.1.2),
[AvaloniaEdit](https://www.nuget.org/packages/Avalonia.AvaloniaEdit/12.0.0),
[Dock](https://www.nuget.org/packages/Dock.Avalonia/12.1.5),
[native Wayland guidance](https://docs.avaloniaui.net/docs/platform-specific-guides/linux)
and [SMO](https://www.nuget.org/packages/Microsoft.SqlServer.SqlManagementObjects/181.38.1).

### AT-SPI tree check

Run the C# probe with Object Explorer visible and the TsdmSpike database listed.
Use the same graphical session for the probe and checker. The checker requires
Python with PyGObject and the Atspi 2.0 typelib. Enable desktop accessibility
before starting the probe. Check its setting with the following command.

```sh
busctl --user get-property org.a11y.Bus /org/a11y/bus org.a11y.Status IsEnabled
```

Run `python shared/a11y-tree.py --pid "$probe_pid"` with the PID of the launched
UI. The checker waits up to ten seconds, dumps the window tree and exits zero
when it finds Execute and the expandable TsdmSpike item in Object Explorer.
For the XWayland control, launch the UI with `env -u WAYLAND_DISPLAY`.
The close-out run used a temporary XDG data directory and a query bridge that
returned one database row, so the check exercised the actual controls without
requiring the SQL containers. See [ADR-0001](../../docs/decisions/ADR-0001-stack.md).
