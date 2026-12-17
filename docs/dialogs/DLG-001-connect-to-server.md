# DLG-001 Connect to Server

## 1. ID & name
`DLG-001` Connect to Server dialog

## 2. Purpose
Collects everything needed to open a connection to an engine instance: server, authentication,
encryption, and optional connection properties. Used by Object Explorer, query editors, Change
Connection and (phase 2) server registration.

## 3. Phase / Priority
Phase 1. Priority: must for the Login tab with SQL login authentication, Kerberos
authentication, encryption, MRU, and the Connection Properties tab. Should for Microsoft Entra
interactive (MFA) authentication and Additional Connection Parameters. Could for the Always
Encrypted tab. The other Entra methods are Phase 2 (decision of 16 Nov 2026).

## 4. Layout
Modal dialog, not resizable, close button only (title `Connect to Server` with a small
connection icon). Captured reference size: ≈ 476×510 expanded, ≈ 476×343 collapsed
(D-CONNECT-CLASSIC, D-CONNECT-CLASSIC-COLLAPSED). TSDM sizes the expanded dialog to 550 DIP wide
so all four tab headers fit on one row, and sizes its height to its content. The collapsed form is
520 DIP wide and sizes its height to its content. It shows the server,
authentication, credential and connection security fields on one page without a tab strip, followed
by the dialog actions. The banner places **TSDM** and the subtitle "Database Engine" side by side.

Version 22 of the reference app ships two dialogs, selectable in its settings (Environment ▸
Connection Dialog): the modern dialog, which is its default, and the classic dialog specified
here. Decision (16 Nov 2026): TSDM Phase 1 implements the **classic** dialog; the modern dialog is
specified separately as P2-017. Since 17 Dec 2026 the modern dialog is TSDM's default as well, and
this dialog opens when Connection Experience is set to Classic. Every field below is documented
for the classic dialog.

### Login tab (expanded state; from the reference screenshot)
```
+-- Connect to Server ----------------------------------------------- [X] +
|                                                                          |
|                               T S D M                                    |
|                           Database Engine                                |
| [Login][Connection Properties][Always Encrypted][Additional Connection.. ]|
| +----------------------------------------------------------------------+ |
| | Server -----------------------------------------------------------   | |
| |   Server type:        [Database Engine                         ▾]    | |  (disabled)
| |   Server name:        [srv01                                   ▾]    | |
| |   Authentication:     [SQL Server Authentication               ▾]    | |
| |       Login:          [sa                                      ▾]    | |
| |       Password:       [••••••••                                 ]    | |
| |                       [ ] Remember password                          | |
| | Connection Security ---------------------------------------------    | |
| |   Encryption:         [Mandatory                               ▾]    | |
| |                       [ ] Trust server certificate                   | |
| |   Host name in certificate: [                                   ]    | |
| +----------------------------------------------------------------------+ |
|                                                                          |
|              [ Connect ]   [ Cancel ]   [ Help ]   [ Options << ]        |
+--------------------------------------------------------------------------+
```

### Connection Properties tab
```
| Type or select the name of the database for the connection.              |
|   Connect to database:      [<default>                           ▾]      |
| Network ---------------------------------------------------------------- |
|   Network protocol:         [<default>                           ▾]      |
|   Network packet size:      [4096    ⇅] bytes                            |
| Connection ------------------------------------------------------------- |
|   Connection time-out:      [30      ⇅] seconds                          |
|   Execution time-out:       [0       ⇅] seconds                          |
|   [ ] Use custom color:     [ Select... ]  [■ preview]                   |
|                                                         [ Reset All ]    |
```

### Always Encrypted tab
```
|   [ ] Enable Always Encrypted (column encryption)                        |
|   [ ] Enable secure enclaves                                             |
| Enclave attestation ---------------------------------------------------- |
|   Protocol:   [Host Guardian Service                             ▾]      |
|   URL:        [                                                   ]      |
```

### Additional Connection Parameters tab
```
| Enter additional connection string parameters (will be sent in clear    |
| text):                                                                   |
| +----------------------------------------------------------------------+ |
| | ApplicationIntent=ReadOnly;MultiSubnetFailover=True                  | |  multi-line text box
| +----------------------------------------------------------------------+ |
| (Note: Connection string parameters override graphical selections on     |
| other panels)                                                            |
```

