---
name: editbear
description: Use for supported C# or VB.NET changes on Windows or Linux when one command can update callers, group edits or verify writes offline.
---

Inspect only missing context. Prefer one semantic command when it covers the change and its callers. Batch related exact edits with `edit ... --next ...`. Use ordinary tools for unsupported work. Use absolute or `../` paths across worktrees.

From a clone with the .NET 10 SDK, build once at its root with `dotnet build -c Release`. Set `cli` to the absolute path of `bin/Release/net10.0/EditBear.dll`. Run `dotnet "$cli" COMMAND` from the target project. Use `map` if you need an overview.

~~~powershell
$cli = (Resolve-Path ./bin/Release/net10.0/EditBear.dll).Path
dotnet $cli --summary edit ../App/A.cs --in 'Read(int)' --replace 25 30 --apply
if ($LASTEXITCODE -eq 0) { dotnet build ../App/App.csproj --no-restore }
~~~

For explicit targets, use `--summary COMMAND --apply` once. Build each affected project after success in the same shell call, then run relevant tests. Preview wildcards and permanent deletes first. `[]` optional, `|` alternatives.

~~~text
map [dir]
add-using Page.cs Widget --preview  # --apply after review
# Or pipe build output to add-using --from-build --preview.
definition Page.cs 12 18  # C# method or type at a use, 1-based line and column
# Path only after first name.
find|definitions Name [path] --next Other  # bare names only
references|callers 'Store.Load(int)' [path] --next Store.Save
inspect A.cs [--outline] 'A.Read(int)' Save --next B.vb 'Load(Integer)' --around TEXT
  # File alone for outlines and interfaces.
inspect A.cs 'Read(int)'  # Returns the declaration and body. Reuse both.
inspect A.cs --constructor 'A(int)' --next A.cs --field A._id
inspect A.cs [Read] --comments  # includes XML docs, even on interfaces
diagnostics  # pipe build log

# Repeat edits. Unique anchors. --in selects body code.
edit A.cs --in Run --replace 25 30 --next B.cs --in Run --replace 25 30 --apply
  --replace '"old"' '"new"'
  --replace-comment Old New  # comments only. --in includes attached docs. =N for counts.
  --next C.vb --properties 'int Rank' 'string Name'
  --before|--after Anchor Text | --between Left Right Text
  --body Method Code  # For => expression only. Blocks omit braces.
  --add-method Declaration | --property 'int Id'
  --add-dependency IClock --position 1  # alias --inject
  --in Run --rename x id | --extract Helper | --extract-lines 8-14 Helper  # file lines

# C# refactors include callers. End with [--root DIR] --apply or --preview.
rename Store.Load Fetch
change-calls 'Store.Load(int)' --argument 1 --replace 25 50 [--rename-method Fetch]
change-signature 'Store.Load(int)' --add 'bool log' --argument false [--replace-argument 1 25 50] [--rename-method Fetch]
  # or --rename old new | --remove unused | --reorder b,a
add-dependency Store IClock --argument clock [--position 1] [--param-doc 'Clock for timestamps.']  # alias inject
  # Or --argument context.Clock for one readable instance property at every call.
  # Supply plain text only for existing ordered /// <param> docs. Omit --param-doc to leave the new entry empty.
extract-interface Store.cs IStore.cs
refactor STEP --then STEP  # refactors or edit, updated names

create-service Services/Report.cs App.Services --like Program.cs App.Clock --inject App.Clock [App.Logger ...]  # see --help for DI references
create-classes Models App.Models Item Order [--public|--internal] [--plain|--sealed|--abstract|--static] [--next ...]
implement IItem.cs Item.cs Legacy.vb --constructor --apply
  # read-only needs --constructor. Recheck with --verify instead of --apply.
propagate 'string Title' Model.cs Dto.cs --map To.cs From.cs
extract-types Orders.cs Item Order  # or --all Orders.cs
extract-enums Orders.cs Status --apply  # writes Types/Status.cs even without mode
move-method A.cs Read B.cs [--after Init]
move-method Old.cs 'Old.Render(int)' New.cs --update-callers --preview  # static method, one project
move-tests A.cs One Two B.cs [--before Save]
move-file A.cs Tests/A.cs
delete-files Old.cs Old.vb --preview
setup [dir]
~~~

Optional `edit` flags before files include `--check-format` and `--details`. For external references in supported net8.0/net10.0 projects, see `edit --help project-references` to capture a trusted snapshot. EditBear does not run build targets. Multiline snippets can be pre-indented. Writes can fail independently.

Use signatures for overloads and both change commands. Original positions start at 1. Put trusted `--reference Lib.dll` before the command. Delete explicit paths only. Stop on permission or encryption errors.

After writes check verified paths, skip routine rereads and end the final reply with the timed 🐻 line. Report builds/tests separately.
