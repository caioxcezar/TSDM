# Reference captures: menus

Facts transcribed from the running reference app, version 22.12 (build 22.12.12405.243), English
(United States) UI, 1920×1080 at 100% scaling, on 2026-11-16. Screenshots are local only
(`research/captures/`, not committed).

Conventions: `▶` = opens a submenu; `State` is as captured in the stated context; a check mark
is noted in `Notes`. Menus were opened with the mouse, so access-key underlines were not shown
unless a row says otherwise. Suffix `-NC` = context "not connected, no document open";
suffix `-QE` = context "connected, query editor active".

Menu bar, context NC (left to right): `File  Edit  View  Git  Tools  Extensions  Window  Help`,
then a `Search` box with a drop-down arrow. Right side of the title row: `Sign in`.
There is no Query or Project menu in this context.

## Context NC: not connected, no document open

### M-FILE-NC — File menu
Screenshot: research/captures/M-FILE-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Connect Object Explorer... | | | enabled | icon: plug |
| 2 | Disconnect Object Explorer | | | disabled | icon: plug with x |
| — | separator | | | | |
| 3 | New | | ▶ M-FILE-NEW-NC | enabled | |
| 4 | Open | | ▶ M-FILE-OPEN-NC | enabled | |
| 5 | Clone Repository... | | | enabled | icon: repository; no separator above it |
| — | separator | | | | |
| 6 | Close | | | disabled | |
| 7 | Close Solution | | | disabled | icon |
| — | separator | | | | |
| 8 | Save | Ctrl+S | | disabled | label has no document name in this context |
| 9 | Save As... | | | disabled | |
| 10 | Save All | Ctrl+Shift+S | | enabled | icon: stacked disks |
| — | separator | | | | |
| 11 | Page Setup... | | | disabled | |
| 12 | Print... | | | disabled | no shortcut shown |
| — | separator | | | | |
| 13 | Account Settings... | | | enabled | |
| — | separator | | | | |
| 14 | Exit | Alt+F4 | | enabled | |

No Recent Files / Recent Projects entries were present in this context.

### M-FILE-NEW-NC — File ▸ New
Screenshot: research/captures/M-FILE-NEW-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Project/Solution... | Ctrl+Shift+N | | enabled | icon |
| 2 | Repository... | | | enabled | icon |
| — | separator | | | | |
| 3 | File... | Ctrl+Alt+N | | enabled | icon |
| — | separator | | | | |
| 4 | Query with Current Connection | Ctrl+N | | enabled | icon: query document |
| 5 | Database Engine Query | | | enabled | icon |
| 6 | Analysis Services DAX Query | | | enabled | icon |
| — | separator | | | | |
| 7 | Policy | | | enabled | no ellipsis |

### M-FILE-OPEN-NC — File ▸ Open
Screenshot: research/captures/M-FILE-OPEN-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Project/Solution... | Ctrl+Shift+O | | enabled | icon |
| 2 | Merge Extended Event Files... | | | enabled | |
| 3 | Merge Audit Files... | | | enabled | |
| — | separator | | | | |
| 4 | Folder... | Ctrl+Shift+Alt+O | | enabled | icon: folder |
| 5 | Workspace... | | | enabled | icon: folder |
| — | separator | | | | |
| 6 | Analysis Services Database... | | | enabled | icon: cube |
| — | separator | | | | |
| 7 | File... | Ctrl+O | | enabled | icon: document |
| — | separator | | | | |
| 8 | File with New Connection... | | | enabled | icon: plug |
| 9 | File Disconnected... | | | enabled | icon: plug with x |
| — | separator | | | | |
| 10 | Policy | | | enabled | no ellipsis |

### M-EDIT-NC — Edit menu
Screenshot: research/captures/M-EDIT-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Go To | | ▶ M-EDIT-GOTO-NC | enabled | |
| 2 | Find and Replace | | ▶ M-EDIT-FIND-NC | enabled | |
| — | separator | | | | |
| 3 | Undo | Ctrl+Z | | disabled | |
| 4 | Redo | Ctrl+Y | | disabled | |
| 5 | Undo Last Global Action | | | disabled | |
| 6 | Redo Last Global Action | | | disabled | |
| — | separator | | | | |
| 7 | Cut | Ctrl+X | | disabled | |
| 8 | Copy | Ctrl+C | | disabled | |
| 9 | Paste | Ctrl+V | | disabled | |
| 10 | Delete | Del | | disabled | |
| — | separator | | | | |
| 11 | Select All | Ctrl+A | | disabled | |
| — | separator | | | | |
| 12 | Bookmarks | | ▶ M-EDIT-BOOKMARKS-NC | enabled | |

