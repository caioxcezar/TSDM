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

### Vertical layout (≈ 615×750)
History/Browse list on top (title `Recent Connections`; empty state `No connection history to
display.`), the same properties form below, buttons `Connect`, `Cancel`, `Help` (`Reset` at the
bottom-left in later builds).

## 5. Controls

| Control | Type | Label | Default | Behavior |
| --- | --- | --- | --- | --- |
| History / Browse | tabs | `History`, `Browse` | History | History: saved connections. Browse: servers found on the local network and (in the reference) cloud subscriptions; TSDM Browse lists Registered Servers (P2-004) and servers announced on the network †. |
| Filter | text | placeholder `Type here to filter the list` | empty | Filters both groups by any part of the entry text (version 22.9). |
| `...` | menu button | — | — | Import connections..., Export connections... (version 22.9), Clear history †. |
| Layout toggle | icon button | — | horizontal | Switches horizontal/vertical layout; remembered. |
| Favorites (n) | collapsible group | `Favorites (<count>)` | expanded | Pinned entries. The pin button on hover pins/unpins an entry. |
| Recent Connections (n) | collapsible group | `Recent Connections (<count>)` | expanded | Most recent first. Entry text: `<custom name or server> - <server>, <database or <default>> (<user>)`. Up to 60 recent and favorite entries (version 22.9). Selecting fills the form; double-click connects. |
| Connection Properties / Connection String | tabs | same | Connection Properties | Connection String shows the equivalent connection string read-only, with the password masked (version 22.6). |
| Server Name | editable combo | `Server Name` | last used | Same rules as DLG-001. |
| Authentication | drop-down | `Authentication` | last used | Same list and rules as DLG-001. |
| User Name | text | `User Name` | — | Enabled per authentication. |
| Password | password | `Password` | — | Enabled per authentication. |
| Remember Password | check | `Remember Password` | off | Keyring, as DLG-001. |
| Database Name | editable combo | `Database Name` | `<default>` | Drop-down lists databases after a successful probe connection. |
| Encrypt | drop-down | `Encrypt` | `Mandatory` | Optional / Mandatory / Strict. |
| Trust Server Certificate | check | same | off | As DLG-001. |
| Host Name In Certificate | text | same | empty | In the default view since version 22.9. |
| Advanced... | button | `Advanced...` | — | Opens a property grid of all connection properties (timeouts, application intent, network protocol, packet size, application name, additional keywords). Advanced values carry over to later connections (version 22.3). |
| Name | text | `Name` (Custom Properties) | empty | Display name used in Object Explorer and in history. Cleared automatically when server, authentication, user or database changes (version 22.5). |
| Color | drop-down + `Custom...` + swatch | `Color` | `<default>` | `<default>`, Red, Green, Blue, Yellow, Orange (documented), or a custom color. Sets the query status bar color (QE-007). |
| Reset | button | `Reset` | — | Clears the form fields (version 22.0). |
| Connect / Cancel / Help | buttons | same | — | As DLG-001. |

## 6. Menus & context menus
History entry right-click †: `Connect`, `Pin to Favorites` / `Unpin`, `Edit name`, `Remove`.

## 7. Behavior
1. The dialog used is chosen in DLG-010 ▸ Environment ▸ Connection Dialog: `Modern` or
   `Classic` (version 22 setting). TSDM default: Classic.
2. Option "Automatically select the most recent connection" (version 22.4, default on) preselects
   the newest history entry.
3. Connecting follows DLG-001 §7 (validation, progress, errors, certificate prompt).
4. History and favorites share storage with the classic dialog's MRU list, so switching dialogs
   keeps the history.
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
- https://learn.microsoft.com/ssms/quickstarts/ssms-connect-query-sql-server (modern dialog field table)
- https://learn.microsoft.com/ssms/release-notes-22 (layouts, filter, 60 entries, import/export, Reset, custom name, connection string masking)
- Screenshots in `research/screenshots/`: `horizontal-connection-dialog.png`, `vertical-connection-dialog.png`, `Connection.gif`, `Anonymized connection dialog reset button GIF.gif`.
