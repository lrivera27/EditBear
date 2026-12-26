using EditBear.Writing;

namespace EditBear.Setup;

public class SetupUseCase(SourceWriter writer)
{
    public SetupResult Execute(string directory, bool preview)
    {
        if (directory.StartsWith("--", StringComparison.Ordinal) || !Directory.Exists(directory))
        {
            return new SetupResult { Error = $"Expected an existing project folder, got '{directory}'." };
        }

        try
        {
            return Configure(directory, preview);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return new SetupResult { Error = failure.Message };
        }
    }

    private SetupResult Configure(string directory, bool preview)
    {
        var folder = Path.GetFullPath(directory);
        foreach (var part in new List<string> { ".agents", "skills", "editbear" })
        {
            folder = Path.Combine(folder, part);
            var info = new DirectoryInfo(folder);
            if (info.LinkTarget != null || File.Exists(folder))
            {
                return new SetupResult { Error = $"Expected a regular folder at '{folder}'." };
            }
        }

        var path = Path.Combine(folder, "SKILL.md");
        if (new FileInfo(path).LinkTarget != null || Directory.Exists(path))
        {
            return Conflict(path);
        }

        var content = Instructions();
        if (File.Exists(path))
        {
            var existing = writer.Read(path);
            return existing == content ? new SetupResult { Path = path, Configured = true } : Conflict(path);
        }

        if (preview)
        {
            return new SetupResult { Path = path };
        }

        var change = new SourceChange { Path = path, Text = content };
        var failure = writer.Apply([change]);
        return new SetupResult { Path = path, Error = failure };
    }

    private SetupResult Conflict(string path)
    {
        return new SetupResult { Error = $"Preserving existing skill at '{path}'. Review it before setup." };
    }

    private string Instructions()
    {
        var assembly = typeof(SetupUseCase).Assembly.Location;
        var cli = assembly.Replace("'", "''");
        var project = FindProject();
        return $$"""
            ---
            name: editbear
            description: Inspect and edit C# and VB.NET source with the offline EditBear CLI.
            ---

            Build EditBear from source before use with the .NET 10 SDK. Run in PowerShell.
            Keep the source checkout available. Stop if the build fails.

            ```powershell
            $cli = '{{cli}}'
            dotnet build '{{project}}' -c Release -o (Split-Path -Parent $cli)
            if ($LASTEXITCODE -ne 0) { throw 'EditBear build failed' }
            dotnet $cli --help
            ```

            Use ordinary tools for simple edits and custom logic. Use EditBear when it saves steps.
            Group lookups with --next and resolve overloads by declared type. For example,
            `dotnet $cli callers 'Store.Load(int)' --next Store.Save`.
            Preview wildcards first. For explicit targets use --summary with --apply, for example
            `dotnet $cli --summary edit A.cs --in Read --replace 25 50 --apply`.
            Check the exit code, paths and verified count. Build on success and run relevant tests.
            After verified writes, end the final reply with one combined 🐻 EditBear line giving
            the changes, verified count and measured time. Report builds and tests separately.

            """.ReplaceLineEndings();
    }

    // Custom artifacts directories need not be below the source project
    private string FindProject([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var folder = Path.GetDirectoryName(source) ?? string.Empty;
        var relative = Path.Combine(folder, "..", "EditBear.csproj");
        var project = Path.GetFullPath(relative);
        return project.Replace("'", "''");
    }
}
