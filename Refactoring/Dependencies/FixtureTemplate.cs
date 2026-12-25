using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class FixtureTemplate
{
    public string? Generate(RefactoringPlan plan, DependencyRequest request, INamedTypeSymbol helper)
    {
        var file = helper.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree.FilePath;
        if (file == null || helper.ContainingType != null || !helper.GetMembers("CliPath").OfType<IPropertySymbol>()
            .Any(p => p.IsStatic && p.GetMethod != null && p.Type.SpecialType == SpecialType.System_String))
        {
            return "Expected an accessible static string CliPath property.";
        }

        var ns = helper.ContainingNamespace.IsGlobalNamespace ? "" : $"namespace {helper.ContainingNamespace};";
        var text = $$"""
            #nullable enable
            using System;
            using System.Diagnostics;
            using System.IO;
            using System.Threading.Tasks;

            {{ns}}

            public class {{request.Fixture}}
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
        var directory = Path.GetDirectoryName(file) ?? plan.Root;
        var path = Path.Combine(directory, request.Fixture + ".cs");
        plan.Messages.Add(text);
        plan.Summary.Add($"created {request.Fixture}");
        return plan.Create(path, text, file);
    }
}
