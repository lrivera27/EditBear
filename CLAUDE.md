@AGENTS.md

Favor fewer tokens through testing for quick fixes, even if about 10% slower. Patch simple fixes directly. Use EditBear for search, repeated edits or C# caller changes. Use `edit --each File.cs Api Jobs Web` for the same file in several explicit folders.

After `dotnet build -c Release`, set `$eb` to `./bin/Release/net10.0`. Use `dotnet "$eb/EditBear.dll" focus Name` for context. For many files, `edit --compact ... --preview` groups exact paths. Check the selection and remove `--compact` before applying.

For trusted restored VSTest projects, use `sh "$eb/test.sh" EditBear.Tests -c Release` after either kind of edit. For batches or compiler retries, use `sh "$eb/fix.sh" EditBear.Tests -c Release` plus the arguments after `--summary edit`, ending in `--apply`. Use .ps1 in PowerShell. Keep explicit references on the CLI.

[Install](README.md#use-editbear-in-claude-code) only on explicit request.
