using System.Buffers.Binary;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal sealed record WindowsIcon(byte[] Group, byte[][] Frames)
{
    private const int HEADER_SIZE = 6;
    private const int ICO_ENTRY_SIZE = 16;
    private const int GROUP_ENTRY_SIZE = 14;
    private const int MAX_FRAME_SIZE = 4 * 1024 * 1024;
    private const int MAX_FRAMES = 128;

    internal static WindowsIcon Read(string path)
    {
        using var input = File.OpenRead(path);
        using var reader = new BinaryReader(input);
        if (input.Length < HEADER_SIZE || reader.ReadUInt16() != 0 || reader.ReadUInt16() != 1 ||
            reader.ReadUInt16() is not (var count and > 0 and <= MAX_FRAMES) ||
            input.Length < HEADER_SIZE + ICO_ENTRY_SIZE * count)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.IconFile", "Expected a Windows ICO file.");
        }
        var directory = reader.ReadBytes(ICO_ENTRY_SIZE * count);
        var frames = new byte[count][];
        using var group = new MemoryStream(HEADER_SIZE + GROUP_ENTRY_SIZE * count);
        using var writer = new BinaryWriter(group);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write(count);
        for (var index = 0; index < count; index++)
        {
            var entry = directory.AsSpan(index * ICO_ENTRY_SIZE, ICO_ENTRY_SIZE);
            var size = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            if (entry[3] != 0 || size is < 1 or > MAX_FRAME_SIZE || offset < HEADER_SIZE + directory.Length ||
                (long)offset + size > input.Length)
            {
                throw InvalidFrame();
            }
            input.Position = offset;
            var frame = reader.ReadBytes(size);
            var width = entry[0] == 0 ? 256 : entry[0];
            var height = entry[1] == 0 ? 256 : entry[1];
            if (frame.Length != size || !ValidFrame(frame, width, height))
            {
                throw InvalidFrame();
            }
            frames[index] = frame;
            writer.Write(entry[..12]);
            writer.Write((ushort)(index + 1));
        }
        return new(group.ToArray(), frames);
    }

    private static bool ValidFrame(ReadOnlySpan<byte> data, int width, int height)
    {
        if (data.Length < 12)
        {
            return false;
        }
        if (BinaryPrimitives.ReadUInt64BigEndian(data) == 0x89504E470D0A1A0A)
        {
            return data.Length >= 45 && BinaryPrimitives.ReadUInt32BigEndian(data[8..]) == 13 &&
                data.Slice(12, 4).SequenceEqual("IHDR"u8) &&
                BinaryPrimitives.ReadUInt32BigEndian(data[16..]) == width &&
                BinaryPrimitives.ReadUInt32BigEndian(data[20..]) == height &&
                ValidPngChunks(data[33..]);
        }
        var size = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var core = size == 12;
        if (!core && (size < 40 || size > data.Length))
        {
            return false;
        }
        var bitmapWidth = core ? BinaryPrimitives.ReadUInt16LittleEndian(data[4..]) : BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        var bitmapHeight = core ? BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) : BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        var planes = BinaryPrimitives.ReadUInt16LittleEndian(data[(core ? 8 : 12)..]);
        var depth = BinaryPrimitives.ReadUInt16LittleEndian(data[(core ? 10 : 14)..]);
        return bitmapWidth == width && bitmapHeight == height * 2 && planes == 1 &&
            depth is 1 or 4 or 8 or 16 or 24 or 32 && size + (width * depth + 31) / 32 * 4 * height <= data.Length;
    }

    private static bool ValidPngChunks(ReadOnlySpan<byte> data)
    {
        var hasPixels = false;
        while (data.Length >= 12)
        {
            var size = BinaryPrimitives.ReadUInt32BigEndian(data);
            if (size > data.Length - 12)
            {
                return false;
            }
            var kind = data.Slice(4, 4);
            if (kind.SequenceEqual("IEND"u8))
            {
                return hasPixels && size == 0;
            }
            hasPixels |= size > 0 && kind.SequenceEqual("IDAT"u8);
            data = data[(12 + (int)size)..];
        }
        return false;
    }

    private static InvalidDataException InvalidFrame() =>
        DiagnosticMessage.InvalidData("Diagnostic.IconFrame", "Invalid icon frame.");
}
