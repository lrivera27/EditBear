@AGENTS.md

Favor fewer tokens through testing for quick fixes, even if about 10% slower. Patch simple fixes directly. Use EditBear for search, repeated edits or C# caller changes.

After `dotnet build -c Release`, use `dotnet ./bin/Release/net10.0/EditBear.dll focus Name` for context. For either route, test restored projects with `sh ./bin/Release/net10.0/test.sh EditBear.Tests -c Release` or the adjacent `test.ps1` in PowerShell.

[Install](README.md#use-editbear-in-claude-code) only on explicit request.
