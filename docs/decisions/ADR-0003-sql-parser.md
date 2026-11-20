# ADR-0003 · T-SQL parser for editor tooling

Status: Proposed for review (F-22, #17).

Select **Microsoft.SqlServer.TransactSql.ScriptDom** for client-side syntax analysis and
formatter prototyping. Use a dedicated lexical batch splitter for Q-09 and retain
server-side `SET PARSEONLY` for the Query ▸ Parse command. The evaluation adds no
product dependency. Downstream issues own integration.

## Reproduce on Linux

Run `dotnet run --project spikes/f22` from the repo root. The probe exits nonzero if an
asserted observation changes. It prints token positions, diagnostics, batch spans and formatter
output for inspection. Both candidates ran on CachyOS x86-64 with SDK 10.0.301 and
.NET 10.0.9. No SQL Server or display is needed. The direct dependencies, pinned only in the
standalone probe, resolve to ScriptDom's .NET 8 and SqlParser's .NET 6 assets.

| Area | ScriptDom 180.154.0 | SqlParser 180.9.0 |
| --- | --- | --- |
| Incomplete schema, alias and function | Token stream preserves the dot or comma and returns a positioned diagnostic. All three incomplete statements are absent from the AST. | Recovers one statement for each case and returns positioned diagnostics. Incremental parsing successfully repaired the schema-dot case. |
| Unfinished string and comment | Both produce diagnostics. The AST has no token stream. Direct lexing returns the prefix, stopping before the unclosed region. | Retains the unfinished string and block comment as tokens. The string emits an error. The unfinished comment produces no diagnostic. |
| Recovery and offsets | Retains the valid third batch after invalid SQL in the second. Token offsets index the input. AST batch starts point to the first parsed statement. | Retains three batches. Some batch spans begin in trivia on the separator line. Token offsets index the input. |
| Separators | Finds lower-case `go` and respects multiline strings, nested comments and quoted identifiers. Custom `RUN` stays an identifier. | Recognizes custom `RUN` and respects quoted or commented text in the corpus. Also recognizes `GO` after SQL on the same line, which QE-003 excludes. |
| Repeat and empty batches | Recognizes the `GO` token but reports an error at the count for both `GO 3` and `GO 0`. The AST omits empty batches and can omit later statements. | Reports an error at both counts and exposes empty batches. |
| Formatting | Generator supports keyword casing, multiline SELECT lists and clause breaks. It regenerated a bare `GO` on its own line and dropped leading, inline and separator comments. | The package documents parsing and binding. The tested `Script.Sql` API returns original text verbatim. No formatter API was identified in the shipped documentation. |

## Consequences

- **Q-30 and QE-004.** Combine tokens near the caret with ASTs of complete statements
  and cached metadata. Recover incomplete contexts such as `dbo.` and `c.` from tokens,
  suppress completion inside an unfinished literal or comment, and use the existing metadata
  work for name resolution. The probe verifies syntax recovery only. Completion, binding,
  in-script scope resolution and editor-scale latency still need implementation and tests.
- **Q-09 and QE-003.** Split by complete physical lines with lexical state across lines.
  Preserve original batch spans and starting lines, handle custom separators and positive
  repetition counts, and skip empty batches. Send verbatim SQL from those spans and keep
  splitting independent of SQL grammar errors. Later execution and Messages work owns
  repetition and selection-relative line translation.
- **P-63 and P2-018.** Use syntax diagnostics to reject malformed input. Prototype a
  source-preserving formatter using tokens and AST context. The probe shows a valid selection
  can be parsed in isolation and replaced while preserving surrounding text. Comment anchoring,
  preservation of separator spelling and repeat counts, leading commas and the remaining style
  keys need formatter-specific work. Keep the documented selection and formatting behavior.

## Redistribution

ScriptDom is MIT. A distribution that includes the library needs to carry its copyright and
permission notice. [ScriptDom package](https://www.nuget.org/packages/Microsoft.SqlServer.TransactSql.ScriptDom/180.154.0)
· [Source license](https://github.com/microsoft/SqlScriptDOM/blob/main/LICENSE)

SqlParser ships Microsoft's SQL Server Shared Management Objects license. Section 1 permits use
to design, develop and test programs. Section 2 permits object-code redistribution subject to
conditions. These include adding significant primary functionality, distributing only linked
outputs for DLLs, requiring downstream protective terms, displaying the program copyright, and
indemnifying Microsoft. The section also restricts notice changes, trademark use and application
of certain source-sharing terms. A plain DLL bundled with an application does not establish
compliance with the linking requirement. Keep SqlParser confined to the source-only evaluation
probe unless its distribution conditions are resolved. [SqlParser package](https://www.nuget.org/packages/Microsoft.SqlServer.Management.SqlParser/180.9.0)
· [Package license](https://www.nuget.org/packages/Microsoft.SqlServer.Management.SqlParser/180.9.0/License)