## 5. Controls

### Login tab
| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Server type | drop-down | `Server type:` | `Database Engine` | never (single value) | Kept for layout parity; read-only. |
| Server name | editable combo | `Server name:` | last used server | always | Free text. Drop-down lists MRU servers (max 20 †; the newer reference dialog keeps up to 60), most recent first, then `<Browse for more...>` † (hidden in phase 1). Accepted forms: `host`, `host,port`, `host\instance`, `tcp:host,port`, IPv4/IPv6 literal. Hovering an MRU entry and pressing Delete removes it (documented). |
| Authentication | drop-down | `Authentication:` | last used for this server, else `SQL Server Authentication` (Linux adaptation; the reference default is Windows Authentication) | always | Values appear in the order below, omitting Microsoft Entra Integrated. Changing the method enables or disables the corresponding fields. |
| User name / Login | editable combo | `Login:` for SQL authentication, `User assigned identity:` for managed identity, `User name:` otherwise | last login used for this server | per auth table | Drop-down lists logins previously used with this server. |
| Password | password box | `Password:` | empty, or filled from the keyring if remembered | per auth table | Masked. Never shown in plain text anywhere. |
| Remember password | check box | `Remember password` | off | Password enabled | When checked and the connection succeeds, the password is stored in the keyring keyed by server + auth + login. Unchecking and connecting deletes the stored secret. |
| Encryption | drop-down | `Encryption:` | `Mandatory` | always | Values: `Mandatory`, `Optional`, `Strict (Minimum SQL 2022 or Azure SQL)` (order and text as captured in the modern dialog, D-CONNECT-ENCRYPT). |
| Trust server certificate | check box | `Trust server certificate` | off | Encryption ≠ Strict | When on, the server certificate chain is not validated. Forced off and disabled under Strict. |
| Host name in certificate | text box | `Host name in certificate:` | empty | Encryption ≠ Optional and Trust server certificate off † | Expected certificate CN/SAN when it differs from the server name (DNS alias). Empty = must match server name. |
| Connect | default button | `Connect` | — | Server name not empty | Starts the connection attempt. |
| Cancel | button | `Cancel` | — | always | Closes without connecting; during an attempt it aborts the attempt and keeps the dialog open. |
| Help | button | `Help` | — | always | Opens online help for this dialog. |
| Options | button | `Options >>` / `Options <<` | collapsed | always | Expands/collapses the tab strip. Collapsing returns to the Login tab. State persists. |

Authentication values and field rules:

| # | Value (label) | Login/User name | Password | Remember | Phase |
| --- | --- | --- | --- | --- | --- |
| 1 | `Kerberos Authentication` (replaces "Windows Authentication") | read-only, shows current principal from the ticket cache, or `(no ticket)` | disabled | disabled | 1 (must) |
| 2 | `SQL Server Authentication` | editable, required, label `Login:` | editable | enabled | 1 (must) |
| 3 | `Microsoft Entra MFA` (interactive) | label `User name:`, optional sign-in hint | disabled | disabled | 1 (should) |
| 4 | `Microsoft Entra Password` | editable, required | editable, required | enabled | 2 |
| 5 | `Microsoft Entra Integrated` | — not offered on Linux — | | | — |
| 6 | `Microsoft Entra Service Principal` | label `User name:` requires the client ID | requires the client secret | enabled | 2 |
| 7 | `Microsoft Entra Managed Identity` | label changes to `User assigned identity:`; optional | disabled | disabled | 2 |
| 8 | `Microsoft Entra Default` | editable, optional | disabled | disabled | 2 |

The reference lists eight methods in this order (1 = Windows Authentication). "Microsoft Entra"
is kept because it is the identity provider's name that users must select, not app branding.

