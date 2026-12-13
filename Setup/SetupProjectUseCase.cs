using EditBear.ExtractEnums;
using EditBear.FileEdits;

namespace EditBear.Setup;

internal class SetupProjectUseCase
{
    private const string Start = "<!-- EditBear managed instructions -->";
    private const string End = "<!-- End EditBear -->";

    public FileEditResult Execute(string project, bool preview)
    {
        var result = new FileEditResult();
        if (!Directory.Exists(project))
        {
            result.Error = "Choose an existing project folder.";
            return result;
        }

        try
        {
            var root = Path.GetFullPath(project);
            if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            {
                result.Error = "Choose the project folder directly instead of a link.";
                return result;
            }

            var command = Invocation(root);
            var files = new List<SetupFile>();
            var targets = new List<string>
            {
                ".agents/skills/editbear/SKILL.md",
                ".agents/skills/editbear/agents/openai.yaml",
                "AGENTS.md",
            };
            foreach (var relative in targets)
            {
                result.Error = Plan(root, relative, command, files);
                if (!result.Succeeded)
                {
                    return result;
                }
            }

            foreach (var file in files)
            {
                if (!preview)
                {
                    result.Error = file.Write();
                    if (!result.Succeeded)
                    {
                        return result;
                    }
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

        if (Directory.Exists(path) || Path.Exists(ExtractionFileWriter.SourceBackupPath(path)))
        {
            return $"Review the existing folder or recovery copy for '{path}'.";
        }

        var original = File.Exists(path) ? File.ReadAllBytes(path) : null;
        var existing = FileContent.Decode(original ?? [], out var encoding);
        if (existing.Contains('\0'))
        {
            return $"Review the encoding of '{path}' before setup.";
        }

        var updated = string.Empty;
        if (relative == "AGENTS.md")
        {
            var newline = existing.Contains("\r\n") ? "\r\n" : existing.Contains('\n') ? "\n" : Environment.NewLine;
            var rule = Template("AGENTS.editbear.md").TrimEnd().ReplaceLineEndings(newline);
            var block = Start + newline + rule.Replace(@".\EditBear.exe", command) + newline + End;
            var start = existing.IndexOf(Start, StringComparison.Ordinal);
            var end = existing.IndexOf(End, StringComparison.Ordinal);
            if (start < 0 && end < 0)
            {
                updated = existing + (existing.Length == 0 ? string.Empty : newline + newline) + block + newline;
            }
            else if (start >= 0 && end > start && start == existing.LastIndexOf(Start, StringComparison.Ordinal)
                && end == existing.LastIndexOf(End, StringComparison.Ordinal))
            {
                updated = existing[..start] + block + existing[(end + End.Length)..];
            }
            else
            {
                return "Review the incomplete or duplicate EditBear markers in AGENTS.md.";
            }
        }
        else
        {
            updated = Template(Path.GetFileName(path));
            if (original != null && existing.ReplaceLineEndings() != updated.ReplaceLineEndings())
            {
                return $"Customized skill at '{path}'. No files changed. Review it before retrying setup.";
            }
        }

        if (existing.ReplaceLineEndings() != updated.ReplaceLineEndings())
        {
            if (original != null)
            {
                var error = NewFileWriter.ValidateReplacement(path);
                if (error.Length > 0)
                {
                    return error;
                }
            }

            files.Add(new SetupFile { Path = path, Original = original, Updated = FileContent.Encode(updated, encoding) });
        }

        return string.Empty;
    }

    private static string Template(string name)
    {
        using var stream = typeof(SetupProjectUseCase).Assembly.GetManifestResourceStream(name);
        using var reader = new StreamReader(stream ?? throw new IOException($"Missing setup resource '{name}'."));
        return reader.ReadToEnd();
    }

    private static string Invocation(string root)
    {
        var executable = Path.GetFullPath(Environment.GetCommandLineArgs()[0]);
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
