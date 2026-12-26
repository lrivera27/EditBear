using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace EditBear.Writing;

[SupportedOSPlatform("linux")]
internal sealed class LinuxPermissions
{
    private const int CurrentDirectory = -100;
    private const int NoFollow = 0x100;
    private const uint RequiredFields = 0x1F;
    private const int TypeAndSpecialBits = 0xFE00;
    private const int RegularFile = 0x8000;
    private const int Encrypted = 0x800;

    private LinuxFileStatus status;

    [DllImport("libc", EntryPoint = "statx")]
    internal static extern int Stat(int directory, string path, int flags, uint fields, out LinuxFileStatus result);

    [DllImport("libc", EntryPoint = "llistxattr")]
    internal static extern nint ListAttributes(string path, IntPtr names, nuint length);

    [DllImport("libc", EntryPoint = "geteuid")]
    internal static extern uint EffectiveUser();

    public bool Read(string path)
    {
        try
        {
            // Refuse custom ACLs, security labels and metadata we cannot reproduce
            if (Stat(CurrentDirectory, path, NoFollow, RequiredFields, out var snapshot) != 0)
            {
                return false;
            }

            status = snapshot;

            return (status.Mask & RequiredFields) == RequiredFields
                && (status.Mode & TypeAndSpecialBits) == RegularFile
                && (status.Attributes & Encrypted) == 0
                && status.Links == 1 && status.Owner == EffectiveUser()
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

        return other.Read(path) && status.Owner == other.status.Owner && status.Group == other.status.Group && status.Mode == other.status.Mode;
    }

    public void Apply(string path)
    {
        var staged = new LinuxPermissions();

        if (!staged.Read(path) || status.Owner != staged.status.Owner || status.Group != staged.status.Group)
        {
            throw new IOException($"Cannot preserve file permissions for '{path}'.");
        }

        File.SetUnixFileMode(path, (UnixFileMode)(status.Mode & 0x1FF));
    }
}
