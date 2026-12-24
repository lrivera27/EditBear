@AGENTS.md

Favor fewer tokens through testing for quick fixes, even if about 10% slower. Patch simple fixes directly. Use EditBear for search, repeated edits or C# caller changes. Use `edit --each File.cs Api Jobs Web` for the same file in several explicit folders.

After `dotnet build -c Release`, set `$eb` to `./bin/Release/net10.0`. Use `dotnet "$eb/EditBear.dll" focus Name` for context. Ask for just the options needed with `edit --help in replace`. For many files, `edit --compact ... --preview` groups exact paths. Check the selection and remove `--compact` before applying.

For one quiet check, use the usual SDK command if you would need to build EditBear or load the skill first. For trusted restored VSTest projects, use `sh "$eb/test.sh" EditBear.Tests -c Release` after either kind of edit. For batches or when a compiler check before writing could save a retry, use `sh "$eb/fix.sh" EditBear.Tests -c Release` plus the arguments after `--summary edit`, ending in `--apply`. Use .ps1 in PowerShell. Keep explicit references on the CLI.

[Install](README.md#use-editbear-in-claude-code) only on explicit request.
