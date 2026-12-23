using System.Text;

namespace EditBear.Reporting;

internal static class ConsoleStreams
{
    public static void Configure(bool includeSummary)
    {
        var windows = OperatingSystem.IsWindows();
        if (includeSummary && (!windows || !Console.IsOutputRedirected))
        {
            Console.OutputEncoding = Encoding.UTF8;
        }

        if (!windows)
        {
            return;
        }

        // A windowless process can inherit an OEM code page. Configure each pipe without changing the caller's console
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        if (Console.IsOutputRedirected)
        {
            var stream = Console.OpenStandardOutput();
            var output = new StreamWriter(stream, encoding) { AutoFlush = true };
            Console.SetOut(output);
        }

        if (Console.IsErrorRedirected)
        {
            var stream = Console.OpenStandardError();
            var error = new StreamWriter(stream, encoding) { AutoFlush = true };
            Console.SetError(error);
        }

        if (Console.IsInputRedirected)
        {
            var stream = Console.OpenStandardInput();
            var input = new StreamReader(stream, encoding);
            Console.SetIn(input);
        }
    }
}
