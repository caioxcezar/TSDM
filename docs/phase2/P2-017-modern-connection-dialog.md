# P2-017 Modern connection dialog

## 1. ID & name
`P2-017` Modern connection dialog

## 2. Purpose
The version 22 default connection dialog: a history/browse list of saved connections on one side
and a single connection-properties form on the other, with favorites, custom names and colors,
and a connection-string view. TSDM Phase 1 uses the classic dialog (DLG-001); this spec adds the
modern one as a user-selectable alternative.

## 3. Phase / Priority
Phase 2. Priority: should.

## 4. Layout
Two layouts exist (screenshots `research/screenshots/horizontal-connection-dialog.png`,
`vertical-connection-dialog.png`, `Connection.gif`); a toggle button switches between them
(version 22.9 added the horizontal layout).

### Horizontal layout (≈ 840×530)
```
+-- Connect ------------------------------------------------------------- [□][X] +
| [History] Browse                      [▭] | [Connection Properties] Connection String |
| [Type here to filter the list      ] [...]|  Server Name        [.                  ▾] |
| ⌄ Favorites (3)                           |  Authentication     [SQL Server Authent. ▾] |
|   🛢 ToyStore - ., MaksToyStore (…)   📌  |  User Name          [                    ] |
|   🛢 WideWorldImporters - ., WideWor…     |  Password           [                    ] |
| ⌄ Recent Connections (6)                  |                     [ ] Remember Password    |
|   🛢 ToyStore - ., MaksToyStore (…)       |  Database Name      [MaksToyStore        ▾] |
|   🛢 QueryHintDemo - ., QueryHintDemo …   |  Encrypt            [Mandatory           ▾] |
|                                           |                     [x] Trust Server Certificate |
|                                           |  Host Name In Certificate [              ] |
|                                           |                              [ Advanced... ] |
|                                           |  Custom Properties ───────────────────────── |
|                                           |  Name               [ToyStore            ] |
|                                           |  Color              [<default>        ▾][Custom...][■] |
|                                           | ──────────────────────────────────────────── |
|                                           | [ Reset ]                 [ Connect ] [ Cancel ] |
+---------------------------------------------------------------------------------+
```

### Vertical layout (default; captured ≈ 507×712, D-CONNECT-HISTORY)
Heading `Connect` drawn inside the client area; maximize and close buttons only. TSDM draws this
row as the dialog's title bar (S-39): the heading on the left, Maximize/Restore Down and Close at
the top right, no native title bar; dragging the free space moves the dialog. With
`TSDM_NATIVE_TITLEBAR=1` the desktop's title bar returns and the heading stays in the client area. History/Browse
tabs, filter box and `...`, groups `Favorites` (empty text `No favorite connections`) and
`Recent Connections (<n>)`, then the `Connection Properties` / `Connection String` tabs and the
form, then `Reset` (left), `Connect` (accent), `Cancel`. There is no Help button in 22.12.
While connecting, a spinner and `Connecting...` replace `Reset` and Connect is disabled.

## 5. Controls

| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| History / Browse | tabs | `History`, `Browse` | History | History: saved connections. Browse (D-CONNECT-BROWSE) shows collapsed roots `Local`, `Network`, `Azure`, `Fabric`, `Registered Servers`; TSDM keeps `Local`, `Network` and `Registered Servers` (P2-004). |
| Filter | text | placeholder `Type here to filter the list` | empty | Filters both groups by any part of the entry text (version 22.9). |
| `...` | menu button | — | — | Captured (D-CONNECT-MORE): `Clear Favorite Connections`, `Clear Recent Connections`, ---, `Sort By ▸` (`Date Added` checked, `Name`), ---, `Import...`, `Export...`. |
| Layout toggle | icon button | — | horizontal | Switches horizontal/vertical layout; remembered. |
| Favorites (n) | collapsible group | `Favorites (<count>)` | expanded | Pinned entries. The pin button on hover pins/unpins an entry. |
| Recent Connections (n) | collapsible group | `Recent Connections (<count>)` | expanded | Most recent first. Entry text: `<custom name or server> - <server>, <database or <default>> (<user>)`. Up to 60 recent and favorite entries (version 22.9). Selecting fills the form; double-click connects. |
| Connection Properties / Connection String | tabs | same | Connection Properties | Connection String (D-CONNECT-CONNSTR): caption `Connection string (Note: Only ADO.NET connection strings are supported.)`, an editable multi-line box with the generated string (`Data Source=…;Integrated Security=True;Persist Security Info=False;Pooling=False;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=True;Application Name="…";Command Timeout=0`), and buttons `Copy`, `Paste`, `Apply`, `Reset`. Passwords are masked. |
| Server Name | editable combo | `Server Name` | last used | Same rules as DLG-001. |
| Authentication | drop-down | `Authentication` | last used | Same list and rules as DLG-001. |
| User Name | text | `User Name` | — | Enabled per authentication. |
| Password | password | `Password` | — | Enabled per authentication. |
| Remember Password | check | `Remember Password` | off | Keyring, as DLG-001. |
| Database Name | editable combo | `Database Name` | `<default>` | Drop-down lists databases after a successful probe connection. |
| Encrypt | drop-down | `Encrypt` | `Mandatory` | `Mandatory`, `Optional`, `Strict (Minimum SQL 2022 or Azure SQL)`. |
| Trust Server Certificate | check | same | off | As DLG-001. |
| Host Name In Certificate | text | same | empty | In the default view since version 22.9. |
| Advanced... | button | `Advanced...` | — | Opens `Advanced Properties` (D-CONNECT-ADVANCED): a two-column form with groups Common (Command Timeout 0, Connect Timeout 15), Always Encrypted, Advanced (Multiple Active Result Sets False, Network Library, Packet Size 8000, Transaction Binding Implicit Unbind, Type System Version Latest), Connection Resiliency (Connect Retry Count 1, Connect Retry Interval 10), Context (Application Name, Workstation ID), Initialization (Application Intent ReadWrite, Current Language), Replication, Security (IP Address Preference IP v4 First, Server Certificate), Source (Attach DB File Name, Failover Partner, Failover Partner SPN, Multi Subnet Failover False, Server SPN, Transparent Network IP Resolution True, User Instance False); `OK` / `Cancel`. TSDM keeps the groups its driver supports. Advanced values carry over to later connections (version 22.3). |
| Name | text | `Name` (Custom Properties) | empty | Display name used in Object Explorer and in history. Cleared automatically when server, authentication, user or database changes (version 22.5). |
| Color | drop-down + `Custom...` + swatch | `Color` | `<default>` | `<default>`, `Red`, `Green`, `Blue`, `Yellow`, `Orange` (captured, D-CONNECT-COLOR), or a custom color. Sets the query status bar color (QE-007). |
| Reset | button | `Reset` | — | Clears the form fields (version 22.0). |
| Connect / Cancel | buttons | same | — | As DLG-001. Connect is the accent-colored default button. |

