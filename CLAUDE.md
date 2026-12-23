@AGENTS.md

Favor fewer tokens through testing for quick fixes, even if about 10% slower. Patch simple fixes directly. Use EditBear for search, repeated edits or C# caller changes. Use `edit --each File.cs Api Jobs Web` for the same file in several explicit folders.

After `dotnet build -c Release`, use `dotnet ./bin/Release/net10.0/EditBear.dll focus Name` for context. For either route, test with `sh ./bin/Release/net10.0/test.sh EditBear.Tests -c Release`. To edit then test, use `sh ./bin/Release/net10.0/fix.sh EditBear.Tests -c Release` followed by the arguments after `--summary edit`, ending in `--apply`. Use .ps1 in PowerShell. Only use the scripts with trusted restored VSTest projects. Keep explicit references on the CLI.

[Install](README.md#use-editbear-in-claude-code) only on explicit request.
