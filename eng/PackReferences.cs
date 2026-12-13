using System.IO.Compression;
using System.Reflection.PortableExecutable;

namespace EditBear.Build;

internal static class PackReferences
{
    public static void Main(string[] args)
    {
        var arguments = args.ToList();
        if (arguments is not [var manifest, var destination])
        {
            throw new ArgumentException("Supply the reference list and output archive.");
        }

        // Native builds need only the metadata tables and heaps used for binding
        using var output = File.Create(destination);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
        foreach (var path in File.ReadLines(manifest))
        {
            using var file = File.OpenRead(path);
            using var reader = new PEReader(file, PEStreamOptions.PrefetchMetadata);
            var metadata = reader.GetMetadata().GetContent();
            using var entry = archive.CreateEntry(Path.GetFileName(path)).Open();
            entry.Write(metadata.AsSpan());
        }
    }
}
