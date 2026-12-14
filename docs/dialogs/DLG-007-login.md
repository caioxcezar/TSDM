# DLG-007 Login (New and Properties)

## 1. ID & name
`DLG-007` Login - New / Login Properties dialog

## 2. Purpose
Creates a server login or edits an existing one: authentication type, password policy, default
database and language, server roles, database user mapping, securables, status.

## 3. Phase / Priority
Phase 1. Priority: must for General (SQL authentication logins), Server Roles, User Mapping,
Status. Should for Securables. Could for certificate/asymmetric key/credential mapping.

## 4. Layout
Task dialog (DLG-002). Title `Login - New` or `Login Properties - <name>`. Pages (documented and
captured, D-LOGINPROPS / D-LOGINNEW): **General**, **Server Roles**, **User Mapping**,
**Securables**, **Status**. The reference's General page also has `Microsoft Entra authentication`
between Windows and SQL authentication; a new login defaults to Windows authentication with the
three password-policy boxes checked and disabled, Default database `master`, Default language
`<default>`. In Properties the authentication radios and Search... are disabled.

### General
```
| Login name: [                                        ] [ Search... ]            |
| ( ) Windows authentication                                                      |
| (•) SQL Server authentication                                                   |
|       Password:          [••••••••••                 ]                          |
|       Confirm password:  [••••••••••                 ]                          |
|       [ ] Specify old password                                                  |
|           Old password:  [                           ]                          |
|       [x] Enforce password policy                                               |
|       [x] Enforce password expiration                                           |
|       [x] User must change password at next login                               |
| ( ) Mapped to certificate      [                              ▾]                |
| ( ) Mapped to asymmetric key   [                              ▾]                |
| [ ] Map to Credential          [                              ▾] [ Add ]        |
|     Mapped Credentials  +---------------+-----------+                           |
|                         | Credential    | Provider  |             [ Remove ]    |
|                         +---------------+-----------+                           |
| Default database: [master                             ▾]                        |
| Default language: [<default>                          ▾]                        |
```

### Server Roles
```
| Server role is used to grant server-wide security privileges to a user.         |
| Server roles:                                                                   |
|   [ ] bulkadmin   [ ] dbcreator   [ ] diskadmin   [ ] processadmin              |
|   [x] public      [ ] securityadmin  [ ] serveradmin  [ ] setupadmin            |
|   [ ] sysadmin    (+ user-defined server roles)                                 |
```
(one check box per line in the real layout; documented fixed roles in this alphabetical order)

### User Mapping
```
| Users mapped to this login:                                                     |
| +-----+-----------+----------+----------------+                                 |
| | Map | Database  | User     | Default Schema |                                 |
| | [ ] | master    |          |                |                                 |
| | [x] | Sales     | appuser  | dbo        [...]|                                |
| +-----+-----------+----------+----------------+                                 |
| [ ] Guest account enabled for: Sales                                            |
| Database role membership for: Sales                                             |
|   [ ] db_accessadmin  [ ] db_backupoperator  [x] db_datareader ...  [x] public  |
```

### Securables
```
| Login name: appuser                                    [ Search... ]            |
| Securables:                                                                     |
| +----------------------+-----------+                                            |
| | Name                 | Type      |                                            |
| | srv01                | Server    |                                            |
| +----------------------+-----------+                                            |
| Permissions for srv01:                                                          |
| [Explicit] [Effective]                                                          |
| +---------------------------+---------+-------+------------+------+             |
| | Permission                | Grantor | Grant | With Grant | Deny |             |
| | Connect SQL               | sa      | [x]   | [ ]        | [ ]  |             |
| | View any database         |         | [ ]   | [ ]        | [ ]  |             |
| +---------------------------+---------+-------+------------+------+             |
```

### Status
```
| Settings                                                                        |
|   Permission to connect to database engine:   (•) Grant   ( ) Deny              |
|   Login:                                      (•) Enabled ( ) Disabled          |
| Status                                                                          |
|   SQL Server authentication:                                                    |
|   [ ] Login is locked out                                                       |
```

## 5. Controls

