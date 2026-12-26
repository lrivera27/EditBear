using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace EditBear.Writing;

// Linux statx has a fixed 256-byte ABI across architectures
[SupportedOSPlatform("linux")]
[StructLayout(LayoutKind.Explicit, Size = 256)]
internal sealed class LinuxPermissions
{
    private const int CurrentDirectory = -100;
    private const int NoFollow = 0x100;
    private const uint RequiredFields = 0x1F;
    private const int TypeAndSpecialBits = 0xFE00;
    private const int RegularFile = 0x8000;
    private const int Encrypted = 0x800;

    [FieldOffset(0)] private uint mask;
    [FieldOffset(8)] private ulong attributes;
    [FieldOffset(16)] private uint links;
    [FieldOffset(20)] private uint owner;
    [FieldOffset(24)] private uint group;
    [FieldOffset(28)] private ushort mode;

    [DllImport("libc", EntryPoint = "statx")]
    internal static extern int Stat(int directory, string path, int flags, uint fields, [Out] LinuxPermissions result);

    [DllImport("libc", EntryPoint = "llistxattr")]
    internal static extern nint ListAttributes(string path, IntPtr names, nuint length);

    [DllImport("libc", EntryPoint = "geteuid")]
    internal static extern uint EffectiveUser();

    public bool Read(string path)
    {
        try
        {
            // Refuse custom ACLs, security labels and metadata we cannot reproduce
            return Stat(CurrentDirectory, path, NoFollow, RequiredFields, this) == 0
                && (mask & RequiredFields) == RequiredFields
                && (mode & TypeAndSpecialBits) == RegularFile
                && (attributes & Encrypted) == 0
                && links == 1 && owner == EffectiveUser()
                && ListAttributes(path, IntPtr.Zero, 0) == 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    public bool Matches(string path)
    {
        var other = new LinuxPermissions();

        return other.Read(path) && owner == other.owner && group == other.group && mode == other.mode;
    }

    public void Apply(string path)
    {
        var staged = new LinuxPermissions();

        if (!staged.Read(path) || owner != staged.owner || group != staged.group)
        {
            throw new IOException($"Cannot preserve file permissions for '{path}'.");
        }

        File.SetUnixFileMode(path, (UnixFileMode)(mode & 0x1FF));
    }
}
