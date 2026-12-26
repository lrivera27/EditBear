using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class GenerateFixtureUseCase : IUseCase<GenerateFixtureRequest, SourceChange>
{
    public Result<SourceChange> Execute(GenerateFixtureRequest request)
    {
        // Require a top-level source helper with a usable CLI path
        var helper = request.Helper;
        var file = helper?.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree.FilePath;

        // Validate the CLI property before rendering the template
        if (helper == null || file == null || helper.ContainingType != null || !HasCliPath(helper))
            return new Result<SourceChange>.Failure("Expected an accessible static string CliPath property.");

        // Inherit the helper source encoding and namespace
        var options = request.Options;
        var text = Render(options, helper);
        var directory = Path.GetDirectoryName(file) ?? options.Project.Root;
        var path = Path.Combine(directory, options.Name + ".cs");

        // Check the destination against the disk and earlier refactoring steps
        return options.Project.CreateFile(path, text, file);
    }

    private bool HasCliPath(INamedTypeSymbol helper)
    {
        if (helper.IsFileLocal)
            return false;

        return helper
            .GetMembers("CliPath")
            .OfType<IPropertySymbol>()
            .Any(property =>
            {
                var readable = property.GetMethod?.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal
                    or Accessibility.ProtectedOrInternal;

                return property.IsStatic && readable && property.Type.SpecialType == SpecialType.System_String;
            });
    }

    private string Render(FixtureOptions request, INamedTypeSymbol helper)
    {
        var ns = helper.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {helper.ContainingNamespace};";

        var template = $$"""
            #nullable enable
            using System;
            using System.Diagnostics;
            using System.IO;
            using System.Threading.Tasks;

            {{ns}}

            public class {{request.Name}}
            {
                // Tests

                private static async Task InDirectory(Func<string, Task> test)
                {
                    var directory = Directory.CreateTempSubdirectory();
                    try
                    {
                        await test(directory.FullName);
                    }
                    finally
                    {
                        directory.Delete(true);
                    }
                }

                private static async Task<string> Run(
                    string root,
                    string? value,
                    int expected,
                    params string[] arguments)
                {
                    var path = {{helper.Name}}.CliPath;
                    var managed = path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                    var start = new ProcessStartInfo(managed ? "dotnet" : path)
                    {
                        WorkingDirectory = root,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    if (managed)
                    {
                        start.ArgumentList.Add(path);
                    }

                    foreach (var argument in arguments)
                    {
                        start.ArgumentList.Add(argument);
                    }

                    if (value == null)
                    {
                        start.Environment.Remove("{{request.Key}}");
                    }
                    else
                    {
                        start.Environment["{{request.Key}}"] = value;
                    }

                    using var process = Process.Start(start) ?? throw new InvalidOperationException();
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    await process.WaitForExitAsync();
                    var text = await output + await error;
                    if (process.ExitCode != expected)
                    {
                        throw new InvalidOperationException(text);
                    }

                    return text;
                }
            }
            """;

        return template.ReplaceLineEndings("\n");
    }
}