### Connection Properties tab
| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Connect to database | editable combo | `Connect to database:` | `<default>` | always | Entries: `<default>`, `<Browse server...>`, then names typed before. `<default>` uses the login's default database. `<Browse server...>` connects with the Login tab values, lists databases in a small tree dialog ("Browse Server for Database": Yes/No confirmation first †), and puts the chosen name here. |
| Network protocol | drop-down | `Network protocol:` | `<default>` | always | Values on Linux: `<default>`, `TCP/IP`. |
| Network packet size | spin box | `Network packet size:` … `bytes` | 4096 | always | Range 512–32767. |
| Connection time-out | spin box | `Connection time-out:` … `seconds` | 30 | always | 0 = wait indefinitely †. Range 0–2147483647. |
| Execution time-out | spin box | `Execution time-out:` … `seconds` | 0 | always | 0 = no timeout. |
| Use custom color | check box | `Use custom color:` | off | always | Enables Select. |
| Select... | button | `Select...` | — | Use custom color on | Opens the toolkit color picker (basic palette + custom). Preview swatch shows the choice. The color becomes the editor status bar background for editors opened from this connection (QE-007). |
| Reset All | button | `Reset All` | — | always | Restores every control on this tab to its default. |

(The older `Encrypt connection` and `Trust server certificate` check boxes of this tab moved to
the Login tab in version 20 and are not duplicated here.)

### Always Encrypted tab (could)
| Control | Type | Label | Default | Enabled when |
| --- | --- | --- | --- | --- |
| Enable Always Encrypted | check box | `Enable Always Encrypted (column encryption)` | off | always |
| Enable secure enclaves | check box | `Enable secure enclaves` | off | first box on |
| Protocol | drop-down | `Protocol:` | `Host Guardian Service` (captured, disabled) | enclaves on. Values: `Host Guardian Service`, `Microsoft Azure Attestation`, `None` †. |
| URL | text box | `URL:` | empty | Enclaves on and protocol is HGS or Microsoft Azure Attestation |
| Learn More | link | `Learn More` | — | always |

Enable Always Encrypted sets the driver's Column Encryption Setting to Enabled. Secure
enclaves set Attestation Protocol to HGS, AAS, or None. None enables enclaves without
attestation and omits the URL. Unchecking Always Encrypted omits both enclave options.
Additional Connection Parameters can override the driver keywords.

### Additional Connection Parameters tab
| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| Parameters | multi-line text | (caption above) | empty | `key=value` pairs separated by `;` (TSDM also accepts a line break as a separator). Applied last; they override the other tabs. Stored with the MRU entry and restored with its server. Never store secrets here; a `Password=`/`PWD=` key is rejected with "Enter the password on the Login tab." † Text that does not parse or names a keyword the driver does not support is rejected with "The additional connection parameters are not valid: <driver message>" †. Either rejection appears inline under the box, Connect shows this tab and focuses the box, and no server call is made. |

## 6. Menus & context menus
- Text boxes: standard Cut/Copy/Paste/Select All menu. Copy is disabled on the Password box.
- Server name drop-down: no context menu; Delete key removes the highlighted MRU entry.

## 7. Behavior

### Opening
1. Callers: File ▸ Connect Object Explorer, OE Connect button, New Query without a connection,
   Query ▸ Connection ▸ Connect / Change Connection, File ▸ New ▸ Database Engine Query, startup.
2. Fields are pre-filled from the most recent successful connection (server, auth, login;
   password only if remembered). Version 22.4 added an option to auto-select the most recent
   connection; TSDM always does.
3. Selecting an MRU entry restores its auth, login, encryption, trust and connection properties.
   When entries share a server, the drop-down includes their database and user.
4. Focus starts in Server name with its text selected; if a server is pre-filled and the auth
   needs a password that is empty, focus starts in Password.

### Connecting
1. Validate: Server name required; Login required for methods that need it. Invalid → inline
   message under the field and focus moves there; no server call.
2. All inputs are disabled, an indeterminate progress indicator and the label `Connecting...` appear at the bottom left,
   Connect is disabled and Cancel stays enabled (captured in the modern dialog,
   D-CONNECT-CONNECTING; the classic dialog was not observed while connecting).
3. Build connection properties from the tabs, then apply Additional Connection Parameters.
4. Success: store MRU entry and optional secret, close the dialog, hand the connection to the
   caller (OE adds a server node; an editor attaches).
5. Failure: show the standard error box (DLG-002 §4.3) titled `Connect to Server` with the
   heading `Cannot connect to <server>.`, an **Additional information:** tree with the provider
   message (error number, severity, state) and its inner messages, and the footer `Help ▾`,
   `Copy message`, `Show details`, `OK` (version 22 screenshot
   `ssms-connection-error-certificate-chain.png`). After OK the dialog is active again with all
   values kept; focus goes to Password for login failures (error 18456), otherwise to Server name.