## 6. Menus & context menus
History entry right-click (D-CONNECT-RECENT-CTX): `Pin`, `Remove from History`, ---, `Clear Favorite
Connections`, `Clear Recent Connections`, ---, `Sort By ▸`, ---, `Import...`, `Export...`.

## 7. Behavior
1. The dialog used is chosen in DLG-010 ▸ Environment ▸ Connection Dialog: `Modern` or
   `Classic` (setting `Connection Experience` on the top-level `Connection Dialog` options page;
default Modern, as in the reference). Classic opens DLG-001.
2. Option "Automatically select the most recent connection" (version 22.4, default on) preselects
   the newest history entry.
3. Connecting follows DLG-001 §7 (validation, progress, errors, certificate prompt).
4. History and favorites share storage with the classic dialog's MRU list, so switching dialogs
   keeps the history. Each entry is identified by its server, authentication method, database,
   and user. A successful connection updates the matching entry or adds a new recent entry.
   Pinning, unpinning, and removing an entry apply to that connection.
5. Import/Export writes a JSON file without passwords.

## 8. Keyboard shortcuts
Enter = Connect, Esc = Cancel, Ctrl+F = focus filter †, Delete = remove the selected history
entry.

## 9. SQL it runs
As DLG-001 §9; the Database Name list runs `SELECT name FROM sys.databases ORDER BY name;` on a
probe connection.

## 10. Linux adaptation
Same as DLG-001 §10. Network browsing uses only what Linux can discover (the engine's browser
service over UDP 1434); cloud subscription browsing is out of scope.

## 11. Acceptance criteria
- [ ] With the setting on Modern, every Connect command opens this dialog instead of DLG-001.
- [ ] Successful connections appear under Recent Connections with the documented entry text; pinning moves an entry to Favorites.
- [ ] Typing in the filter narrows both groups.
- [ ] Selecting an entry fills the form; double-clicking connects.
- [ ] The Connection String tab shows the string with the password masked.
- [ ] Choosing Color = Red gives the query status bar of editors from this connection a red background.
- [ ] Changing the server clears the custom Name.
- [ ] Reset clears the form.
- [ ] The layout toggle switches between horizontal and vertical layouts and is remembered.

## 12. Dependencies
DLG-001, DLG-010, QE-007, P2-004.

## 13. Sources
- Reference captures (version 22.12, 2026-11-16): `docs/reference-captures/dialogs.md` D-CONNECT-HISTORY, D-CONNECT-BROWSE, D-CONNECT-CONNSTR, D-CONNECT-AUTH, D-CONNECT-ENCRYPT, D-CONNECT-COLOR, D-CONNECT-MORE, D-CONNECT-RECENT-CTX, D-CONNECT-ADVANCED; `options.md` Connection Dialog.
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (modern dialog field table)
- https://learn.microsoft.com/ssms/release-notes-22 (layouts, filter, 60 entries, import/export, Reset, custom name, connection string masking)
- Screenshots in `research/screenshots/`: `horizontal-connection-dialog.png`, `vertical-connection-dialog.png`, `Connection.gif`, `Anonymized connection dialog reset button GIF.gif`.
