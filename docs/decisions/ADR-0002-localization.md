# ADR-0002 · Localization and regional formatting

**Status: Accepted**

TSDM ships neutral English strings in `Tsdm.App/Strings.resx` and
`Tsdm.Core/Strings.resx`. App owns presentation text. Core owns shared notices
and command and settings messages. Each entry has a translator comment. Add new
languages as `Strings.<culture>.resx` files beside the neutral file, using the same
keys and composite-format argument indexes. The .NET SDK builds and publishes
satellite assemblies, and the package checks require them in the AppImage and the
Windows ZIP. Leave invariant globalization off and provide ICU on Linux.

`environment.language` defaults to `system`, which uses the .NET UI culture at
process startup. A supported parent culture supplies strings for regional variants.
An unsupported system culture falls back to English. An unrecognized explicit
selection also falls back to English and writes a diagnostic to the activity log.

The App loads the saved language before showing the shell. `DesktopApp.SelectLanguage`
saves and applies a choice on the UI thread. Core's `Localizer` sets
`CurrentUICulture` and notifies indexer bindings through `Item[]`. AXAML uses
`{app:Loc ResourceKey}` for text. Views built in C# use the same one-way binding.
Use stable IDs for settings, commands, and persisted Dock layout. Bind application
generated tab titles to resources and preserve user-supplied names.

Fluent and Dock resource keys from their shipped dictionaries also live in the
App ResX file. Their `String…` and `…String` keys populate an Avalonia resource
dictionary for the current UI culture. Dynamic resource lookups resolve against
the replacement dictionary when the language changes.

The window inherits direction from the UI culture. Apply the existing
`sqlEditor`, `resultsGrid`, and `messagesText` style classes at the roots of the
respective SQL surfaces so they stay left to right. Avalonia shapes complex
scripts with HarfBuzz, uses the system default font as an explicit fallback, and
finds additional installed fonts through the Linux font matcher and fontconfig.

Money and floating-point values in results use `CurrentCulture`, which continues
to follow the OS locale. At startup its number format is taken from the numeric
locale (`LC_ALL`, else `LC_NUMERIC`, else `LANG`), which .NET does not read on
its own; see RS-001 §10. Date and fixed-point results, persisted values, SQL
syntax, file-format tokens, and values interpolated into logs use invariant
formats. Server-supplied text is passed through. CA1304, CA1305, CA1307, CA1309,
and CA1310 enforce explicit culture and comparison choices.

Brazilian Portuguese (`pt-BR`) is the first shipped translation. It covers every
neutral key, so add the `pt-BR` entry together with each new or changed neutral
string; `LocalizationTests` fails on a missing key, a changed argument or a lost
access key. Keep T-SQL keywords, option names, default document names such as
`SQLQuery1.sql` and generated script headers in English. Tests start with an
English UI culture (`tests/EnglishUiCulture.cs`) whatever the machine's language.

Test-only satellites exercise culture switching, fallback and RTL.

Options ▸ Environment ▸ International Settings ▸ Language (DLG-010) writes
`environment.language`. The App applies every change to that setting while it
runs, including a reset or an edit of the settings JSON. The picker lists
`Localizer.ShippedLanguages`; add a new translation's culture there as well.
`LocalizationTests` fails when that list and the ResX files differ.
