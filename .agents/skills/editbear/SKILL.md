---
name: editbear
description: Batch C# and VB.NET edits and migrate callers offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source build bin/Release/net10.0/EditBear.dll. Use ordinary patches for new logic and tests. Keep interdependent changes in one patch when a command covers only part of the change. Prefix EditBear writes with `--summary` and end with `--apply`. When targets are explicit, start with the matching command and build on success in one shell call. Check reported paths and counts. Skip extra reads and repeat builds unless something is unclear. Preview wildcards, --map-all, add-using and deletes first.

~~~text
--summary edit A.cs B.vb --in=8 'Get*' --replace 25 50 --preview
change-signature 'Job.Load(string)' --thread token --from CancellationToken.None --apply
change-signature Store.Send --group verbose 'SendOptions options' --apply
rename 'Api.Get*' 'Fetch*' --expect 8 --preview
propagate Order View --properties 'decimal Tax' 'string? Note' --map-all --set View.Tax 'value * 100m' --preview
implement IItem.cs Item.cs Old.vb --constructor --apply
extract-types --all Models.cs Orders.cs --apply
~~~

Use `--in 'Read(int)'` in C# or `--in 'Read(Integer)'` in VB. For overloads, give all declared types without parameter names. Keep consecutive replacements together under that selector.

For restored C# tests, try ordinary `edit` first. Supported projects resolve packages and direct sibling sources before a successful build. For missing types see `edit --help project-references`. In Windows Git Bash prefix commands containing `//` or `///` arguments with `MSYS2_ARG_CONV_EXCL='//'` to preserve the slashes.

C# renames and signature changes cover contracts and callers. `--thread` replaces one argument and forwards a value from existing parameters by type through intermediate methods. `--group` moves the named parameter and all following ones into a new class. Mappings copy both ways. Repeat `--set` for each transformed destination.

For missing details use `--help COMMAND` or `COMMAND --help`. `change-signature --add` needs a matching literal. Stop on access or encryption errors. Report checks separately and end the final reply with one timed 🐻 line for verified writes.
