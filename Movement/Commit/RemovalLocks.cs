using System.Security.Cryptography;
using System.Text;

namespace EditBear.Movement;

internal class RemovalLocks : IDisposable
{
    private readonly List<Mutex> handles = [];

    public string? Acquire(MovementPlan plan)
    {
        foreach (var removal in plan.Removals)
        {
            var busy = Lock(removal.Path);

            if (busy != null)
                return busy;
        }

        return plan.CopyDestination == null ? null : Lock(plan.CopyDestination);
    }

    private string? Lock(string path)
    {
        var key = Path
            .GetFullPath(path)
            .ToUpperInvariant();
        var bytes = Encoding.UTF8.GetBytes(key);
        var digest = SHA256.HashData(bytes);
        var handle = new Mutex(false, "EditBear-" + Convert.ToHexString(digest));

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
