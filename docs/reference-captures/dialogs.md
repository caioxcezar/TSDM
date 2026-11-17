# Reference captures: dialogs

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, 1920×1080 at 100% scaling, on 2026-11-16. Screenshots are local only
(`research/captures/`, not committed). Sizes are approximate physical pixels.

## Connect (modern connection dialog)

### D-CONNECT-HISTORY — Connect dialog, History tab (default)
Screenshot: research/captures/D-CONNECT-HISTORY.png (local only)
Opened by File ▸ Connect Object Explorer..., by the Object Explorer toolbar's plug button, and
at startup. Size ≈ 507×712. Title is drawn inside the client area as a large heading `Connect`;
the caption row has only a maximize button and a close button (no minimize, no icon).

```
+----------------------------------------------------------+
| Connect                                        [□] [x]   |
|  History   Browse                                   [◧]  |
|  [Type here to filter the list                   ] [...] |
|  v Favorites                                             |
|      No favorite connections                             |
|  v Recent Connections (2)                                |
|    |[db] DESKTOP-9OIGKR1, <default> (DESKTOP-..\VMUser)  |
|     [db] (localdb)\MSSQLLocalDB, <default> (..\VMUser)   |
|  ------------------------------------------------------  |
|  Connection Properties   Connection String               |
|   Server Name              [DESKTOP-9OIGKR1          v]  |
|   Authentication           [Windows Authentication   v]  |
|   User Name                [DESKTOP-9OIGKR1\VMUser    ]  |
|   Password                 [                          ]  |
|                            [ ] Remember Password         |
|   Database Name            [<default>                v]  |
|   Encrypt                  [Mandatory                v]  |
|                            [x] Trust Server Certificate  |
|   Host Name In Certificate [                          ]  |
|                                           [Advanced...]  |
|   Custom Properties -----------------------------------  |
|   Name                     [                          ]  |
|   Color                    [<default>     v] [Custom...] [swatch] |
|  ------------------------------------------------------  |
|  [Reset]                           [Connect]  [Cancel]   |
+----------------------------------------------------------+
```

| # | Control | Type | Label (exact) | Default | State | Notes |
|---|---------|------|---------------|---------|-------|-------|
| 1 | Upper tabs | tab strip | `History`, `Browse` | History | enabled | selected tab is underlined |
| 2 | Layout toggle | icon button | (half-filled square icon, top right) | | enabled | not activated during capture; tooltip not read |
| 3 | Filter box | text | placeholder `Type here to filter the list` | empty | enabled | |
| 4 | More | button | `...` | | enabled | opens menu D-CONNECT-MORE |
| 5 | Favorites | collapsible group | `Favorites` | expanded | | empty text: `No favorite connections` |
| 6 | Recent | collapsible group | `Recent Connections (2)` | expanded | | count in parentheses; rows are `<server>, <database> (<user>)` with a database-cylinder icon; the selected row has a vertical accent bar at its left |
| 7 | Lower tabs | tab strip | `Connection Properties`, `Connection String` | Connection Properties | enabled | |
| 8 | Server Name | editable combo | `Server Name` | last used server | enabled | text selected on open |
| 9 | Authentication | drop-down | `Authentication` | `Windows Authentication` | enabled | list: D-CONNECT-AUTH |
| 10 | User Name | text | `User Name` | `<machine>\<user>` | disabled with Windows Authentication | enabled and empty with SQL Server Authentication |
| 11 | Password | password box | `Password` | empty | disabled with Windows Authentication | masked with dots |
| 12 | Remember Password | check box | `Remember Password` | unchecked | disabled with Windows Authentication | |
| 13 | Database Name | editable combo | `Database Name` | `<default>` | enabled | |
| 14 | Encrypt | drop-down | `Encrypt` | `Mandatory` | enabled | list: D-CONNECT-ENCRYPT |
| 15 | Trust Server Certificate | check box | `Trust Server Certificate` | checked on this machine | enabled | |
| 16 | Host Name In Certificate | text | `Host Name In Certificate` | empty | enabled | capital `In` |
| 17 | Advanced | button | `Advanced...` | | enabled | opens D-CONNECT-ADVANCED |
| 18 | group header | label with rule | `Custom Properties` | | | |
| 19 | Name | text | `Name` | empty | enabled | |
| 20 | Color | drop-down | `Color` | `<default>` | enabled | list: D-CONNECT-COLOR |
| 21 | Custom | button | `Custom...` | | enabled | followed by a small square color swatch |
| 22 | Reset | button | `Reset` | | enabled | bottom left |
| 23 | Connect | default button | `Connect` | | enabled | dark filled (accent) button |
| 24 | Cancel | button | `Cancel` | | enabled | |

While connecting (D-CONNECT-CONNECTING): a spinner and the text `Connecting...` appear at the
bottom left in place of `Reset`, the `Connect` button is disabled, `Cancel` stays enabled.

### D-CONNECT-BROWSE — Connect dialog, Browse tab
Screenshot: research/captures/D-CONNECT-BROWSE.png (local only)
The filter box stays; the `...` button is not shown. Collapsed tree roots, in order:
`Local`, `Network`, `Azure`, `Fabric`, `Registered Servers`. (Not expanded during capture.)

