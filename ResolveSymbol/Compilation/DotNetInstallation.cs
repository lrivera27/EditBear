using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace EditBear.ResolveSymbol;

internal static class DotNetInstallation
{
    internal static DirectoryInfo? Root()
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            return WindowsInstallation();
        }

        var path = RuntimeEnvironment.GetRuntimeDirectory();
        var runtime = new DirectoryInfo(path);
        return runtime.Name == Environment.Version.ToString()
            && runtime.Parent is { Name: "Microsoft.NETCore.App", Parent: { Name: "shared", Parent: { } root } }
            ? root : null;
    }

    private static DirectoryInfo? WindowsInstallation()
    {
        // Native AOT runs without a shared runtime. Never select a host from PATH or the working directory
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!Path.IsPathFullyQualified(programs) || programs.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        var path = Path.Combine(programs, "dotnet");
        var root = new DirectoryInfo(path);
        for (var directory = root; directory != null; directory = directory.Parent)
        {
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }
        }

        var host = Path.Combine(path, "dotnet.exe");
        if (!File.Exists(host) || File.GetAttributes(host).HasFlag(FileAttributes.ReparsePoint))
        {
            return null;
        }

        var version = FileVersionInfo.GetVersionInfo(host);
        return version.OriginalFilename == ".NET Host" ? root : null;
    }
}