6. **Untrusted certificate.** When encryption is Mandatory, trust is off and validation fails
   (self-signed certificate), the error box above appears with the message that the certificate
   chain was issued by an authority that is not trusted. Version 22 also has a prompt for
   connections imported from older versions (screenshot `ssms-prompt-trust-server-certificate.png`):
   "Connection to `<server>` failed with error: '…'. Should TSDM add the 'Trust Server
   Certificate' setting to the connection to unblock the connection?" with a check box
   `Remember my selection for all connections imported from older versions`, a note that a
   self-signed certificate offers only limited protection, `Copy message`, `Yes`, `No`. TSDM has
   no imports, so it shows this prompt (without the check box) after the first certificate
   failure of a server that is not yet in the MRU list; `Yes` sets **Trust server certificate**
   and retries once. After `No` the prompt is not offered again for that server while the dialog
   stays open; later failures show only the error box, and the user can check **Trust server
   certificate** and press Connect to retry. `No` is the default and Escape button.
7. **Password expired / must change** (errors 18487, 18488, SQL Server Authentication only): instead
   of the error box, show a `Change Password` dialog with the explanation `The password for <login>
   on <server> has expired or must be changed. Enter a new password to continue connecting.`, the
   server message, a read-only `Login:`, masked `New password:` and `Confirm password:` (copy
   disabled, 128 characters at most) and `OK`/`Cancel`. OK stays disabled until a new password is
   entered; a different confirmation shows `The passwords do not match.` and keeps the dialog
   open. OK changes the password with the old one and retries the connection with the new one,
   which also replaces the Password box (and the keyring secret when Remember password is on).
   A rejected change (for example a password policy error) shows the standard error box headed
   `Cannot change the password for <login>.` and asks again. Cancel returns to the form with all
   values kept and focus in Password †.
8. Timeout: after Connection time-out seconds the attempt fails like any other error.
10. Captured error texts (version 22.12, MSG-CONNECT-NOSERVER, MSG-CONNECT-BADPWD): a
    non-existent server reports `A network-related or instance-specific error occurred while
    establishing a connection to SQL Server. The server was not found or was not accessible.
    Verify that the instance name is correct and that SQL Server is configured to allow remote
    connections. (provider: Named Pipes Provider, error: 40 - Could not open a connection to SQL
    Server) (Microsoft SQL Server, Error: 53)` after about 20 s, in a box titled `Error`; a login
    rejected after the session was established reports `A connection was successfully
    established with the server, but then an error occurred during the login process. …
    (Microsoft SQL Server, Error: 233)` followed by `Connection Id <guid> at <UTC time>`. TSDM
    words its own messages for TCP and Kerberos (no named pipes on Linux) but keeps the
    `(… Error: <n>)` suffix and the Connection Id line.
9. Cancel during an attempt aborts it within 1 s and re-enables the form.
11. **Strict refused by the server.** When Encryption is Strict, the TCP connection was
    established and the server closed the connection during the TDS 8.0 TLS handshake before
    certificate validation (for example SQL Server 2022 on Linux, versions before SQL Server 2022,
    or a server without a TDS 8.0-capable certificate), the DLG-002 error box (Connecting 5) shows
    a TSDM explanation as the heading detail while keeping the original provider message under
    **Additional information:** "The server closed the connection when the Strict (TDS 8.0)
    encrypted session started. The server may not support Strict encryption: SQL Server 2022 on
    Linux and versions before SQL Server 2022 don't, and the server must have a certificate
    configured for TDS 8.0. Choose Mandatory encryption, or ask the server administrator to enable
    Strict connections." † Certificate validation failures, timeouts and unreachable servers keep
    their existing messages. TSDM never falls back to Mandatory automatically; after OK the dialog
    keeps Encryption at Strict.

### Duplicate connections
Connecting Object Explorer to a server + login pair that is already connected selects the
existing node instead of adding a second one †.

### Persistence
`connections.json` stores, per MRU entry: server, auth method, login, database, encryption,
trust flag, host name in certificate, protocol, packet size, time-outs, color, Always Encrypted,
enclave attestation protocol and URL, additional
parameters. Passwords are stored only in the keyring.