### General
| Control | Type | Label | Default (new) | Enabled when | Behavior |
| --- | --- | --- | --- | --- | --- |
| Login name | text | `Login name:` | empty | new login only | Required. Read-only for existing logins (rename is done from the tree). |
| Search... | button | `Search...` | — | Windows authentication selected | See Linux adaptation: hidden. |
| Windows authentication | radio | same | reference default | new login only | For a domain principal `DOMAIN\name`. |
| SQL Server authentication | radio | same | **selected** (Linux adaptation) | new login only | Enables the password group. |
| Password / Confirm password | password boxes | same | empty | SQL authentication | Must match. For existing logins both show a fixed mask; editing either marks the password as changed. |
| Specify old password | check + password | same | off | existing login, password changed | Sends `OLD_PASSWORD`. The `ALTER LOGIN` grammar does not allow `MUST_CHANGE` or `UNLOCK` together with `OLD_PASSWORD`, so TSDM omits them when an old password is given. |
| Enforce password policy | check | same | on | SQL authentication | `CHECK_POLICY`. |
| Enforce password expiration | check | same | on | policy on | `CHECK_EXPIRATION`. |
| User must change password at next login | check | same | on | expiration on; for an existing login also a changed password | `MUST_CHANGE`. The engine accepts it only with `PASSWORD =`, so for an existing login it is enabled once either password box is edited. |
| Mapped to certificate / asymmetric key | radio + drop-down | same | off | new login only (could) | Lists `sys.certificates` / `sys.asymmetric_keys` of master. |
| Map to Credential + Add / Remove + grid | check, drop-down, buttons, grid | same | off | could | |
| Default database | drop-down | `Default database:` | `master` | always | All databases. |
| Default language | drop-down | `Default language:` | `<default>` | always | `sys.syslanguages` aliases. An existing login's `default_language_name` is shown as its alias. `<default>` omits `DEFAULT_LANGUAGE`. |

### Other pages
| Control | Behavior |
| --- | --- |
| Server role check boxes | `public` is checked and disabled. Others add/drop role membership. User-defined roles follow the fixed ones. |
| Map check box | Checking creates a database user; the user name defaults to the login name (documented) and is editable in the User cell. Unchecking drops the user (confirmation on OK lists users to be dropped †). |
| Default Schema cell + `[...]` | Text with a schema browse dialog; a new user's default schema is `dbo`; a schema that does not exist yet is accepted (documented). |
| Guest account enabled for | Read-only indicator for the selected database. |
| Database role membership | Check list of the selected database's roles; `public` checked and disabled. |
| Securables Search... | Dialog "Add Objects" (documented): `(•) Specific objects...` / `( ) All objects of the types...` / `( ) The server '<name>'` (fills the grid with all server securables). Specific objects → **Select Objects** (`Select these object types` + `Object Types...` → **Select Object Types** check list: Endpoints, Logins, Servers, Availability Groups, Server roles; `Enter the object names to select` + `Check Names` + `Browse...` → **Browse for Objects** grid with check box, icon, Name, Type). |
| Explicit / Effective tabs | Explicit (documented columns Permissions, Grantor, Grant, With Grant, Deny): Grant and Deny are editable check boxes (clearing either revokes); With Grant is **read-only** and only reflects the current state (documented: use the GRANT statement to change it). Effective: read-only Permissions and Column lists. Objects with columns show a **Column Permissions** button that opens per-column Grant/With Grant/Deny (documented). |
| Permission to connect | Grant/Deny `CONNECT SQL`. |
| Login Enabled/Disabled | `ALTER LOGIN … ENABLE/DISABLE`. |
| Login is locked out | Read-only indicator, shown only for SQL Server Authentication logins that are locked out (documented). To unlock, set a new password on the General page; TSDM then sends `ALTER LOGIN … WITH PASSWORD = … UNLOCK`. |

## 6. Menus & context menus
Script menu (DLG-002).

## 7. Behavior
1. New: Security ▸ New ▸ Login... (documented path) or Logins ▸ New Login.... Properties: login ▸
   Properties or double-click. Requires ALTER ANY LOGIN or ALTER LOGIN, or membership in
   `##MS_LoginManager##` (documented).
2. Validation: name required; passwords match; password required unless policy rules allow
   blank (engine decides; a blank password asks "A blank password is a security risk. Continue?"
   Yes/No †).
3. OK order for a new login: `CREATE LOGIN` → server role membership → per mapped database:
   `CREATE USER`, default schema, role membership → securables grants → status.
4. For existing logins only differences are executed.
5. Failure in the middle: error box lists the failing statement; earlier statements stay
   applied; the dialog remains open with remaining changes pending †.
6. Passwords are never included in clear text in scripts produced by **Script** for existing
   logins (the literal is `N'********'`); for new logins the script contains the typed password in
   an `N'…'` literal (as the action would send it), preceded by the comment
   `-- Warning: this script contains the password in clear text.` †
7. Databases the current login cannot access are listed in User Mapping but disabled.
8. A login mapped to a Windows principal on an engine that does not support integrated
   authentication fails on OK with the server's error.
9. For an existing login, OK and Script send one `ALTER LOGIN … WITH` with only the changed General
   options, in the order `PASSWORD`, `DEFAULT_DATABASE`, `DEFAULT_LANGUAGE`, then `CHECK_POLICY = ON`
   before `CHECK_EXPIRATION`, or `CHECK_POLICY = OFF` after it.