### D-CONNECT-CONNSTR — Connect dialog, Connection String tab
Screenshot: research/captures/D-CONNECT-CONNSTR.png (local only)
| # | Control | Type | Label (exact) | Default | State |
|---|---------|------|---------------|---------|-------|
| 1 | caption | label | `Connection string (Note: Only ADO.NET connection strings are supported.)` | | |
| 2 | text | multi-line text box, ≈ 6 lines visible, wraps | | generated from the properties tab | enabled |
| 3 | Copy | button | `Copy` | | enabled |
| 4 | Paste | button | `Paste` | | enabled |
| 5 | Apply | button | `Apply` | | enabled |
| 6 | Reset | button | `Reset` | | enabled |

The `Custom Properties` group (Name, Color, Custom...) and the bottom buttons stay visible below.
Generated text for the default properties (one line, wrapped):
`Data Source=DESKTOP-9OIGKR1;Integrated Security=True;Persist Security Info=False;Pooling=False;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=True;Application Name="SQL Server Management Studio";Command Timeout=0`

### D-CONNECT-AUTH — Authentication list
Screenshot: research/captures/D-CONNECT-AUTH.png (local only)
1. `Windows Authentication`
2. `SQL Server Authentication`
3. `Microsoft Entra Password`
4. `Microsoft Entra Integrated`
5. `Microsoft Entra MFA`
6. `Microsoft Entra Managed Identity`
7. `Microsoft Entra Service Principal`
8. `Microsoft Entra Default`

D-CONNECT-SQLAUTH (research/captures/D-CONNECT-SQLAUTH.png): with `SQL Server Authentication`
selected, User Name, Password and Remember Password become enabled; User Name starts empty.

### D-CONNECT-ENCRYPT — Encrypt list
Screenshot: research/captures/D-CONNECT-ENCRYPT.png (local only)
1. `Mandatory`
2. `Optional`
3. `Strict (Minimum SQL 2022 or Azure SQL)`

### D-CONNECT-COLOR — Color list
Screenshot: research/captures/D-CONNECT-COLOR.png (local only)
`<default>`, `Red`, `Green`, `Blue`, `Yellow`, `Orange`.

### D-CONNECT-MORE — `...` menu next to the filter box
Screenshot: research/captures/D-CONNECT-MORE.png, D-CONNECT-MORE-SORT.png (local only)
| # | Label (exact) | Submenu | State | Notes |
|---|---------------|---------|-------|-------|
| 1 | Clear Favorite Connections | | enabled | |
| 2 | Clear Recent Connections | | enabled | |
| — | separator | | | |
| 3 | Sort By | ▶ `Date Added` (checked), `Name` | enabled | |
| — | separator | | | |
| 4 | Import... | | enabled | |
| 5 | Export... | | enabled | |

### D-CONNECT-RECENT-CTX — context menu of a Recent Connections row
Screenshot: research/captures/D-CONNECT-RECENT-CTX.png (local only)
| # | Label (exact) | Submenu | State |
|---|---------------|---------|-------|
| 1 | Pin | | enabled |
| 2 | Remove from History | | enabled |
| — | separator | | |
| 3 | Clear Favorite Connections | | enabled |
| 4 | Clear Recent Connections | | enabled |
| — | separator | | |
| 5 | Sort By | ▶ | enabled |
| — | separator | | |
| 6 | Import... | | enabled |
| 7 | Export... | | enabled |

### D-CONNECT-ADVANCED — Advanced Properties
Screenshot: research/captures/D-CONNECT-ADVANCED.png, D-CONNECT-ADVANCED-MAX.png (maximized, all rows) (local only)
Modal child of Connect, heading `Advanced Properties`, ≈ 490×595, maximize and close buttons,
vertical scroll bar, buttons `OK` (default, accent) and `Cancel` at the bottom right.
Two-column form; group headers are labels followed by a horizontal rule.

| Group | Label (exact) | Type | Default | State |
|-------|---------------|------|---------|-------|
| Common | Command Timeout | text | `0` | enabled |
| Common | Connect Timeout | text | `15` | enabled |
| Always Encrypted | Enable Always Encrypted | drop-down | `False` | enabled |
| Always Encrypted | Enable Secure Enclaves | drop-down | `False` | disabled |
| Always Encrypted | Attestation Protocol | drop-down | `None` | disabled |
| Always Encrypted | Enclave Attestation URL | text | empty | enabled (appearance) |
| Advanced | Multiple Active Result Sets | drop-down | `False` | enabled |
| Advanced | Network Library | drop-down | empty | enabled |
| Advanced | Packet Size | text | `8000` | enabled |
| Advanced | Transaction Binding | drop-down | `Implicit Unbind` | enabled |
| Advanced | Type System Version | text | `Latest` | enabled |
| Connection Resiliency | Connect Retry Count | text | `1` | enabled |
| Connection Resiliency | Connect Retry Interval | text | `10` | enabled |
| Context | Application Name | text | `SQL Server Management Studio` | enabled |
| Context | Workstation ID | text | empty | enabled |
| Initialization | Application Intent | drop-down | `ReadWrite` | enabled |
| Initialization | Current Language | text | empty | enabled |
| Replication | Replication | drop-down | `False` | enabled |
| Security | IP Address Preference | drop-down | `IP v4 First` | enabled |
| Security | Server Certificate | text | empty | enabled |
| Source | Attach DB File Name | text | empty | enabled |
| Source | Failover Partner | text | empty | enabled |
| Source | Failover Partner SPN | text | empty | enabled |
| Source | Multi Subnet Failover | drop-down | `False` | enabled |
| Source | Server SPN | text | empty | enabled |
| Source | Transparent Network IP Resolution | drop-down | `True` | enabled |
| Source | User Instance | drop-down | `False` | enabled |