## 8. Keyboard shortcuts
| Action | Shortcut |
| --- | --- |
| Connect | Enter |
| Cancel | Esc |
| Toggle Options | Alt+O |
| Field mnemonics | Alt+S Server name, Alt+A Authentication, Alt+L Login, Alt+P Password, Alt+M Remember, Alt+E Encryption, Alt+T Trust † |
| Next / previous tab | Ctrl+Tab / Ctrl+Shift+Tab |
| Remove MRU entry | Delete on highlighted drop-down item |

## 9. SQL it runs
After the login handshake, one batch gathers session facts used by the shell:

```sql
SELECT @@SPID AS spid,
       SUSER_SNAME() AS login_name,
       DB_NAME() AS database_name,
       SERVERPROPERTY('ServerName') AS server_name,
       SERVERPROPERTY('ProductVersion') AS product_version,
       SERVERPROPERTY('ProductLevel') AS product_level,
       SERVERPROPERTY('Edition') AS edition,
       SERVERPROPERTY('EngineEdition') AS engine_edition,
       IS_SRVROLEMEMBER('sysadmin') AS is_sysadmin;
```

`<Browse server...>` runs `SELECT name FROM sys.databases ORDER BY name;`.

Connection-level `SET` options are applied by QE-008, not here.

## 10. Linux adaptation
- **Windows Authentication → Kerberos** (decision of 16 Nov 2026). Method 1 is labeled
  `Kerberos Authentication`. It uses GSSAPI with the default credential cache (`KRB5CCNAME`),
  i.e. the ticket the user obtained with `kinit`. The read-only User name box shows the cache's
  default principal (`user@REALM`). With no valid ticket it shows `(no ticket)` and Connect fails
  fast with: "No Kerberos ticket found. Run `kinit user@REALM` in a terminal and try again." A
  link button `Refresh` re-reads the cache. The server name must be the host name that matches
  the service principal name `MSSQLSvc/<fqdn>:<port>`; when the SPN lookup fails the error text
  says so. TSDM never runs `kinit` itself.
- **Windows test builds** (not a supported platform). Method 1 is labeled `Windows Authentication`
  and signs in through SSPI with the signed-in Windows account; there is no ticket check. The
  read-only User name box shows the account (`DOMAIN\user`) and `Refresh` is hidden. A failed
  sign-in shows SqlClient's message, plus the SPN hint when the SPN cannot be used. (C-18)
- **Default method.** Because most Linux desktops are not domain-joined, the first-run default
  is SQL Server Authentication.
- **Entra MFA.** TSDM opens the
  system browser for sign-in (authorization code with PKCE on a loopback redirect) and falls
  back to device-code sign-in when no browser can be opened. The dialog shows the sign-in URL
  and code while waiting. Cancel stops the attempt and restores the form. With a user name, TSDM tries silent
  sign-in when exactly one cached account matches. Leaving the user name empty opens the account
  picker. Tokens are cached in the keyring when available (on Windows test builds, in a
  DPAPI-encrypted file), with a process-local cache otherwise.
  Help ▸ Clear Entra ID Token Cache deletes them. TSDM uses the F-14 public client by default.
  To use another tenant, set both `TSDM_ENTRA_CLIENT_ID` and `TSDM_ENTRA_TENANT`.
  Register `http://127.0.0.1/callback` as a desktop redirect, enable public-client flows for device code,
  and grant delegated Azure SQL Database `user_impersonation`. Integrated (OS-brokered) sign-in does not
  exist on Linux and is never listed.
- **Other Entra methods.** SqlClient handles Password, Service Principal, Managed Identity and Default.
  Password uses the legacy password flow and requires a tenant and account that allow it.
  Service Principal uses the application client ID and client secret. Managed Identity uses the
  host's system-assigned identity when the field is empty, or the supplied user-assigned identity
  client ID. Default uses the driver's Azure credential chain. Its optional user name configures
  the managed or workload identity client ID in that chain.
- **Remember password.** Uses the Secret Service API (libsecret). If no keyring service is
  running, the check box is disabled with tooltip "No keyring service available"; passwords are
  never written to disk in plain text.
  Windows test builds (not a supported platform) keep the password in the Windows Credential
  Manager instead, as a generic credential named
  `TSDM/ConnectionPassword/<authentication>/<server>/<login>` with each part URI-escaped. (C-17)
- **Protocols.** Only TCP. A server name starting with `np:` or `lpc:` is rejected with
  "Named pipes and shared memory are not available on this platform."
