using EditBear.Writing;

namespace EditBear.Setup;

public class InstallSkillUseCase(SourceWriter writer) : IUseCase<InstallSkillRequest, InstallSkillResult>
{
    public Result<InstallSkillResult> Execute(InstallSkillRequest request)
    {
        // Require an existing project before resolving its local skill folder
        var directory = request.Directory;

        if (!Directory.Exists(directory))
            return new Result<InstallSkillResult>.Failure($"Expected an existing project folder, got '{directory}'.");

        try
        {
            // Reject links and files along the destination path
            var folder = Path.GetFullPath(directory);

            foreach (var part in new List<string> { ".agents", "skills", "editbear" })
            {
                folder = Path.Combine(folder, part);

                if (!IsSkillDirectory(folder))
                    return new Result<InstallSkillResult>.Failure($"Expected a regular folder at '{folder}'.");
            }

            var path = Path.Combine(folder, "SKILL.md");

            // Check the existing content before creating a new skill
            return Install(path, request.Preview);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return new Result<InstallSkillResult>.Failure(failure.Message);
        }
    }

    private bool IsSkillDirectory(string folder)
    {
        var info = new DirectoryInfo(folder);

        return info.LinkTarget == null && !File.Exists(folder);
    }

    private Result<InstallSkillResult> Install(string path, bool preview)
    {
        var file = new FileInfo(path);

        if (file.LinkTarget != null || Directory.Exists(path))
            return Conflict(path);

        var content = Instructions();

        if (File.Exists(path))
        {
            var existing = writer.Read(path);

            return existing == content ? Success(path, SkillInstallationStatus.Configured) : Conflict(path);
        }

        if (preview)
            return Success(path, SkillInstallationStatus.Preview);

        var change = new SourceChange { Path = path, Text = content };
        var written = writer.Apply([change]);

        if (written is Result<List<WriteOutcome>>.Failure { PartialResult: [{ Replaced: true }] } failed)
        {
            var partial = new InstallSkillResult { Path = path, Status = SkillInstallationStatus.Unverified };

            return new Result<InstallSkillResult>.Failure(failed.Error, partial);
        }

        if (written is Result<List<WriteOutcome>>.Failure failure)
            return failure.Propagate<InstallSkillResult>();

        return Success(path, SkillInstallationStatus.Installed);
    }

    private Result<InstallSkillResult> Success(string path, SkillInstallationStatus status)
    {
        var result = new InstallSkillResult { Path = path, Status = status };

        return new Result<InstallSkillResult>.Success(result);
    }

    private Result<InstallSkillResult> Conflict(string path)
    {
        return new Result<InstallSkillResult>.Failure($"Preserving existing skill at '{path}'. Review it before setup.");
    }

    private string Instructions()
    {
        var managed = System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported;
        var path = managed
            ? Path.Combine(AppContext.BaseDirectory, "EditBear.dll")
            : Environment.ProcessPath ?? throw new IOException("Missing EditBear executable path.");
        var cli = ScriptPath(path);
        var startup = managed ? BuildInstructions(cli) : $"$cli = '{cli}'";
        var command = managed ? "dotnet $cli" : "& $cli";
        var instructions = $$"""
            ---
            name: editbear
            description: Inspect and edit C# and VB.NET source with the offline EditBear CLI.
            ---

            Run in PowerShell from the common root of the code and tests.

            ```powershell
            {{startup}}
            ```

            Use ordinary tools for simple edits. For checked batches append one example to `{{command}}`.

            - `callers 'Store.Load(int)' --next Store.Save` uses declared parameter types.
            - `--summary edit Api/Tax.cs --replace 25 30 --next Tests/TaxTests.cs --replace 25 30 --apply` checks restored projects together.
            - `rename Color.Red Crimson --preview` renames a C# member. Use `edit A.cs --in Read --rename x count --diff` for a local.
            - `change-signature 'Store.Load(int)' --add 'bool log' --argument false --diff` updates callers. Chain steps with `refactor ... --then ...` and one mode.

            Preview wildcards first. Use --preview for paths or --diff for edit or refactor lines.
            Use --in for code inside method bodies. Apply explicit targets with --summary and --apply.
            Batch examples with `--help edit rename` or `--help rename --rename --next --diff`. Get details with `edit --help in replace`.
            Check the exit code, paths and verified count. Build on success and run relevant tests.
            After verified writes, end the final reply with one combined 🐻 EditBear line giving
            the changes, verified count and measured time. Report builds and tests separately.

            """;

        return instructions.ReplaceLineEndings();
    }

    private string BuildInstructions(string cli)
    {
        var path = FindProject();

        if (!File.Exists(path))
            return $"$cli = '{cli}'";

        var project = ScriptPath(path);

        return $$"""
            $cli = '{{cli}}'
            dotnet build '{{project}}' -c Release -o (Split-Path -Parent $cli)
            if ($LASTEXITCODE -ne 0) { throw 'EditBear build failed' }
            """;
    }

    private string ScriptPath(string path)
    {
        if (path.IndexOfAny(['\r', '\n', '`', '‘', '’', '‚', '‛']) >= 0)
            throw new IOException("Choose a path without smart quotes, backticks or line breaks.");

        return path.Replace("'", "''");
    }

    // Custom artifacts directories need not be below the source project
    private string FindProject([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var folder = Path.GetDirectoryName(source) ?? string.Empty;
        var relative = Path.Combine(folder, "..", "..", "EditBear.csproj");

        return Path.GetFullPath(relative);
    }
}
