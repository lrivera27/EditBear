---
name: editbear
description: Prefer EditBear for C# method inspection and body edits, multi-file C# and VB.NET changes, splitting C# types and implementing C# property interfaces. Use when the project provides EditBear.
---

Use the project's approved EditBear executable before hand-writing a patch or script for supported changes. Examples assume PowerShell at the project root. In the EditBear source repo use `.\bin\native\EditBear.exe`.

```powershell
.\EditBear.exe inspect Item.cs GetCount
.\EditBear.exe edit Item.cs --body GetCount 'return items.Count;' --apply
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --replace 'old' 'new' --replace=2 'x' 'y' --apply
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --between 'Math.Min(' ', OriginalCap)' 'Math.Max(value, 3)' --apply
.\EditBear.exe edit Item.vb --after 'Public Property Id As Integer' 'Public Property Name As String' --apply
.\EditBear.exe edit A.cs --replace 'int id' 'long id' --next B.vb --replace 'id As Integer' 'id As Long' --apply
.\EditBear.exe extract-types Orders.cs Line Total Catalog.cs Product --apply
.\EditBear.exe implement IItem.cs Item.cs LegacyItem.vb --apply
```

- For a unique C# method, inspect by name. Replace the whole body with statements without outer braces. For `=>` send only the expression without a semicolon. Preserve needed comments inside the body. Use exact edits for overloads, directives or multiline strings.
- Group identical edits across files in one call. Each literal must match exactly once per file unless `--replace=N` specifies a count. `--before` and `--after` copy the anchor line's indentation. Matches include comments and strings.
- Use `--between Start End Text` for long or varying old text. It keeps both anchors and replaces everything inside, including whitespace and comments. Prefer two short single-line fragments, each unique in the entire file. Avoid punctuation alone. On an anchor error, inspect the target and retry with more context. Use `--replace` when the old content must match.
- Use `--next` between groups needing different edits. Each file belongs to one group. Chain its changes before the next separator. Put a single mode flag at the end.
- Use `--preview` instead of `--apply` if targets are uncertain. Patterns match filenames in one directory. `extract-types --all A.cs B.cs --apply` keeps types named after their file. `implement` creates new files from a simple C# property interface. A read-only property triggers a constructor.
- `extract-enums A.cs Status` immediately moves the enum into `Types/`. For a preview or mixed steps use `batch changes.yaml --preview` with the YAML format in the portable README.
- For clear changes, combine apply and the project's usual build in one shell call. Gate the build on `$LASTEXITCODE -eq 0`. Check the paths, byte verification and build result. Run relevant behavior tests. Inspect source on ambiguity or failure.
- On failure check for partial writes or recovery copies before retrying. Use ordinary edits for unsupported work, semantic renames or an unavailable executable. Respect explicit user tool choices.