- **Certificates.** Validation uses the system trust store (`/etc/ssl/certs`).

## 11. Acceptance criteria
- [ ] The collapsed dialog shows Server type (disabled), Server name, Authentication, Login, Password, Remember password, Encryption, Trust server certificate, Host name in certificate, and the buttons Connect, Cancel, Help, Options >>.
- [ ] Options >> reveals four tabs named Login, Connection Properties, Always Encrypted, Additional Connection Parameters; the button text becomes `Options <<`.
- [ ] Encryption defaults to Mandatory and offers exactly Optional, Mandatory, Strict (SQL Server 2022 and Azure SQL).
- [ ] Selecting Strict unchecks and disables Trust server certificate.
- [ ] With SQL Server Authentication, an empty Login blocks Connect with an inline message.
- [ ] A successful connection adds the server to the top of the Server name drop-down; reopening the dialog pre-fills it.
- [ ] Pressing Delete on a highlighted MRU entry removes it permanently.
- [ ] Remember password stores the password in the keyring and pre-fills it next time; the settings file contains no password.
- [ ] Connecting to a server with a self-signed certificate and trust off shows the certificate error; enabling Trust server certificate and retrying succeeds.
- [ ] Wrong password shows `Cannot connect to <server>.` with the provider's login-failed message, and the dialog keeps all values.
- [ ] Cancel during "Connecting..." aborts within 1 second and re-enables the form.
- [ ] Connection time-out 5 against an unreachable host fails after about 5 seconds.
- [ ] `ApplicationIntent=ReadOnly` typed on the last tab is applied to the connection.
- [ ] Choosing a custom color makes query editors opened from that connection use it in their status bar.
- [ ] Reset All restores `<default>`, `<default>`, 4096, 30, 0 and unchecks the color.
- [ ] Kerberos Authentication with no ticket shows the `kinit` guidance instead of a generic failure; after `kinit`, Refresh shows the principal and Connect succeeds.
- [ ] The Authentication list contains Kerberos Authentication, SQL Server Authentication, Microsoft Entra MFA, Microsoft Entra Password, Microsoft Entra Service Principal, Microsoft Entra Managed Identity and Microsoft Entra Default in that order.
- [ ] Microsoft Entra MFA opens the system browser for sign-in and connects after sign-in completes.
- [ ] A connection error shows `Cannot connect to <server>.` with Additional information and the buttons Help, Copy message, Show details, OK.
- [ ] The dialog shows "TSDM" in the banner and no vendor branding.

## 12. Dependencies
SH-001. Used by OE-001, QE-005, P2-004.

## 13. Sources
- Reference captures (version 22.12): `docs/reference-captures/dialogs.md` D-CONNECT-CLASSIC, D-CONNECT-CLASSIC-COLLAPSED, D-CONNECT-CLASSIC-AUTH, D-CONNECT-CLASSIC-CONNPROPS, D-CONNECT-CLASSIC-AE, D-CONNECT-CLASSIC-ADDL, D-CONNECT-ENCRYPT, D-CONNECT-CONNECTING; `messages.md` MSG-CONNECT-NOSERVER, MSG-CONNECT-BADPWD; `options.md` Connection Dialog.
- https://learn.microsoft.com/ssms/f1-help/connect-to-server-login-page-database-engine
- https://learn.microsoft.com/ssms/f1-help/connect-to-server-connection-properties-page-database-engine
- https://learn.microsoft.com/ssms/f1-help/connect-to-server-always-encrypted-page-database-engine
- https://learn.microsoft.com/ssms/f1-help/connect-to-server-additional-connection-parameters-page-database-engine
- https://learn.microsoft.com/ssms/f1-help/f1-help-for-server-connections-sql-server-management-studio
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (field tables for both dialogs; screenshots `connect-to-sql-server-object-explorer-ssms20.png`, `connection-properties.png`)
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect (certificate error and trust prompt screenshots)
- https://learn.microsoft.com/ssms/object/connect-to-an-instance-from-object-explorer
- https://learn.microsoft.com/ssms/scripting/status-bar-database-engine-query-editor (custom color)
- https://learn.microsoft.com/ssms/release-notes-22 (newer dialog, MRU limits)
- Screenshots in `research/screenshots/`: `ssms-connection-error-certificate-chain.png`, `ssms-prompt-trust-server-certificate.png`.
