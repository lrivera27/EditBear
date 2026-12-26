using System.Text;

namespace EditBear.Discovery;

public class SourceDecoder
{
    public string? DecodeIfSupported(ReadOnlySpan<byte> bytes)
    {
        var encoding = SourceEncoding.Detect(bytes);

        try
        {
            return encoding.GetString(bytes[encoding.Preamble.Length..]);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
