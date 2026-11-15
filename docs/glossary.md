# Glossary

| Term | Meaning |
| --- | --- |
| Reference app | The Windows database administration tool whose documented behavior TSDM follows. Never named in TSDM's UI. |
| Engine | A SQL Server–compatible database engine instance that TSDM connects to (on-premises, container, or cloud). |
| Instance | One running engine, addressed as `host`, `host,port` or `host\name`. |
| Shell | The main window frame: title bar, menus, toolbars, status bar and the docking system. |
| Tool window | A dockable panel such as Object Explorer or Properties. Can be docked, floated, auto-hidden or tabbed. |
| Document window | A tab in the central document well: a query editor, a designer, Object Explorer Details, a plan. |
| Document well | The central area that hosts document windows as tabs. |
| Tab group | A set of document tabs sharing one tab strip. The well can be split into horizontal or vertical groups. |
| Auto-hide | State where a tool window collapses to a labeled tab on a window edge and slides out on hover or click. |
| Object Explorer (OE) | Tool window showing a tree of servers and their objects. |
| Node | One item in the OE tree. A *folder node* groups objects; an *object node* represents one object. |
| Object Explorer Details (OED) | Document window listing the children of the selected OE node in a sortable grid, with multi-select. |
| Query editor | Document window with a T-SQL text editor on top and a results area below. |
| Batch | A group of statements sent to the engine together. Batches are split on the batch separator (default `GO`). |
| Batch separator | A client-side word, alone on a line, that ends a batch. Never sent to the engine. |
| Results pane | Lower half of a query editor; holds the Results, Messages and optional plan/statistics tabs. |
| Result set | One table of rows returned by a statement. A batch can return several. |
| Results to Grid / Text / File | The three result destinations selectable per editor. |
| SPID | Server process ID (session id) of a connection, shown in tab titles and the status bar. |
| MRU | Most-recently-used list (servers, files). |
| Script As | Generating T-SQL (CREATE, ALTER, DROP, SELECT…) for an existing object. |
| Scripter | TSDM component that turns catalog metadata into T-SQL text. |
| Task dialog | A modal or modeless dialog with a page list on the left and a page on the right, plus Script/Help buttons. See DLG-002. |
| Property grid | Two-column name/value list with collapsible categories and a description pane. |
| IntelliSense | Editor assistance: completion lists, quick info, parameter info, error squiggles, brace matching. |
| Metadata cache | Per-connection local copy of object names used by IntelliSense. |
| Template | A `.sql` file with `<name, type, default>` placeholders. |
| SQLCMD mode | Editor mode that interprets `:`-prefixed client commands and `$(variables)`. |
| Estimated plan | Query plan requested without running the statement. |
| Actual plan | Query plan returned together with execution, including runtime counts. |
| Catalog views | Engine metadata views in the `sys` schema (`sys.objects`, `sys.columns`, …). |
| System object | An object shipped with the engine (`is_ms_shipped = 1`) or one of the four system databases. |
| Login | Server-level principal. |
| User | Database-level principal, usually mapped to a login. |
| Kerberos / GSSAPI | Linux mechanism used for integrated (ticket-based) authentication. |
| Secret Service | The freedesktop.org keyring API (GNOME Keyring, KWallet) used to store passwords. |
| UNSPECIFIED | Marker for behavior the source documentation does not define. Always paired with a best guess and an `OQ-nnn` id. |
| † | Table marker with the same meaning as UNSPECIFIED. |
