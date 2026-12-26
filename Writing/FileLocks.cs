using System.Security.Cryptography;
using System.Text;

namespace EditBear.Writing;

internal class FileLocks : IDisposable
{
    private readonly List<Mutex> handles = [];

    public string? Acquire(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            var busy = Acquire(path);

            if (busy != null)
                return busy;
        }

        return null;
    }

    public string? Acquire(string path)
    {
        var key = Path
            .GetFullPath(path)
            .ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(key);
        var digest = SHA256.HashData(bytes);
        var name = "EditBear-" + Convert.ToHexString(digest);
        var handle = new Mutex(false, name);

        try
        {
            if (!handle.WaitOne(0))
            {
                handle.Dispose();

                return $"Another edit is using '{path}'.";
            }
        }
        catch (AbandonedMutexException)
        {
            // Ownership transferred to us. Recheck file contents under the lock
        }

        handles.Add(handle);

        return null;
    }

    public void Dispose()
    {
        foreach (var handle in handles)
        {
            handle.ReleaseMutex();
            handle.Dispose();
        }
    }
}
