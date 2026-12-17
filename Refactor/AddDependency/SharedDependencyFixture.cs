using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace EditBear.Refactor;

internal static class SharedDependencyFixture
{
    internal static string Create(
        RefactorProject project,
        SharedDependencyRequest request,
        INamedTypeSymbol? launcher,
        List<string> context)
    {
        if (launcher is not { IsStatic: true, IsGenericType: false, IsFileLocal: false, ContainingType: null }
            || launcher.DeclaringSyntaxReferences is not [var reference] || !HasCliPath(launcher))
        {
            return "Use --fixture with test calls to one source helper exposing a static string CliPath. Omit --fixture for lookup only.";
        }

        var name = request.FixtureName;
        var scope = launcher.ContainingNamespace;
        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
            || scope.GetMembers(name).Any())
        {
            return "Use an unused, unqualified test class name with --fixture.";
        }

        var tree = reference.SyntaxTree;
        var owner = tree.FilePath;
        var directory = Path.GetDirectoryName(owner);
        if (directory == null)
        {
            return "Choose a test helper in a source directory.";
        }

        var destination = Path.Combine(directory, name + ".cs");
        var original = tree.GetText().ToString();
        var newline = FileContent.GetLineBreak(original);
        var qualifier = launcher.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var header = scope.IsGlobalNamespace ? string.Empty : $"namespace {scope};{newline}{newline}";
        var source = Source(request, header, qualifier, newline);
        var error = project.Generate(owner, destination, source);
        if (error.Length > 0)
        {
            return error;
        }

        var path = Path.GetRelativePath(Environment.CurrentDirectory, destination);
        context.Add($"New fixture  {path}  {name}");
        context.Add("Add the test framework import and replace // Tests inside the class. System.IO, System.Text and System.Threading.Tasks are imported.");
        context.Add("Await InDirectory(Func<string, Task> test) to pass a fresh temporary directory to the callback and clean up afterwards.");
        context.Add($"Run(string root, string? value, int expectedExitCode, params string[] args) sets {request.EnvironmentKey} in the child only.");
        context.Add("Await Run for combined output. It checks the exit code. A null value removes the setting.");
        return string.Empty;
    }

    private static bool HasCliPath(INamedTypeSymbol launcher)
    {
        return launcher.GetMembers("CliPath") is [IPropertySymbol
        {
            IsStatic: true,
            Type.SpecialType: SpecialType.System_String,
            GetMethod.DeclaredAccessibility: Accessibility.Public or Accessibility.Internal,
        }];
    }

    private static string Source(
        SharedDependencyRequest request,
        string header,
        string qualifier,
        string newline)
    {
        // Keep the runner independent of a particular test framework and leave assertions to the caller
        var template = $$"""
            using System;
            using System.Diagnostics;
            using System.IO;
            using System.Text;
            using System.Threading;
            using System.Threading.Tasks;

            {{header}}public class {{request.FixtureName}}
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
                        directory.Delete(recursive: true);
                    }
                }

                private static async Task<string> Run(
                    string root,
                    string? value,
                    int expectedExitCode,
                    params string[] args)
                {
                    const string setting = "{{request.EnvironmentKey}}";
                    const int timeoutSeconds = 30;
                    var cli = {{qualifier}}.CliPath;
                    if (string.IsNullOrWhiteSpace(cli))
                    {
                        throw new InvalidOperationException("The test launcher did not supply a CLI path.");
                    }

                    var managed = cli.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
                    var start = new ProcessStartInfo(managed ? "dotnet" : cli)
                    {
                        WorkingDirectory = root,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };

                    if (managed)
                    {
                        start.ArgumentList.Add(cli);
                    }

                    foreach (var argument in args)
                    {
                        start.ArgumentList.Add(argument);
                    }

                    if (value == null)
                    {
                        start.Environment.Remove(setting);
                    }
                    else
                    {
                        start.Environment[setting] = value;
                    }

                    using var process = Process.Start(start);
                    if (process == null)
                    {
                        throw new InvalidOperationException($"Cannot start '{cli}'.");
                    }

                    process.StandardInput.Close();
                    var output = process.StandardOutput.ReadToEndAsync();
                    var error = process.StandardError.ReadToEndAsync();
                    var limit = TimeSpan.FromSeconds(timeoutSeconds);
                    using var timeout = new CancellationTokenSource(limit);
                    try
                    {
                        await process.WaitForExitAsync(timeout.Token);
                    }
                    catch (OperationCanceledException) when (timeout.IsCancellationRequested)
                    {
                        if (!process.HasExited)
                        {
                            process.Kill(entireProcessTree: true);
                        }

                        throw new TimeoutException($"'{cli}' exceeded {timeoutSeconds} seconds.");
                    }

                    var text = await output + await error;
                    if (process.ExitCode != expectedExitCode)
                    {
                        throw new InvalidOperationException($"Expected exit {expectedExitCode}, got {process.ExitCode}. {text}");
                    }

                    return text;
                }
            }
            """;
        return template.ReplaceLineEndings(newline) + newline;
    }
}
