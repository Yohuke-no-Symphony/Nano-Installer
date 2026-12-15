using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

/// <summary>Reads the embedded plan and extracts only the requested section, verifying each output.</summary>
public sealed class PackageReader : IDisposable
{
    internal const int INDEX_LIMIT = 64 * 1024 * 1024;
    private readonly FileStream stream;
    private readonly PackageIndex index;

    private PackageReader(FileStream stream, PackageIndex index)
    {
        this.stream = stream;
        this.index = index;
        Plan = index.Plan with { Prerequisites = ReadPrerequisitePlan() };
        Prerequisites = index.Prerequisites.Select(entry => entry.File).ToList().AsReadOnly();
    }

    public InstallPlan Plan { get; }
    public IReadOnlyList<PackageFile> Files => index.Payload;
    public IReadOnlyList<PackageFile> Prerequisites { get; }
    public long RuntimeBytes => index.RuntimeEnd - index.RuntimeOffset;
    public long PrerequisiteBytes => index.PayloadOffset - index.RuntimeEnd;
    public long PayloadBytes => index.ApplicationEnd - index.PayloadOffset;
    public long UninstallerBytes => index.DataEnd - index.ApplicationEnd;
    public long OverheadBytes => stream.Length - PayloadBytes;

    /// <summary>Validates index boundaries, paths and checksum before opening the package.</summary>
    public static PackageReader Open(string path)
    {
        var stream = File.OpenRead(path);
        try
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
            var end = GetContentEnd(reader);
            stream.Position = end - 48;
            var digest = reader.ReadBytes(32);
            var length = reader.ReadInt64();
            if (!reader.ReadBytes(8).AsSpan().SequenceEqual("NANOPK01"u8) || length is <= 0 or > INDEX_LIMIT || length > end - 48)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.Footer", "Missing or unsupported Nano Installer footer.");
            }
            var start = end - 48 - length;
            stream.Position = start;
            var bytes = reader.ReadBytes((int)length);
            if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(digest))
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.IndexHash", "Index hash mismatch.");
            }
            var index = JsonSerializer.Deserialize(bytes, PackageJson.Default.PackageIndex);
            if (index?.Plan?.SchemaVersion is not (1 or LayoutVocabulary.VERSION) ||
                index.Plan.FileAssociations == null || index.Plan.UrlProtocols == null ||
                index.Plan.Computed == null || index.Plan.Uninstall == null || index.Plan.UninstallActions == null ||
                index.Plan.Layout == null || index.Plan.Window == null || index.Plan.Styles == null ||
                index.Plan.SchemaVersion == LayoutVocabulary.VERSION && index.Plan.Layout.GetValueOrDefault("Version") != "2" ||
                index.RuntimeOffset < 0 ||
                index.PayloadOffset < index.RuntimeOffset || index.ApplicationEnd < index.PayloadOffset || index.DataEnd < index.ApplicationEnd ||
                start - index.DataEnd is < 0 or > 7 || index.Runtime == null || index.Payload == null)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.PackageBoundaries", "Invalid package section boundaries.");
            }
            foreach (var section in new[] { index.Runtime, index.Payload })
            {
                if (section.Any(f => f == null || f.Size < 0 || f.Sha256?.Length != 64 || f.Path == null))
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.Inventory", "Invalid inventory.");
                }
                PackagePaths.CheckEntries(section.Select(file => file.Path));
            }
            index.ValidatePrerequisites();
            return new(stream, index);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Checks all blocks and digests without writing to disk.</summary>
    public void Verify(CancellationToken cancellationToken = default)
    {
        Decode(null, index.Runtime, index.RuntimeOffset, index.RuntimeEnd, null, cancellationToken);
        DecodePrerequisites(null, cancellationToken);
        Decode(null, index.Payload, index.PayloadOffset, index.DataEnd, null, cancellationToken);
    }

    /// <summary>Extracts just the wizard and its dependencies.</summary>
    public void ExtractRuntime(string directory) =>
        Decode(Prepare(directory, default), index.Runtime, index.RuntimeOffset, index.RuntimeEnd, null, default);

    /// <summary>Returns a fresh copy of the validated executable declarations in package order.</summary>
    public List<PlanItem> ReadPrerequisitePlan() => index.Plan.Prerequisites
        .Select(item => new PlanItem(item.Id, new(item.Values, StringComparer.OrdinalIgnoreCase))).ToList();

    /// <summary>Extracts the prerequisite installers separately from both the runtime and the application.</summary>
    public void ExtractPrerequisites(string directory, CancellationToken cancellationToken = default) =>
        DecodePrerequisites(Prepare(directory, cancellationToken), cancellationToken);

    /// <summary>Extracts and verifies a single declared installer without decoding other packages.</summary>
    public PackageFile ExtractPrerequisite(string id, string directory, CancellationToken cancellationToken = default)
    {
        var position = index.Plan.Prerequisites.FindIndex(item => item.Id == id);
        if (position < 0)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.Inventory", "Invalid inventory.");
        }
        DecodePrerequisite(position, Prepare(directory, cancellationToken), cancellationToken);
        return index.Prerequisites[position].File;
    }

    private void DecodePrerequisites(string? directory, CancellationToken token)
    {
        for (var position = 0; position < index.Prerequisites.Count; position++)
        {
            DecodePrerequisite(position, directory, token);
        }
    }

    private void DecodePrerequisite(int position, string? directory, CancellationToken token)
    {
        var entry = index.Prerequisites[position];
        Decode(directory, [entry.File], entry.Offset, index.PrerequisiteEnd(position), null, token);
    }

    /// <summary>Extracts the application to a new or empty staging folder.</summary>
    public void ExtractPayload(string directory, IProgress<long>? progress = null, CancellationToken cancellationToken = default) =>
        Decode(Prepare(directory, cancellationToken), index.Payload, index.PayloadOffset, index.DataEnd, progress, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => stream.Dispose();

    private static long GetContentEnd(BinaryReader reader)
    {
        var file = reader.BaseStream;
        if (file.Length < 48)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.PackageLength", "Package is too short.");
        }
        if (reader.ReadUInt16() != 0x5a4d)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.MissingHeader", "Missing executable header.");
        }
        file.Position = 60;
        var pe = reader.ReadUInt32();
        file.Position = pe;
        if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.X64Required", "A Windows x64 template is required.");
        }
        file.Position = pe + 24L;
        if (reader.ReadUInt16() != 0x20b)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.PeFormat", "Expected PE32+.");
        }
        file.Position = pe + 24L + 112 + 4 * 8;
        var offset = reader.ReadUInt32();
        var size = reader.ReadUInt32();
        if (size == 0 && offset == 0)
        {
            return file.Length;
        }
        if (offset < 48 || size < 8 || offset % 8 != 0 || (long)offset + size != file.Length)
        {
            throw DiagnosticMessage.InvalidData("Diagnostic.CertificateTable", "Invalid PE certificate table.");
        }
        return offset;
    }

    private static string Prepare(string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);
        PackagePaths.RejectLink(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any())
        {
            throw new DiagnosticMessage("Diagnostic.StagingDirectory", "Staging directory must be empty.")
                .CreateException(text => new IOException(text));
        }
        return directory;
    }

    private void Decode(string? root, IReadOnlyList<PackageFile> files, long start, long end, IProgress<long>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        stream.Position = start;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        var raw = ArrayPool<byte>.Shared.Rent(LzmaBlock.CAPACITY);
        var packed = ArrayPool<byte>.Shared.Rent(LzmaBlock.ENCODED_LIMIT);
        try
        {
            long processed = 0;
            var cursor = 0;
            var available = 0;
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                using var target = root == null ? null : PackagePaths.Create(root, file.Path);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var remaining = file.Size;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (cursor == available)
                    {
                        if (stream.Position > end - 8)
                        {
                            throw DiagnosticMessage.InvalidData("Diagnostic.TruncatedSection", "Truncated section.");
                        }
                        available = reader.ReadInt32();
                        var length = reader.ReadInt32();
                        if (available is <= 0 or > LzmaBlock.CAPACITY || length is <= 0 or > LzmaBlock.ENCODED_LIMIT ||
                            length > end - stream.Position)
                        {
                            throw DiagnosticMessage.InvalidData("Diagnostic.CompressionLength", "Invalid LZMA2 block length.");
                        }
                        stream.ReadExactly(packed.AsSpan(0, length));
                        LzmaBlock.Decode(packed.AsSpan(0, length), raw.AsSpan(0, available));
                        cursor = 0;
                    }
                    var count = (int)Math.Min(remaining, available - cursor);
                    target?.Write(raw, cursor, count);
                    hash.AppendData(raw, cursor, count);
                    cursor += count;
                    remaining -= count;
                    processed += count;
                    progress?.Report(processed);
                }
                if (!string.Equals(file.Sha256, Convert.ToHexStringLower(hash.GetHashAndReset()), StringComparison.Ordinal))
                {
                    throw DiagnosticMessage.InvalidData("Diagnostic.FileHash", "File digest mismatch: {0}", file.Path);
                }
            }
            if (cursor != available || stream.Position != end)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.SectionLength", "Section length does not match the inventory.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(raw);
            ArrayPool<byte>.Shared.Return(packed);
        }
    }
}
