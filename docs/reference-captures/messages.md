# Reference captures: messages and prompts

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, on 2026-11-16. Screenshots are local only (`research/captures/`).

Note on language: the app UI was English, but Windows is pt-BR and the server login's default
language is Portuguese. Text supplied by the operating system therefore appears in Portuguese
inside otherwise English messages; such fragments are marked *(OS text, pt-BR)*.

## Common error box layout (connection errors)

```
+ Error ---------------------------------------------------- [x] +
| (X)  <message text, wrapped>                                    |
|      Additional information:                                    |
|      └> <inner message>                                         |
|-----------------------------------------------------------------|
| [?v] [copy] [details]                                    [ OK ] |
+-----------------------------------------------------------------+
```
- Title bar text: `Error`. Classic (non-themed) window frame with a close button only. ≈ 606×192.
- Icon: red circle with a white X, top left.
- `Additional information:` is bold; each inner message is on its own line prefixed by a small
  elbow arrow.
- Bottom left: three small icon buttons: help (question mark, with a drop-down arrow),
  copy message text (two pages), show technical details (page with red mark). Tooltips not read.
- Bottom right: `OK` (default).

### MSG-CONNECT-NOSERVER — connecting to a non-existent server
Screenshot: research/captures/MSG-CONNECT-NOSERVER.png (local only)
Server name `NO-SUCH-SERVER-TSDM`, Windows Authentication. The dialog showed `Connecting...`
for about 20 s, then:

- Title: `Error`
- Text: `A network-related or instance-specific error occurred while establishing a connection to SQL Server. The server was not found or was not accessible. Verify that the instance name is correct and that SQL Server is configured to allow remote connections. (provider: Named Pipes Provider, error: 40 - Could not open a connection to SQL Server) (Microsoft SQL Server, Error: 53)`
- Additional information: `O caminho da rede não foi encontrado` *(OS text, pt-BR; the English OS text is "The network path was not found")*
- Buttons: `OK`

After OK the Connect dialog is still open with the entered values.

### MSG-CONNECT-BADPWD — wrong password (SQL Server Authentication)
Screenshot: research/captures/MSG-CONNECT-BADPWD.png (local only)
Login `tsdm_capture_login` with a wrong password. The test server accepts Windows
authentication only, so the engine closed the login instead of returning error 18456; the
usual "Login failed for user" text could **not** be captured on this machine.

- Title: `Error`
- Text: `A connection was successfully established with the server, but then an error occurred during the login process. (provider: Shared Memory Provider, error: 0 - Não há processo no outro extremo do pipe.) (Microsoft SQL Server, Error: 233)` followed on a new line by `Connection Id 8fa776da-2fff-4458-b940-6d93a310e191 at 2026-11-16 17:03:37Z` (format: `Connection Id <guid> at <UTC yyyy-MM-dd HH:mm:ssZ>`)
- Additional information: `Não há processo no outro extremo do pipe` *(OS text, pt-BR; English: "No process is on the other end of the pipe")*
- Buttons: `OK`

## Prompts

### MSG-CLOSE-MODIFIED — closing a modified, never-saved query tab
Screenshot: research/captures/MSG-CLOSE-MODIFIED.png (local only)
Opened by the tab's close button on `SQLQuery1.sql*` after typing in it. Modern-style modal
dialog, about 427×314 px, no title bar text, a close (x) button at the top right.

```
+------------------------------------------- [x] +
|  Save changes to the following items?           |
|  +------------------------------------------+   |
|  | SQLQuery1.sql*                           |   |
|  |                                          |   |
|  +------------------------------------------+   |
|  [ Save ]      [ Don't Save ]      [ Cancel ]   |
+-------------------------------------------------+
```

- Heading (large text): `Save changes to the following items?`
- List box with one line per modified document: `SQLQuery1.sql*`
- Buttons, left to right: `Save` (default, accent color), `Don't Save`, `Cancel`.
- No icon.
- `Cancel` returns to the editor with the tab still open and modified.

The option behind this prompt is Query Execution > SQL Server > General >
`Prompt to save unsaved T-SQL query windows on close` (checked by default).
### MSG-ALWAYSON-DISABLED — expanding Always On High Availability when the feature is off
Screenshot: research/captures/MSG-ALWAYSON.png (local only; read on screen)
Shown when the node is expanded on an instance without Always On. Second style of error box:
- Title: `Microsoft SQL Server Management Studio`
- Icon: red circle with a white X.
- Text: `The Always On feature must be enabled for the server instance 'DESKTOP-9OIGKR1' before you can create an availability group on this instance. To enable Always On, open the SQL Server Configuration Manager, select SQL Server Services, right-click the SQL Server instance name, select Properties, and use the Always On Availability Groups tab of the SQL Server Properties dialog. (ObjectExplorer)`
- Bottom left: two links with icons, `Copy message` and `Show details`.
- Button: `OK`.
- After OK the node shows no expand box.

The message ends with the source component in parentheses `(ObjectExplorer)`.