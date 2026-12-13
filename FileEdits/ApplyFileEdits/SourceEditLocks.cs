using System.Security.Cryptography;
using System.Text;

namespace EditBear.FileEdits;

internal sealed class SourceEditLocks : IDisposable
{
    private readonly List<Mutex> _gates = [];

    public string Acquire(IReadOnlyList<PlannedSourceEdit> plans)
    {
        var files = plans.SelectMany(plan => plan.Destinations.Prepend(plan.SourcePath));
        var identity = new FilePathIdentity(rejectUnmappedDevicePaths: false);
        foreach (var path in files.Select(identity.GetFilePath).Distinct(StringComparer.Ordinal))
        {
            var mutexName = GetMutexName(path);
            var gate = new Mutex(false, mutexName);
            if (!TryEnter(gate))
            {
                gate.Dispose();
                return $"Another edit is writing to '{path}'. Retry from the latest version.";
            }

            _gates.Add(gate);
        }

        return string.Empty;
    }

    public void Dispose()
    {
        foreach (var gate in _gates)
        {
            gate.ReleaseMutex();
            gate.Dispose();
        }

        _gates.Clear();
    }

    private static string GetMutexName(string path)
    {
        var key = path;
        if (OperatingSystem.IsWindows())
        {
            key = path.ToUpperInvariant();
        }

        var keyBytes = Encoding.UTF8.GetBytes(key);
        var hash = SHA256.HashData(keyBytes);
        return "EditBear.FileExtraction." + Convert.ToHexString(hash);
    }

    private static bool TryEnter(Mutex gate)
    {
        try
        {
            return gate.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }
}
