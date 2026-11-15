# DLG-001 Connect to Server

## 1. ID & name
`DLG-001` Connect to Server dialog

## 2. Purpose
Collects everything needed to open a connection to an engine instance: server, authentication,
encryption, and optional connection properties. Used by Object Explorer, query editors, Change
Connection and (phase 2) server registration.

## 3. Phase / Priority
Phase 1. Priority: must for the Login tab with SQL login authentication, encryption, MRU, and
the Connection Properties tab. Should for Kerberos and Additional Connection Parameters. Could
for Entra methods and the Always Encrypted tab.

## 4. Layout
Modal dialog, fixed width 480 px. Collapsed height 330 px (no tab strip, Login fields only);
expanded height 520 px (tab strip visible). The banner area at the top shows the text **TSDM**
in large type and a subtitle "Database Engine" on a plain band, in place of the reference app's
product banner.

Version 22 of the reference app ships two dialogs: a newer one (sections for recent, browse and
manual entry, plus a color field) that is its default, and the classic one specified here. The
snapshot documents the classic dialog field by field; the newer one is known only from the
quickstart table. TSDM implements the classic layout and adds the newer dialog's **Database** and
**Color** conveniences on the Connection Properties tab, where the classic dialog already has
them. `UNSPECIFIED (OQ-007)`.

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
|   Protocol:   [None                                              ▾]      |
|   URL:        [                                                   ]      |
```

### Additional Connection Parameters tab
```
| Enter additional connection string parameters (will be sent in clear    |
| text):                                                                   |
| +----------------------------------------------------------------------+ |
| | ApplicationIntent=ReadOnly;MultiSubnetFailover=True                  | |  multi-line text box
| +----------------------------------------------------------------------+ |
| Note: these values override the selections on the other tabs.            |
```

## 5. Controls

### Login tab
| Control | Type | Label | Default | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Server type | drop-down | `Server type:` | `Database Engine` | never (single value) | Kept for layout parity; read-only. |
| Server name | editable combo | `Server name:` | last used server | always | Free text. Drop-down lists MRU servers (max 20 †; the newer reference dialog keeps up to 60), most recent first, then `<Browse for more...>` † (hidden in phase 1). Accepted forms: `host`, `host,port`, `host\instance`, `tcp:host,port`, IPv4/IPv6 literal. Hovering an MRU entry and pressing Delete removes it (documented). |
| Authentication | drop-down | `Authentication:` | last used for this server, else `SQL Server Authentication` (Linux adaptation; the reference default is Windows Authentication) | always | Values in order: see table below. Changing it shows/hides and enables/disables the fields under it. |
| User name / Login | editable combo | `Login:` for SQL authentication, `User name:` otherwise | last login used for this server | per auth table | Drop-down lists logins previously used with this server. |
| Password | password box | `Password:` | empty, or filled from the keyring if remembered | per auth table | Masked. Never shown in plain text anywhere. |
| Remember password | check box | `Remember password` | off | Password enabled | When checked and the connection succeeds, the password is stored in the keyring keyed by server + auth + login. Unchecking and connecting deletes the stored secret. |
| Encryption | drop-down | `Encryption:` | `Mandatory` | always | Values: `Optional`, `Mandatory`, `Strict (SQL Server 2022 and Azure SQL)`. The reference documents Mandatory as its default since version 20. |
| Trust server certificate | check box | `Trust server certificate` | off | Encryption ≠ Strict | When on, the server certificate chain is not validated. Forced off and disabled under Strict. |
| Host name in certificate | text box | `Host name in certificate:` | empty | Encryption ≠ Optional and Trust server certificate off † | Expected certificate CN/SAN when it differs from the server name (DNS alias). Empty = must match server name. |
| Connect | default button | `Connect` | — | Server name not empty | Starts the connection attempt. |
| Cancel | button | `Cancel` | — | always | Closes without connecting; during an attempt it aborts the attempt and keeps the dialog open. |
| Help | button | `Help` | — | always | Opens online help for this dialog. |
| Options | button | `Options >>` / `Options <<` | collapsed | always | Expands/collapses the tab strip. Collapsing returns to the Login tab. State persists. |

Authentication values and field rules:

| # | Value (label) | Login/User name | Password | Remember | Phase 1 |
| --- | --- | --- | --- | --- | --- |
| 1 | `Kerberos Authentication` (replaces "Windows Authentication") | read-only, shows current principal from the ticket cache, or `(no ticket)` | disabled | disabled | should |
| 2 | `SQL Server Authentication` | editable, required | editable | enabled | must |
| 3 | `Microsoft Entra MFA` | editable, optional hint | disabled | disabled | could |
| 4 | `Microsoft Entra Password` | editable, required | editable | enabled | could |
| 5 | `Microsoft Entra Integrated` | — not offered on Linux — | | | no |
| 6 | `Microsoft Entra Service Principal` | label `User name:` holds the client id | holds the secret | enabled | could |
| 7 | `Microsoft Entra Managed Identity` | label changes to `User assigned identity:`; optional | disabled | disabled | could |
| 8 | `Microsoft Entra Default` | editable, optional | disabled | disabled | could |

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
| Protocol | drop-down | `Protocol:` | `None` | enclaves on. Values: `None`, `Host Guardian Service`, `Microsoft Azure Attestation`. |
| URL | text box | `URL:` | empty | Protocol ≠ None |

### Additional Connection Parameters tab
| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| Parameters | multi-line text | (caption above) | empty | `key=value` pairs separated by `;`. Applied last; they override the other tabs. Never store secrets here; a `Password=`/`PWD=` key is rejected with "Enter the password on the Login tab." † |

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
3. Selecting an MRU server restores the auth, login, encryption, trust and connection properties
   last used with it.
4. Focus starts in Server name with its text selected; if a server is pre-filled and the auth
   needs a password that is empty, focus starts in Password.

### Connecting
1. Validate: Server name required; Login required for methods that need it. Invalid → inline
   message under the field and focus moves there; no server call.
2. All inputs are disabled, Connect is replaced by a progress label "Connecting..." † and Cancel
   stays enabled.
3. Build connection properties from the tabs, then apply Additional Connection Parameters.
4. Success: store MRU entry and optional secret, close the dialog, hand the connection to the
   caller (OE adds a server node; an editor attaches).
5. Failure: show an error box titled `Connect to Server` with text
   `Cannot connect to <server>.` and an "Additional information" section containing the provider
   message, error number, severity, state. Buttons: OK, and a "Show details" expander with a
   copy button †. After OK the dialog is active again with all values kept; focus goes to
   Password for login failures (error 18456), otherwise to Server name.
6. **Untrusted certificate.** When encryption is Mandatory, trust is off and validation fails
   (self-signed certificate), the error box explains that the certificate chain was issued by an
   authority that is not trusted and that the user can enable **Trust server certificate** or
   install the certificate. The reference shows this exact situation in its quickstart. TSDM
   adds a button `Trust and connect` † that sets the check box and retries once.
7. **Password expired / must change** (errors 18487, 18488): show a Change Password dialog (new
   password, confirm) and retry with the new password †.
8. Timeout: after Connection time-out seconds the attempt fails like any other error.
9. Cancel during an attempt aborts it within 1 s and re-enables the form.

### Duplicate connections
Connecting Object Explorer to a server + login pair that is already connected selects the
existing node instead of adding a second one †.

### Persistence
`connections.json` stores, per MRU entry: server, auth method, login, database, encryption,
trust flag, host name in certificate, protocol, packet size, time-outs, color, additional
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
- **Windows Authentication → Kerberos.** Method 1 is labeled `Kerberos Authentication`. It uses
  GSSAPI with the default credential cache (`KRB5CCNAME`). The read-only User name box shows the
  cache's default principal (`user@REALM`). With no valid ticket it shows `(no ticket)` and
  Connect fails fast with: "No Kerberos ticket found. Run `kinit user@REALM` in a terminal and
  try again." A link button `Refresh` † re-reads the cache. The server name must be the FQDN that
  matches the service principal name; the error text says so when the SPN lookup fails.
  `UNSPECIFIED (OQ-008)`.
- **Default method.** Because most Linux desktops are not domain-joined, the first-run default
  is SQL Server Authentication.
- **Entra.** Integrated (OS-brokered) sign-in does not exist on Linux and is not listed. MFA
  opens the system browser for interactive sign-in (authorization code with PKCE on a loopback
  redirect) and falls back to device code when no browser can be opened. Default uses the
  environment/CLI credential chain. `UNSPECIFIED (OQ-009)`.
- **Remember password.** Uses the Secret Service API (libsecret). If no keyring service is
  running, the check box is disabled with tooltip "No keyring service available"; passwords are
  never written to disk in plain text.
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
- [ ] Kerberos Authentication with no ticket shows the `kinit` guidance instead of a generic failure.
- [ ] The dialog shows "TSDM" in the banner and no vendor branding.

## 12. Dependencies
SH-001. Used by OE-001, QE-005, P2-004.

## 13. Sources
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
