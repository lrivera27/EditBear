---
name: editbear
description: Find related code and tests and batch C# and VB.NET edits offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source build bin/Release/net10.0/EditBear.dll.

For a feature or fix, use the supplied focus excerpts. If absent, run `focus SaveOrder OrderStore 'price <'` once with 2–5 distinctive existing names or literals from the task. It returns code and tests together. Group missing reads into one call. For exact methods use `inspect A.cs Load --next B.vb Save`. In PowerShell use rg -g for globs.

For custom logic and regression tests, use one patch covering both. Use EditBear writes for mechanical changes. Prefix writes with `--summary`. A replacement requires one exact match per file. Use `--replace=2` for exactly two. Give declared types for overloads. Preview wildcards, --map-all, add-using and deletes first.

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

For clear targets apply and verify on success in one shell call. Run requested tests once. They already build unless given --no-build. Use `edit --help replace` for details or `edit --help project-references` for missing types. In Windows Git Bash prefix commands containing // or /// arguments with `MSYS2_ARG_CONV_EXCL='//'`.

Check paths and counts. Stop on access or encryption errors. Report builds separately. For verified EditBear writes end the final reply with one timed 🐻 line.
