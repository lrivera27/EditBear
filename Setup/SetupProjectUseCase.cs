using System.Text;
using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupProjectUseCase
{
    private const string SkillName = "SKILL.md";
    private const string SkillPath = ".agents/skills/editbear/" + SkillName;

    public FileEditResult Execute(string project, bool preview)
    {
        if (!Directory.Exists(project))
        {
            return new FileEditResult { Error = "Choose an existing project folder." };
        }

        try
        {
            var root = Path.GetFullPath(project);
            var error = ValidatePath(root);
            if (error.Length > 0)
            {
                return new FileEditResult { Error = error };
            }

            var path = Path.GetFullPath(SkillPath, root);
            var command = Invocation(root);
            var skill = RenderSkill(command);
            return Install(path, skill, preview);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new FileEditResult { Error = $"Could not configure EditBear. {error.Message}" };
        }
    }

    private static string ValidatePath(string root)
    {
        if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
        {
            return "Choose the project folder directly instead of a link.";
        }

        var path = root;
        foreach (var part in SkillPath.Split('/'))
        {
            path = Path.Combine(path, part);
            if (Path.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                return $"Setup cannot follow links at '{path}'.";
            }

            if (part != SkillName && File.Exists(path))
            {
                return $"Expected a folder at '{path}'.";
            }
        }

        return Directory.Exists(path) ? $"Expected a file at '{path}'." : string.Empty;
    }

    private static string RenderSkill(string command)
    {
        using var stream = typeof(SetupProjectUseCase).Assembly.GetManifestResourceStream(SkillName);
        if (stream == null)
        {
            throw new IOException($"Missing setup resource '{SkillName}'.");
        }

        using var reader = new StreamReader(stream);
        var template = reader.ReadToEnd();
        return template.Replace("dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'", command);
    }

    private static FileEditResult Install(string path, string skill, bool preview)
    {
        var result = new FileEditResult();
        if (File.Exists(path))
        {
            var existing = File.ReadAllText(path);
            if (existing.ReplaceLineEndings() != skill.ReplaceLineEndings())
            {
                result.Error = $"Customized skill at '{path}'. No files changed. Review it before retrying setup.";
            }

            return result;
        }

        if (!preview)
        {
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            var bytes = Encoding.UTF8.GetBytes(skill);
            FileWriter.Write(path, bytes);
            if (!FileContent.Matches(path, bytes))
            {
                result.Error = $"Verification failed for '{path}'.";
                return result;
            }
        }

        result.ChangedFilePaths.Add(path);
        return result;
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
