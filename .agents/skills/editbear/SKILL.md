---
name: editbear
description: Batch C# and VB.NET edits and migrate callers offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'`. From source build bin/Release/net10.0/EditBear.dll with .NET 10. Use `--help` or `--help COMMAND`.

`--summary edit A.cs B.vb --in=8 'Get*' --replace 25 50 --preview`

Use `--in Read` for one method. Preview wildcards, add-using and deletes before `--apply`. Check paths and counts. Stop on access or encryption errors. Build on success. Report checks separately and end the final reply with one timed 🐻 line.
