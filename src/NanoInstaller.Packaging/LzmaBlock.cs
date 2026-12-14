using System.Runtime.InteropServices;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static partial class LzmaBlock
{
    internal const int CAPACITY = 16 * 1024 * 1024;
    internal const int ENCODED_LIMIT = CAPACITY + CAPACITY / 16;

    [LibraryImport("nanocodec", EntryPoint = "nano_compress")]
    private static unsafe partial int Compress(byte* source, nuint count, byte* dest, ref nuint length, int level);

    [LibraryImport("nanocodec", EntryPoint = "nano_decompress")]
    private static unsafe partial int Decompress(byte* source, nuint count, byte* dest, nuint length);

    internal static unsafe int Encode(ReadOnlySpan<byte> raw, Span<byte> packed, int level)
    {
        var length = (nuint)packed.Length;
        fixed (byte* source = raw, dest = packed)
        {
            var code = Compress(source, (nuint)raw.Length, dest, ref length, level);
            if (code != 0)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.CompressionError", "LZMA2 compression error {0}.", code);
            }
        }
        return checked((int)length);
    }

    internal static unsafe void Decode(ReadOnlySpan<byte> packed, Span<byte> raw)
    {
        fixed (byte* source = packed, dest = raw)
        {
            if (Decompress(source, (nuint)packed.Length, dest, (nuint)raw.Length) != 0)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.CompressionBlock", "Invalid LZMA2 block.");
            }
        }
    }
}
