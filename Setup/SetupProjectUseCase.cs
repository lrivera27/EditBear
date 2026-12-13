using System.Text;
using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupProjectUseCase
{
    private static readonly List<string> SkillFiles =
    [
        ".agents/skills/editbear/SKILL.md",
        ".agents/skills/editbear/agents/openai.yaml",
    ];

    public FileEditResult Execute(string project, bool preview)
    {
        if (!Directory.Exists(project))
        {
            return new FileEditResult { Error = "Choose an existing project folder." };
        }

        var result = new FileEditResult();
        try
        {
            var root = Path.GetFullPath(project);
            if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            {
                return new FileEditResult { Error = "Choose the project folder directly instead of a link." };
            }

            // Check every destination before installing either file
            var command = Invocation(root);
            var files = new List<SetupFile>();
            foreach (var relative in SkillFiles)
            {
                var error = Plan(root, relative, command, files);
                if (error.Length > 0)
                {
                    return new FileEditResult { Error = error };
                }
            }

            foreach (var file in files)
            {
                result.Error = preview ? string.Empty : file.Write();
                if (!result.Succeeded)
                {
                    return result;
                }

                result.ChangedFilePaths.Add(file.Path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            result.Error = $"Could not configure EditBear. {error.Message}";
        }

        return result;
    }

    private static string Plan(string root, string relative, string command, List<SetupFile> files)
    {
        var path = root;
        foreach (var part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            if (Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                return $"Setup cannot follow links at '{path}'.";
            }

            if (part != Path.GetFileName(relative) && File.Exists(path))
            {
                return $"Expected a folder at '{path}'.";
            }
        }

        if (Directory.Exists(path))
        {
            return $"Expected a file at '{path}'.";
        }

        var fileName = Path.GetFileName(path);
        var updated = Template(fileName).Replace("dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'", command);
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path);
            return existing.ReplaceLineEndings() == updated.ReplaceLineEndings()
                ? string.Empty
                : $"Customized skill at '{path}'. No files changed. Review it before retrying setup.";
        }

        var bytes = Encoding.UTF8.GetBytes(updated);
        var file = new SetupFile { Path = path, Updated = bytes };
        files.Add(file);
        return string.Empty;
    }

    private static string Template(string name)
    {
        using var stream = typeof(SetupProjectUseCase).Assembly.GetManifestResourceStream(name);
        if (stream == null)
        {
            throw new IOException($"Missing setup resource '{name}'.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Invocation(string root)
    {
        var invocation = Environment.GetCommandLineArgs()[0];
        var executable = Path.GetFullPath(invocation);
        if (executable.IndexOfAny(['\r', '\n', '`', '‘', '’', '‚', '‛']) >= 0)
        {
            throw new IOException("Choose an executable path without smart quotes, backticks or line breaks.");
        }

        var command = executable.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet " : "& ";
        var relative = Path.GetRelativePath(root, executable);
        if (!Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return command + "'." + Path.DirectorySeparatorChar + relative.Replace("'", "''") + "'";
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0 && executable.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return command + "(Join-Path $HOME '" + executable[(home.Length + 1)..].Replace("'", "''") + "')";
        }

        return command + "'" + executable.Replace("'", "''") + "'";
    }
}