### M-EDIT-GOTO-NC — Edit ▸ Go To
Screenshot: research/captures/M-EDIT-GOTO-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Go To... | Ctrl+G | | disabled | |
| 2 | Go To Text... | Shift+Alt+F | | enabled | |
| 3 | Go To All... | Ctrl+T | | enabled | icon: magnifier |
| 4 | Go To File... | Ctrl+Shift+T | | enabled | |
| 5 | Go To Recent File... | Ctrl+1, Ctrl+R | | enabled | |
| 6 | Go To Type... | Ctrl+1, Ctrl+T | | enabled | |
| 7 | Go To Member... | Alt+] | | enabled | shortcut text as shown: `Alt+]` (may be `Alt+\`; verify in O-KEYBOARD) |
| 8 | Go To Symbol... | Ctrl+1, Ctrl+S | | enabled | |
| — | separator | | | | |
| 9 | Go To Last Edit Location | Ctrl+Shift+Bkspce | | disabled | shortcut text exactly `Ctrl+Shift+Bkspce` |

### M-EDIT-FIND-NC — Edit ▸ Find and Replace
Screenshot: research/captures/M-EDIT-FIND-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Quick Find | Ctrl+F | | enabled | icon |
| 2 | Quick Replace | Ctrl+H | | enabled | icon |
| 3 | Find in Files | | | enabled | icon; no shortcut shown |
| 4 | Replace in Files | Ctrl+Shift+H | | enabled | icon |

### M-EDIT-BOOKMARKS-NC — Edit ▸ Bookmarks
Screenshot: research/captures/M-EDIT-BOOKMARKS-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Toggle Bookmark | | | disabled | no shortcut shown in this context |
| 2 | Enable All Bookmarks | | | disabled | |
| 3 | Enable Bookmark | | | disabled | |
| 4 | Previous Bookmark | Ctrl+K, Ctrl+P | | disabled | |
| 5 | Next Bookmark | Ctrl+K, Ctrl+N | | disabled | |
| 6 | Clear Bookmarks | | | disabled | |
| — | separator | | | | |
| 7 | Previous Bookmark In Folder | Ctrl+Shift+K, Ctrl+Shift+P | | disabled | |
| 8 | Next Bookmark In Folder | Ctrl+Shift+K, Ctrl+Shift+N | | disabled | |
| — | separator | | | | |
| 9 | Previous Bookmark In Document | | | disabled | |
| 10 | Next Bookmark In Document | | | disabled | |
| 11 | Clear All Bookmarks In Document | | | disabled | |

### M-VIEW-NC — View menu
Screenshot: research/captures/M-VIEW-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Object Explorer | F8 | | enabled | icon |
| 2 | Object Explorer Details | F7 | | enabled | icon: wrench |
| 3 | Registered Servers | Ctrl+Alt+G | | enabled | icon |
| 4 | Template Explorer | Ctrl+Alt+T | | enabled | icon |
| — | separator | | | | |
| 5 | Solution Explorer | Ctrl+Alt+L | | enabled | icon |
| 6 | Git Changes | Ctrl+0, Ctrl+G | | enabled | icon |
| 7 | Git Repository | Ctrl+0, Ctrl+R | | enabled | icon |
| 8 | Team Explorer | Ctrl+\, Ctrl+M | | enabled | icon; first chord key read as `Ctrl+\` (glyph is small; verify in O-KEYBOARD) |
| 9 | GitHub Copilot Chat | Ctrl+\, C | | enabled | icon |
| — | separator | | | | |
| 10 | Bookmarks | Ctrl+K, Ctrl+W | | enabled | icon; label is `Bookmarks`, not `Bookmark Window` |
| — | separator | | | | |
| 11 | Error List | Ctrl+\, E | | enabled | icon |
| 12 | Output | Ctrl+Alt+O | | enabled | icon |
| 13 | Notifications | Ctrl+\, Ctrl+N | | enabled | icon: bell |
| 14 | Terminal | Ctrl+` | | enabled | icon |
| 15 | Other Windows | | ▶ M-VIEW-OTHER-NC | enabled | |
| — | separator | | | | |
| 16 | Presenter Mode | | ▶ M-VIEW-PRESENTER-NC | enabled | |
| 17 | Toolbars | | ▶ M-VIEW-TOOLBARS-NC | enabled | |
| 18 | Full Screen | Shift+Alt+Enter | | enabled | icon |
| 19 | All Windows | Shift+Alt+M | | disabled | icon |
| — | separator | | | | |
| 20 | Navigate Backward | Ctrl+- | | disabled | icon |
| 21 | Navigate Forward | Ctrl+Shift+- | | disabled | icon |
| — | separator | | | | |
| 22 | Properties Window | F4 | | enabled | icon: wrench |
| — | separator | | | | |
| 23 | Refresh | F5 | | disabled | icon |

No "Find Results" entry is present in this menu.

### M-VIEW-OTHER-NC — View ▸ Other Windows
Screenshot: research/captures/M-VIEW-OTHER-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Package Manager Console | | | enabled | icon |
| 2 | C# Interactive | | | enabled | |
| — | separator | | | | |
| 3 | Code Metrics | | | enabled | icon |

### M-VIEW-PRESENTER-NC — View ▸ Presenter Mode
Screenshot: research/captures/M-VIEW-PRESENTER-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Toggle Presenter Mode | Ctrl+Shift+F5 | | enabled | icon |
| 2 | Edit Presenter Mode Settings | | | enabled | icon: pencil |
| 3 | Restore Default Font Settings | | | enabled | icon |

### M-VIEW-TOOLBARS-NC — View ▸ Toolbars
Screenshot: research/captures/M-VIEW-TOOLBARS-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Build | | | enabled | unchecked |
| 2 | Compare Files | | | enabled | unchecked |
| 3 | Database Diagram | | | enabled | unchecked |
| 4 | Extended Events | | | enabled | unchecked |
| 5 | Layout | | | enabled | unchecked |
| 6 | Query Designer | | | enabled | unchecked |
| 7 | Source Control | | | enabled | unchecked |
| 8 | Source Control - Team Foundation | | | enabled | unchecked |
| 9 | SQL Editor | | | enabled | **checked** |
| 10 | SQL Server Analysis Services Editors | | | enabled | unchecked |
| 11 | Standard | | | enabled | **checked** |
| 12 | Table Designer | | | enabled | unchecked |
| 13 | Text Editor | | | enabled | unchecked |
| 14 | View Designer | | | enabled | unchecked |
| 15 | XML Editor | | | enabled | unchecked |
| — | separator | | | | |
| 16 | Customize... | | | enabled | |

### M-GIT-NC — Git menu
Screenshot: research/captures/M-GIT-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Clone Repository... | | | enabled | icon |
| 2 | Create Git Repository... | | | enabled | icon |
| 3 | Local Repositories... | | ▶ (not captured) | enabled | label has an ellipsis and a submenu arrow |
| — | separator | | | | |
| 4 | Commit or Stash... | | | enabled | |
| — | separator | | | | |
| 5 | Settings | | | enabled | icon: gear |

### M-TOOLS-NC — Tools menu
Screenshot: research/captures/M-TOOLS-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Manage Preview Features | | | enabled | |
| — | separator | | | | |
| 2 | Query Hint Recommendation Tool | | | enabled | |
| — | separator | | | | |
| 3 | Create Project from Database... | | | enabled | |
| — | separator | | | | |
| 4 | SQL Server Profiler | | | enabled | icon |
| 5 | Database Engine Tuning Advisor | | | enabled | icon |
| 6 | Azure-SSIS Integration Runtime | | ▶ M-TOOLS-SSIS-NC | enabled | |
| — | separator | | | | |
| 7 | Schema Compare | | | enabled | icon |
| — | separator | | | | |
| 8 | Code Snippets Manager... | Ctrl+K, Ctrl+B | | enabled | icon |
| — | separator | | | | |
| 9 | NuGet Package Manager | | ▶ M-TOOLS-NUGET-NC | enabled | |
| — | separator | | | | |
| 10 | External Tools... | | | enabled | |
| — | separator | | | | |
| 11 | Theme | | ▶ M-TOOLS-THEME-NC | enabled | |
| 12 | Editor Appearance | | ▶ M-TOOLS-EDITORAPP-NC | enabled | |
| 13 | Import and Export Settings... | | | enabled | |
| 14 | Customize... | | | enabled | |
| 15 | Options... | | | enabled | icon: gear |

`Manage Preview Features` is the first item: nothing is above it.

### M-EXT-NC — Extensions menu
Screenshot: research/captures/M-EXT-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Customize Menu... | | | enabled | |
| — | separator | | | | |
| 2 | MCP Registries... | | | enabled | |

### M-WINDOW-NC — Window menu
Screenshot: research/captures/M-WINDOW-NC.png (local only). Object Explorer (docked tool window) had focus.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Dock | | | disabled | icon |
| 2 | Dock in Tab Group | | | enabled | icon |
| 3 | Auto Hide | | | enabled | |
| 4 | Move To New Window | | | enabled | icon |
| — | separator | | | | |
| 5 | Pin Tab | | | disabled | icon: pin |
| — | separator | | | | |
| 6 | Save Window Layout | | | enabled | |
| 7 | Apply Window Layout | | ▶ M-WINDOW-APPLY-NC | enabled | |
| 8 | Manage Window Layouts | | | enabled | |
| 9 | Reset Window Layout | | | enabled | |
| — | separator | | | | |
| 10 | Auto Hide All | | | enabled | |
| 11 | Close All Tabs | | | disabled | icon |
| 12 | Restore Closed Tab | Ctrl+K, Ctrl+Z | | disabled | |
| — | separator | | | | |
| 13 | Reset Current Object Explorer Details View | | | disabled | |
| — | separator | | | | |
| 14 | Windows... | | | enabled | |

### M-HELP-NC — Help menu
Screenshot: research/captures/M-HELP-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | View Help | Ctrl+F1 | | enabled | icon: question mark in circle |
| 2 | Getting Started | | | enabled | |
| 3 | Tips and Tricks | | | enabled | |
| 4 | What's New? | | | enabled | icon |
| — | separator | | | | |
| 5 | Send Feedback | | ▶ M-HELP-FEEDBACK-NC | enabled | |
| — | separator | | | | |
| 6 | Check for Updates | | | enabled | |
| 7 | Release Notes | | | enabled | |
| 8 | Roadmap | | | enabled | |
| — | separator | | | | |
| 9 | Check Service Status | | | enabled | |
| 10 | Privacy | | ▶ M-HELP-PRIVACY-NC | enabled | |
| — | separator | | | | |
| 11 | Close Idle SQL Connections | | | enabled | |
| 12 | Clear Entra ID Token Cache | | | enabled | |
| — | separator | | | | |
| 13 | About... | | | enabled | |

### M-HELP-FEEDBACK-NC — Help ▸ Send Feedback
Screenshot: research/captures/M-HELP-FEEDBACK-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Report a Problem... | | | enabled | icon |
| 2 | Suggest a Feature... | | | enabled | icon |
| 3 | My Feedback... | | | enabled | |

### M-HELP-PRIVACY-NC — Help ▸ Privacy
Screenshot: research/captures/M-HELP-PRIVACY-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Privacy Settings... | | | enabled | |
| 2 | Privacy Statement | | | enabled | |

### M-TOOLS-SSIS-NC — Tools ▸ Azure-SSIS Integration Runtime
Screenshot: research/captures/M-TOOLS-SSIS-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Schedule SSIS Package in Azure | | | enabled | |
| 2 | Configure Azure-enabled DTExec | | | enabled | |

### M-TOOLS-NUGET-NC — Tools ▸ NuGet Package Manager
Screenshot: research/captures/M-TOOLS-NUGET-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Package Manager Console | | | enabled | icon |
| 2 | Package Manager Settings | | | enabled | icon: gear |

### M-TOOLS-THEME-NC — Tools ▸ Theme
Screenshot: research/captures/M-TOOLS-THEME-NC.png (local only). Each row has a small color swatch icon; the current theme's swatch has a selection frame.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Light | | | enabled | |
| 2 | Dark | | | enabled | |
| 3 | Bubblegum | | | enabled | |
| 4 | Cool Breeze | | | enabled | **selected** on this machine |
| 5 | Cool Slate | | | enabled | |
| 6 | Icy Mint | | | enabled | |
| 7 | Juicy Plum | | | enabled | |
| 8 | Mango Paradise | | | enabled | |
| 9 | Moonlight Glow | | | enabled | |
| 10 | Mystical Forest | | | enabled | |
| 11 | Silky Pink | | | enabled | |
| 12 | Spicy Red | | | enabled | |
| 13 | Sunny Day | | | enabled | |
| 14 | Use system setting | | | enabled | no swatch; no separator above it |

### M-TOOLS-EDITORAPP-NC — Tools ▸ Editor Appearance
Screenshot: research/captures/M-TOOLS-EDITORAPP-NC.png (local only). Radio group (bullet on the selected row).
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Match Theme | | | enabled | **selected** (bullet) |
| 2 | Light | | | enabled | |
| 3 | Dark | | | enabled | |
| 4 | Light Extra Contrast | | | enabled | |
| 5 | Dark Extra Contrast | | | enabled | |

### M-WINDOW-APPLY-NC — Window ▸ Apply Window Layout
Screenshot: research/captures/M-WINDOW-APPLY-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | No Saved Layouts | | | disabled | placeholder shown when no layout is saved |

### M-GIT-LOCAL-NC — Git ▸ Local Repositories...
Screenshot: research/captures/M-GIT-LOCAL-NC.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Open Local Repository... | | | enabled | icon |

## Context QE: connected, query editor active

Menu bar, context QE (left to right):
`File  Edit  View  Query  Git  Project  Tools  Extensions  Window  Help`, then `Search`.
`Query` and `Project` appear only in this context (Query between View and Git, Project
between Git and Tools).

Keyboard note: the capture machine uses a Brazilian ABNT2 keyboard layout. Shortcut text that
involves punctuation keys is shown by the app as the character that key produces on this
layout (for example `Ctrl+]`, `Ctrl+;`, `Shift+Alt+ç`); on a US layout the documentation shows
other characters for the same physical keys (`Ctrl+\`, `Ctrl+/`, …). Such rows are marked ⌨.

### M-FILE-QE — File menu
Screenshot: research/captures/M-FILE-QE.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Connect Object Explorer... | | | enabled | icon |
| 2 | Disconnect Object Explorer | | | disabled | editor had focus, no OE node focused |
| — | separator | | | | |
| 3 | New | | ▶ | enabled | |
| 4 | Open | | ▶ | enabled | |
| 5 | Clone Repository... | | | enabled | icon |
| — | separator | | | | |
| 6 | Close | | | enabled | no shortcut shown |
| 7 | Close Solution | | | enabled | icon |
| — | separator | | | | |
| 8 | Save SQLQuery1.sql | Ctrl+S | | enabled | icon; label carries the document name |
| 9 | Save SQLQuery1.sql As... | | | enabled | |
| 10 | Save All | Ctrl+Shift+S | | enabled | icon |
| — | separator | | | | |
| 11 | View in Browser | Ctrl+Shift+W | | disabled | icon; not present in context NC |
| 12 | Browse With... | | | disabled | not present in context NC |
| — | separator | | | | |
| 13 | Page Setup... | | | enabled | icon |
| 14 | Print... | | | enabled | icon; no shortcut shown |
| — | separator | | | | |
| 15 | Account Settings... | | | enabled | |
| — | separator | | | | |
| 16 | Exit | Alt+F4 | | enabled | |

No Recent Files / Recent Projects and Solutions rows were present (nothing had been opened or
saved on this profile).

### M-EDIT-QE — Edit menu
Screenshot: research/captures/M-EDIT-QE.png (local only). Empty, unmodified editor.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Go To | | ▶ M-EDIT-GOTO-QE | enabled | |
| 2 | Find and Replace | | ▶ (as M-EDIT-FIND-NC) | enabled | |
| — | separator | | | | |
| 3 | Undo | Ctrl+Z | | disabled | |
| 4 | Redo | Ctrl+Y | | disabled | |
| 5 | Undo Last Global Action | | | disabled | |
| 6 | Redo Last Global Action | | | disabled | |
| — | separator | | | | |
| 7 | Cut | Ctrl+X | | enabled | icon |
| 8 | Copy | Ctrl+C | | enabled | icon |
| 9 | Paste | Ctrl+V | | enabled | icon |
| 10 | Show Clipboard History | Ctrl+Shift+V | | enabled | icon |
| 11 | Duplicate | Ctrl+D | | enabled | icon |
| 12 | Delete | Del | | enabled | icon |
| — | separator | | | | |
| 13 | Select All | Ctrl+A | | enabled | icon |
| — | separator | | | | |
| 14 | Insert File As Text... | | | enabled | capital `As` |
| 15 | Advanced | | ▶ M-EDIT-ADVANCED-QE | enabled | |
| 16 | Bookmarks | | ▶ M-EDIT-BOOKMARKS-QE | enabled | |
| 17 | Outlining | | ▶ M-EDIT-OUTLINING-QE | enabled | |
| 18 | IntelliSense | | ▶ M-EDIT-INTELLISENSE-QE | enabled | |
| 19 | Multiple Carets | | ▶ M-EDIT-CARETS-QE | enabled | |

### M-EDIT-GOTO-QE — Edit ▸ Go To
Screenshot: research/captures/M-EDIT-GOTO-QE.png (local only)
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | Go To Line... | Ctrl+G | enabled | label is `Go To...` in context NC |
| 2 | Go To Text... | Shift+Alt+F | enabled | |
| 3 | Go To All... | Ctrl+T | enabled | icon |
| 4 | Go To File... | Ctrl+Shift+T | enabled | |
| 5 | Go To Recent File... | Ctrl+1, Ctrl+R | enabled | |
| 6 | Go To Type... | Ctrl+1, Ctrl+T | enabled | |
| 7 | Go To Member... | Alt+] | enabled | ⌨ |
| 8 | Go To Symbol... | Ctrl+1, Ctrl+S | enabled | |
| — | separator | | | |
| 9 | Go To Next Issue in File | Alt+PgDn | enabled | |
| 10 | Go To Previous Issue in File | Alt+PgUp | enabled | |
| 11 | Go To Last Edit Location | Ctrl+Shift+Bkspce | disabled | |

### M-EDIT-ADVANCED-QE — Edit ▸ Advanced
Screenshot: research/captures/M-EDIT-ADVANCED-QE.png (local only). No separators.
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Format SQL | Ctrl+K, Ctrl+Q | | enabled | icon |
| 2 | Tabify Selected Lines | | | enabled | |
| 3 | Untabify Selected Lines | | | enabled | |
| 4 | Make Uppercase | Ctrl+Shift+U | | enabled | |
| 5 | Make Lowercase | Ctrl+Shift+L | | enabled | |
| 6 | Move Selected Lines Up | Alt+Up Arrow | | enabled | |
| 7 | Move Selected Lines Down | Alt+Down Arrow | | enabled | |
| 8 | Delete Horizontal White Space | Ctrl+K, Ctrl+] | | enabled | ⌨ |
| 9 | Expand Selection | Shift+Alt+= | | enabled | icon |
| 10 | View White Space | Ctrl+R, Ctrl+W | | enabled | icon; toggle |
| 11 | Word Wrap | Ctrl+E, Ctrl+W | | enabled | icon; toggle |
| 12 | Incremental Search | Ctrl+I | | enabled | |
| 13 | Toggle Line Comment | Ctrl+; | | enabled | ⌨ |
| 14 | Toggle Block Comment | Ctrl+Shift+; | | enabled | ⌨ |
| 15 | Sort Lines | Shift+Alt+L, Shift+Alt+S | | enabled | |
| 16 | Join Lines | Shift+Alt+L, Shift+Alt+J | | enabled | |
| 17 | Next subword | Ctrl+Alt+Right Arrow | | enabled | lower-case `subword` |
| 18 | Previous subword | Ctrl+Alt+Left Arrow | | enabled | |
| 19 | Expand Selection to Line | Shift+Alt+E | | enabled | |
| 20 | Comment Selection | Ctrl+K, Ctrl+C | | enabled | icon |
| 21 | Uncomment Selection | Ctrl+K, Ctrl+U | | enabled | icon |
| 22 | Increase Line Indent | | | enabled | icon |
| 23 | Decrease Line Indent | | | enabled | icon |
| 24 | Set End of Line Sequence | | ▶ (not opened) | enabled | |
| 25 | Set Indentation | | ▶ (not opened) | enabled | |
| 26 | Set Encoding | | ▶ (not opened) | enabled | |

### M-EDIT-BOOKMARKS-QE — Edit ▸ Bookmarks
Screenshot: research/captures/M-EDIT-BOOKMARKS-QE.png (local only). No bookmark set.
| # | Label (exact) | Shortcut | State |
|---|---------------|----------|-------|
| 1 | Toggle Bookmark | Ctrl+K, Ctrl+K | enabled |
| 2 | Enable All Bookmarks | | disabled |
| 3 | Enable Bookmark | | enabled |
| 4 | Previous Bookmark | Ctrl+K, Ctrl+P | disabled |
| 5 | Next Bookmark | Ctrl+K, Ctrl+N | disabled |
| 6 | Clear Bookmarks | Ctrl+K, Ctrl+L | disabled |
| — | separator | | |
| 7 | Previous Bookmark In Folder | Ctrl+Shift+K, Ctrl+Shift+P | disabled |
| 8 | Next Bookmark In Folder | Ctrl+Shift+K, Ctrl+Shift+N | disabled |
| — | separator | | |
| 9 | Previous Bookmark In Document | | enabled |
| 10 | Next Bookmark In Document | | enabled |
| 11 | Clear All Bookmarks In Document | | enabled |
| — | separator | | |
| 12 | Add Task List Shortcut | Ctrl+K, Ctrl+H | disabled |

### M-EDIT-OUTLINING-QE — Edit ▸ Outlining
Screenshot: research/captures/M-EDIT-OUTLINING-QE.png (local only)
| # | Label (exact) | Shortcut | State |
|---|---------------|----------|-------|
| 1 | Toggle Outlining Expansion | Ctrl+M, Ctrl+M | enabled |
| 2 | Toggle All Outlining | Ctrl+M, Ctrl+L | enabled |
| 3 | Stop Outlining | Ctrl+M, Ctrl+P | enabled |
| 4 | Stop Hiding Current | Ctrl+M, Ctrl+U | enabled |

### M-EDIT-INTELLISENSE-QE — Edit ▸ IntelliSense
Screenshot: research/captures/M-EDIT-INTELLISENSE-QE.png (local only)
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | List Members | Ctrl+J | enabled | icon |
| 2 | Parameter Info | Ctrl+Shift+Space | enabled | icon |
| 3 | Quick Info | Ctrl+K, Ctrl+I | enabled | icon |
| 4 | Complete Word | Ctrl+Space | enabled | icon |
| 5 | Switch between automatic and tab-only IntelliSense completion | Ctrl+Alt+Space | enabled | icon framed (toggle) |
| 6 | Refresh Local Cache | Ctrl+Shift+R | enabled | icon |
| — | separator | | | |
| 7 | Surround With... | Ctrl+K, Ctrl+S | enabled | icon |
| 8 | Insert Snippet... | Ctrl+K, Ctrl+X | enabled | icon |

### M-EDIT-CARETS-QE — Edit ▸ Multiple Carets
Screenshot: research/captures/M-EDIT-CARETS-QE.png (local only)
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | Insert Next Matching Caret | Shift+Alt+. | enabled | |
| 2 | Insert Carets at All Matching | Shift+Alt+ç | enabled | ⌨ (US layout: `Shift+Alt+;`) |
| 3 | Remove Last Caret | Shift+Alt+, | disabled | |
| 4 | Move Last Caret Down | Shift+Alt+; | disabled | ⌨ |
| 5 | Rotate Primary Caret Down | | disabled | |
| 6 | Rotate Primary Caret Up | | disabled | |

### M-VIEW-QE — View menu
Screenshot: research/captures/M-VIEW-QE.png (local only)
Same as M-VIEW-NC with these differences:
- Two rows are added at the top, followed by a separator: `Open` (icon) enabled, and
  `Open With...` disabled.
- The last row `Refresh` (F5) and the separator above it are **not present** while the editor
  has focus; the menu ends with `Properties Window` (F4).

### M-QUERY-QE — Query menu
Screenshot: research/captures/M-QUERY-QE.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Connection | | ▶ M-QUERY-CONNECTION-QE | enabled | |
| — | separator | | | | |
| 2 | Open Server in Object Explorer | Alt+F8 | | enabled | |
| 3 | Specify Values for Template Parameters... | Ctrl+Shift+M | | enabled | icon |
| — | separator | | | | |
| 4 | Execute | Alt+X | | enabled | icon: green triangle. The menu shows `Alt+X`; F5 and Ctrl+E also execute |
| 5 | Cancel Executing Query | Alt+Break | | disabled | icon: square |
| 6 | Parse | Ctrl+F5 | | enabled | icon: check mark |
| 7 | Display Estimated Execution Plan | Ctrl+L | | enabled | icon |
| 8 | IntelliSense Enabled | Ctrl+B, Ctrl+I | | enabled | icon framed = on |
| — | separator | | | | |
| 9 | Trace Query in SQL Server Profiler | Ctrl+Alt+P | | enabled | icon |
| 10 | Analyze Query in Database Engine Tuning Advisor | | | disabled | icon |
| — | separator | | | | |
| 11 | Design Query in Editor... | Ctrl+Shift+Q | | enabled | icon |
| — | separator | | | | |
| 12 | Include Actual Execution Plan | Ctrl+M | | enabled | icon; toggle, off |
| 13 | Include Live Query Statistics | | | enabled | icon; toggle, off |
| 14 | Include Client Statistics | Shift+Alt+S | | enabled | icon; toggle, off |
| 15 | Reset Client Statistics | | | enabled | |
| — | separator | | | | |
| 16 | SQLCMD Mode | | | enabled | icon; toggle, off |
| — | separator | | | | |
| 17 | Results To | | ▶ M-QUERY-RESULTSTO-QE | enabled | |
| — | separator | | | | |
| 18 | Query Options... | | | enabled | icon |

Toggle items do not show a check mark; the "on" state is a frame drawn around the icon.

### M-QUERY-CONNECTION-QE — Query ▸ Connection
Screenshot: research/captures/M-QUERY-CONNECTION-QE.png (local only)
| # | Label (exact) | State | Notes |
|---|---------------|-------|-------|
| 1 | Connect... | disabled | icon; editor is connected |
| 2 | Disconnect | enabled | icon |
| 3 | Disconnect All Queries | enabled | |
| 4 | Change Connection... | enabled | icon |

### M-QUERY-RESULTSTO-QE — Query ▸ Results To
Screenshot: research/captures/M-QUERY-RESULTSTO-QE.png (local only)
| # | Label (exact) | Shortcut | State | Notes |
|---|---------------|----------|-------|-------|
| 1 | Results to Text | Ctrl+T | enabled | icon |
| 2 | Results to Grid | Ctrl+D | enabled | icon framed = selected (default) |
| 3 | Results to File | Ctrl+Shift+F | enabled | icon |

The submenu label is `Results To`; order is Text, Grid, File.

### M-PROJECT-QE — Project menu
Screenshot: research/captures/M-PROJECT-QE.png (local only)
| # | Label (exact) | State | Notes |
|---|---------------|-------|-------|
| 1 | Project Properties | enabled | icon: wrench; the only row when no project is open |

### M-TOOLS-QE — Tools menu
Screenshot: research/captures/M-TOOLS-QE.png (local only). Identical to M-TOOLS-NC.

### M-WINDOW-QE — Window menu
Screenshot: research/captures/M-WINDOW-QE.png (local only)
| # | Label (exact) | Shortcut | Submenu | State | Notes |
|---|---------------|----------|---------|-------|-------|
| 1 | Next Pane | F6 | | disabled | enabled once a results pane exists |
| 2 | Previous Pane | Shift+F6 | | disabled | |
| 3 | Show Results Pane | Ctrl+R | | enabled | |
| — | separator | | | | |
| 4 | Split Tab | | | enabled | icon |
| — | separator | | | | |
| 5 | Dock | | | disabled | icon |
| 6 | Auto Hide | | | disabled | |
| 7 | Move To New Window | | | enabled | icon |
| — | separator | | | | |
| 8 | Pin Tab | | | enabled | icon |
| — | separator | | | | |
| 9 | Save Window Layout | | | enabled | |
| 10 | Apply Window Layout | | ▶ | enabled | |
| 11 | Manage Window Layouts | | | enabled | |
| 12 | Reset Window Layout | | | enabled | |
| — | separator | | | | |
| 13 | Auto Hide All | | | enabled | |
| 14 | Close All Tabs | | | enabled | icon |
| 15 | Restore Closed Tab | Ctrl+K, Ctrl+Z | | disabled | |
| — | separator | | | | |
| 16 | Reset Current Object Explorer Details View | | | disabled | |
| — | separator | | | | |
| 17 | `1 SQLQuery1.sql - DESKTOP-9OIG...DESKTOP-9OIGKR1\VMUser (56))` | | | enabled | bullet = active document; long titles are elided in the middle with `...` |
| 18 | Windows... | | | enabled | |

There are no `New Window`, `Split`, `Float`, `New Horizontal Tab Group` or
`New Vertical Tab Group` rows in this context (one document open).

## Toolbars (capture pass of 2026-11-19)

Version 22.12, same machine and locale as above; connected, query editor active. Screenshots were
not saved; facts read from the screen.

### M-TB-STANDARD — Standard toolbar tooltips, left to right
| # | Tooltip (exact) | Kind | Notes |
|---|-----------------|------|-------|
| 1 | Navigate Backward (Ctrl+-) | split button | |
| 2 | Navigate Forward (Ctrl+Shift+-) | button | |
| 3 | Open File (Ctrl+O) | split button | icon: open folder; arrow opens the list below |
| 4 | Save SQLQuery1.sql (Ctrl+S) | button | label carries the active document name |
| 5 | Save All (Ctrl+Shift+S) | button | |
| 6 | New Query | button with text | |
| 7 | Database Engine Query | button | |
| 8 | Analysis Services DAX Query | button | |
| 9 | Undo (Ctrl+Z) | split button | |
| 10 | Redo (Ctrl+Y) | split button | |
| 11 | Activity Monitor (Ctrl+Alt+A) | button | |
| 12 | Start Window | button | disabled; folder-with-magnifier style icon |
| 13 | `…` | overflow | |

Open File drop-down: `Open Project/Solution...` (Ctrl+Shift+O), `Merge Extended Event Files...`,
`Merge Audit Files...`, separator, `Open Folder...` (Ctrl+Shift+Alt+O), `Open Workspace...`,
separator, `Open File...` (Ctrl+O).

Overflow `…` ▸ `Add or Remove Buttons ▸` (check = shown on the toolbar):
✓ Navigate Backward · ✓ Navigate Forward (Ctrl+Shift+-) · New Project/File · ✓ Open
Project/Folder/File · Add Item · ✓ Save SQLQuery1.sql (Ctrl+S) · ✓ Save All (Ctrl+Shift+S) ·
✓ New Query (Ctrl+N) · ✓ Database Engine Query · ✓ Analysis Services DAX Query · Cut (Ctrl+X) ·
Copy (Ctrl+C) · Paste (Ctrl+V) · ✓ Undo (Ctrl+Z) · ✓ Redo (Ctrl+Y) · ✓ Activity Monitor
(Ctrl+Alt+A) · Select Startup Item · ✓ Project Configuration · Solution Configurations · Solution
Platforms · ✓ Startup Project/Profile · ✓ Startup Arguments · Debug Target · Debug Type · Find in
Files · Find (Ctrl+D) · Solution Explorer (Ctrl+Alt+L) · Properties Window (F4) · Team Explorer
(Ctrl+], Ctrl+M) · ✓ Start Window · Other Windows · separator · `Customize...` · `Reset Toolbar`.
The checked project items are not visible on the toolbar without a project open.