10. OK and Script check that the named database user still maps to the login before renaming it,
    changing its default schema or role memberships, or removing the mapping. If the mapping
    changed, the statement fails and the error asks the user to reopen Login Properties to refresh
    the mapping.
11. Securables initially lists the server and visible objects with an explicit permission for the
    login. Search offers objects visible to the dialog connection. Availability Group entries require
    visibility into local availability replica metadata.
12. Effective shows the permissions SQL Server reports for the existing login and selected object.
    It excludes pending changes. When SQL Server disallows execution in the login's context, the
    dialog displays the engine error and keeps the other pages available.
13. The Explicit grid and Status share the pending server-level `CONNECT SQL` setting. Clearing an
    explicit grant or denial queues a `REVOKE`. Script and OK use the same permission changes.
14. With Grant reflects the applied permission. Denying or clearing a grant held with grant option
    queues `DENY … CASCADE` or `REVOKE … CASCADE`, respectively. SQL Server can remove grants or
    denials that the login issued to other principals. OK asks for confirmation before applying
    changes. Script includes the same statement and a comment describing the downstream effect.

## 8. Keyboard shortcuts
DLG-002.

## 9. SQL it runs
Read: `sys.server_principals`, `sys.sql_logins` (`is_policy_checked`, `is_expiration_checked`,
`LOGINPROPERTY(name,'IsLocked')`, `'IsMustChange'`), `sys.server_role_members`,
`sys.server_permissions`, `sys.databases`; per database `sys.database_principals` (join on
`sid`), `sys.database_role_members`, `sys.schemas`. The Effective tab uses scoped
`EXEC … AS LOGIN` with `sys.fn_my_permissions` or `HAS_PERMS_BY_NAME`. The Explicit tab uses
`sys.fn_builtin_permissions` for the permission choices on each class.

Write:
```sql
CREATE LOGIN [appuser] WITH PASSWORD = N'…' MUST_CHANGE, DEFAULT_DATABASE = [Sales],
    DEFAULT_LANGUAGE = [us_english], CHECK_EXPIRATION = ON, CHECK_POLICY = ON;
ALTER SERVER ROLE [dbcreator] ADD MEMBER [appuser];
USE [Sales];
CREATE USER [appuser] FOR LOGIN [appuser] WITH DEFAULT_SCHEMA = [dbo];
ALTER ROLE [db_datareader] ADD MEMBER [appuser];
USE [master];
GRANT VIEW ANY DATABASE TO [appuser];
DENY CONNECT SQL TO [appuser];
ALTER LOGIN [appuser] DISABLE;
ALTER LOGIN [appuser] WITH PASSWORD = N'new' OLD_PASSWORD = N'old';
ALTER LOGIN [appuser] WITH PASSWORD = N'new' UNLOCK;
```

## 10. Linux adaptation
- The reference's **Search...** button opens the Windows "Select User or Group" picker. That
  does not exist on Linux: the button is hidden and Windows-authentication logins are entered as
  text (`DOMAIN\user` or `user@realm`). A hint under the field says "Enter the domain account as
  DOMAIN\name."
- SQL Server authentication is the pre-selected radio for new logins.

## 11. Acceptance criteria
- [ ] Logins ▸ New Login... opens `Login - New` with pages General, Server Roles, User Mapping, Securables, Status.
- [ ] With SQL Server authentication selected, password fields and the three policy check boxes are enabled, all three checked by default.
- [ ] Unchecking Enforce password policy disables and unchecks the two dependent boxes.
- [ ] Mismatched passwords block OK with a message.
- [ ] OK creates the login; it appears under Security ▸ Logins.
- [ ] Checking `dbcreator` adds the login to that role; `public` cannot be unchecked.
- [ ] Mapping the login to a database creates a user there with the chosen default schema and role membership.
- [ ] Status ▸ Disabled disables the login and the tree icon shows the disabled badge after refresh.
- [ ] Script for a new login produces `CREATE LOGIN` plus the role and user statements in the documented order.
- [ ] Opening an existing login shows its roles, mappings and status; changing only the default database scripts a single `ALTER LOGIN … WITH DEFAULT_DATABASE`.
- [ ] No Windows principal picker is shown.

## 12. Dependencies
DLG-002, OE-004.

## 13. Sources
- Reference captures (version 22.12, 2026-11-17): `docs/reference-captures/dialogs.md` D-LOGINPROPS, D-LOGINNEW.
- https://learn.microsoft.com/sql/relational-databases/security/authentication-access/create-a-login
- https://learn.microsoft.com/sql/relational-databases/security/permissions-or-securables-page
- https://learn.microsoft.com/ssms/object/select-objects-object-explorer
- https://learn.microsoft.com/ssms/object/select-object-types-object-explorer
- https://learn.microsoft.com/ssms/object/add-objects
- https://learn.microsoft.com/ssms/object/browse-for-objects-object-explorer
