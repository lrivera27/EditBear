---
name: editbear
description: Find related code and tests and batch C# and VB.NET edits offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source build bin/Release/net10.0/EditBear.dll.

Start with the supplied focus excerpts. If absent, use `focus SaveOrder OrderStore 'price <'` once with 2–5 existing names or literals for code and tests together. Edit as soon as the relevant behavior and test pattern are clear. Group any missing reads. Use `inspect A.cs --overloads Load --next B.vb Save` for a whole method family and another method. In PowerShell use rg -g for globs.

For custom behavior, patch the implementation and regression tests together. For mechanical changes, use one EditBear batch. --replace expects one exact match per file. For uneven counts, preview --replace-total Old New and apply with --replace-total=N using the reported group total. In files with #if, use file-wide replacements and count all branches. Give declared types for single overloads. Preview wildcards, --map-all, add-using and deletes first.

~~~text
--summary edit A.cs --replace=2 old new --next B.vb --in 'Read(Integer)' --replace 25 50 --apply
edit Client.cs --in=8 'Get*' --replace 25 50 --preview
change-signature 'Job.Load(string)' --thread token --from CancellationToken.None --apply
change-signature Store.Send --group verbose 'SendOptions options' --apply
rename 'Api.Get*' 'Fetch*' --expect 8 --preview
propagate Order View --properties 'decimal Tax' --map-all --set View.Tax 'value * 100m' --preview
implement IItem.cs Item.cs Old.vb --constructor --apply
extract-types --all Models.cs Orders.cs --apply
~~~

Prefix writes with --summary. Check exit status before the next command, then paths and counts. Stop on access or encryption errors. Run requested tests once on success. They already build unless given --no-build. See `edit --help replace` or `edit --help project-references`. In Windows Git Bash prefix commands containing // or /// arguments with `MSYS2_ARG_CONV_EXCL='//'`.

Report builds separately. For verified EditBear writes end the final reply with one timed 🐻 line.
