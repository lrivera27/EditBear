# EditBear design

EditBear gives coding agents compact commands for repeatable source edits. The agent decides what to change, EditBear does the mechanical work, and the agent reviews the result.

## V1

C# comes first. A UTF-8 YAML batch can extract named top-level enums from files with file-scoped namespaces into a sibling `Types` folder. Each enum gets its own file and keeps its namespace.

~~~yaml
steps:
  - extract-enums:
      from: Orders/Order.cs
      names: [OrderStatus, OrderPriority]
~~~

~~~powershell
dotnet run -- batch .\edits.yaml --preview
dotnet run -- batch .\edits.yaml --apply
~~~

Paths are relative to the batch file. Preview lists affected paths without writing. Apply validates the whole batch and rejects overlapping edits before writing. It applies steps in order, so a write failure can leave earlier steps applied.

The standalone commands still support class previews and single-file enum extraction.

## Architecture

- The CLI reads the supported YAML shape, resolves paths, and reports results. Direct and batch extraction share the same use case.
- Each operation owns its vertical slice and exposes `Execute`. Add a thin `Orchestrate` boundary when distinct use cases need to coordinate.
- Production uses the .NET standard library. NUnit covers behavior, including the CLI. See [AGENTS.md](AGENTS.md) for code conventions.

## Direction

Measure total agent tokens and elapsed time against equivalent direct edits. Grow the command set around recurring work. Keep the CLI as the first interface and add a thin MCP adapter if a client needs it. VB.NET and other languages can follow once the workflow proves useful.
