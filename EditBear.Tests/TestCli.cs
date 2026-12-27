using System.Diagnostics;
using System.Text;
using EditBear.Editing;
using NUnit.Framework;

namespace EditBear.Tests;

internal static class TestCli
{
    public static string CliPath { get; } = Environment.GetEnvironmentVariable("EDITBEAR_TEST_CLI")
        ?? typeof(EditingCommand).Assembly.Location;

    public static Process Start(
        string workingDirectory,
        List<string> arguments,
        string? profileDirectory = null)
    {
        // Profile assertions depend on the test project's configuration, even during native CLI runs
        var cli = profileDirectory == null ? CliPath : typeof(EditingCommand).Assembly.Location;
        var managed = cli.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var start = new ProcessStartInfo(managed ? "dotnet" : cli)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        start.Environment["EDITBEAR_PROFILE"] = profileDirectory;

        if (managed)
            start.ArgumentList.Add(cli);

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return Process.Start(start) ?? throw new InvalidOperationException("Could not start the test CLI.");
    }

    public static async Task<string> Run(
        string workingDirectory,
        List<string> arguments,
        int expectedExitCode,
        string input = "",
        string? profileDirectory = null)
    {
        using var process = Start(workingDirectory, arguments, profileDirectory);
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync(timeout.Token);

        var output = await stdout;
        var error = await stderr;
        Assert.That(process.ExitCode, Is.EqualTo(expectedExitCode), error);

        return output + error;
    }
}
