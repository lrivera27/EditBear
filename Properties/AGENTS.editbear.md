Use the approved local `.\EditBear.exe` for supported C# and VB edits. With clear targets, start with one PowerShell call. For multiple operations run the commands below in order as needed, stopping on a nonzero exit. Inspect only missing context or failures.

For unknown paths use `.\EditBear.exe callers Name` for calls with short source lines, `find Name` for all matches or `references Name` for uses. Pass the bare name. If the lines identify the exact edits, apply and build next. Inspect ambiguous candidates first.

Use `map` for project dependencies. For simple C# methods and constructors the CLI discovers direct callers and the method's interface. Include all affected files under the current directory or add `--root Directory` before `--apply`. Pass a sibling filename for interface extraction. Adapt these examples to the task.

~~~powershell
.\EditBear.exe map
.\EditBear.exe rename Service.Load Fetch --apply
.\EditBear.exe change-calls 'Service.Fetch(int)' --argument 1 --replace 25 50 --apply
.\EditBear.exe change-signature 'Service.Fetch(int)' --add 'bool active' --argument false --apply
.\EditBear.exe inject Service IClock --argument clock --apply
.\EditBear.exe propagate 'string Title' Model.cs Dto.cs --map Mapper.cs --apply
.\EditBear.exe extract-interface Model.cs IModel.cs --apply
.\EditBear.exe edit Item.vb --in Cost --rename fee baseFee --extract Calculate --apply
.\EditBear.exe edit 'Models/Row?.cs' 'Legacy/Row?.vb' --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Use `*` or `?` for filename patterns. List exact paths for a subset. Bracket ranges are unsupported. Property lists accept C# types in both languages. Strings default to empty. Exact searches must match once or use `--replace=N`. Put file-wide edits before `--in Method`. For overloads use declared types, e.g. `--in 'Load(int)'` in C# or `--in 'Load(Integer)'` in VB. Prefix the class if needed. Use `--next File ...` for another group. Check changed paths, verified count and build result. Inspect on ambiguity or failure. For other operations consult the EditBear skill. Use ordinary editing for unsupported work or an unavailable tool.
