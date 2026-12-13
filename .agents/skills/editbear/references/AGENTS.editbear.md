Use the approved local `.\EditBear.exe` for supported C# and VB edits. For missing context use `find Name`, `callers Name` or `inspect File.cs [Method]`. When targets are clear, group edits and the requested build in one PowerShell call.

~~~powershell
.\EditBear.exe edit 'Models/Row?.cs' 'Legacy/Row?.vb' --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Check paths, verified count and build status. For multi-file refactors and generation, consult the EditBear skill. Use ordinary edits for unsupported work. Stop on permission or encryption errors.
