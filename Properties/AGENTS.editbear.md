Use the approved local `.\EditBear.exe` for supported C# and VB edits. With clear targets, start with one PowerShell call. Substitute the requested paths, changes and build command.

For unknown paths use `.\EditBear.exe callers Name` for calls with short source lines, `find Name` for all matches or `references Name` for uses. Pass the bare name. If the lines identify the exact edits, apply and build next. Inspect ambiguous candidates first.

For one non-overloaded C# method, its direct interface and simple calls, use `.\EditBear.exe change-signature 'Service.Load(int)' --add 'bool active' --argument false --apply`. Search starts here or at `--root Directory`. Review unresolved calls before manual edits.

~~~powershell
.\EditBear.exe edit 'Models/Row?.cs' 'Legacy/Row?.vb' --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Use `*` or `?` for filename patterns. List exact paths for a subset. Bracket ranges are unsupported. Property lists accept C# types in both languages. Strings default to empty. Exact searches must match once or use `--replace=N`. Put file-wide edits before `--in Method`. For overloads use declared types, e.g. `--in 'Load(int)'` in C# or `--in 'Load(Integer)'` in VB. Prefix the class if needed. Use `--next File ...` for another group. Check changed paths, verified count and build result. Inspect on ambiguity or failure. For other operations consult the EditBear skill. Use ordinary editing for unsupported work or an unavailable tool.
