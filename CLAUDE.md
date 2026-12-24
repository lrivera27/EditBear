@AGENTS.md

Patch simple fixes directly. Favor fewer tokens through validation even if 10% slower. Skip setup for one quiet check. Use EditBear for search, batches and C# caller changes.

After `dotnet build -c Release`, set `$eb` to `./bin/Release/net10.0`. Use `dotnet "$eb/EditBear.dll" focus Name`, `edit --help in replace` or `edit --each File.cs Api Jobs Web`. Review `edit --compact ... --preview` and remove `--compact` before applying.

For trusted restored VSTest projects use `sh "$eb/test.sh" EditBear.Tests -c Release` after any patch. For batches and compiler retries use `sh "$eb/fix.sh" EditBear.Tests -c Release` plus edit arguments ending in `--apply`. Either script accepts `--build-only App` instead of the test project. Use .ps1 in PowerShell. Keep explicit references on the CLI.

[Install](README.md#use-editbear-in-claude-code) only on explicit request.
