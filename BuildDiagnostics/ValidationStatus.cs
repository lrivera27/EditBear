using System.Globalization;

namespace EditBear.BuildDiagnostics;

internal class ValidationStatus(string command, int? supplied)
{
    private readonly string _ending = $"dotnet {command} exit code ";
    private bool _received;

    public int? ExitCode { get; private set; } = supplied;

    // Status 256 would become success on a shell that keeps only the low byte
    public int FailureStatus => ExitCode is int code && code is > 0 and <= byte.MaxValue ? code : 1;

    public static int? Parse(string? text)
    {
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var code) ? code : null;
    }

    public bool Collect(string line)
    {
        // Drain the pipe even if the status was duplicated or followed by more output
        if (_received)
        {
            ExitCode = null;
            return true;
        }

        if (!line.StartsWith(_ending, StringComparison.Ordinal))
        {
            return false;
        }

        _received = true;
        var value = line[_ending.Length..];
        ExitCode = ExitCode == null ? Parse(value) : null;
        return true;
    }
}
