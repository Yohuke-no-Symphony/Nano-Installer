using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using NanoInstaller.Core;

namespace NanoInstaller.Packaging;

internal static class PackageWriter
{
    internal static void Write(Stream stream, InstallPlan plan, List<PayloadSource> runtime, List<PayloadSource> payload,
        int level, CancellationToken token, List<PayloadSource>? prerequisites = null)
    {
        var raw = ArrayPool<byte>.Shared.Rent(LzmaBlock.CAPACITY);
        var packed = ArrayPool<byte>.Shared.Rent(LzmaBlock.ENCODED_LIMIT);
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        try
        {
            var start = stream.Position;
            var shell = WriteSection(runtime);
            List<PrerequisiteEntry> installers = [];
            foreach (var source in prerequisites ?? [])
            {
                var position = stream.Position;
                var installer = WriteSection([source]).Single();
                installers.Add(new(position, installer));
            }
            var offset = stream.Position;
            PackagePaths.CheckEntries(payload.Select(file => file.TargetPath));
            var groups = payload.ToLookup(file => file.TargetPath.Equals("Uninstall.exe", StringComparison.OrdinalIgnoreCase));
            var files = WriteSection([.. groups[false]]);
            var applicationEnd = stream.Position;
            files.AddRange(WriteSection([.. groups[true]]));
            var index = new PackageIndex(plan, start, offset, applicationEnd, stream.Position, shell, files)
            {
                Prerequisites = installers
            };
            index.ValidatePrerequisites();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(index, PackageJson.Default.PackageIndex);
            if (bytes.Length > PackageReader.INDEX_LIMIT)
            {
                throw DiagnosticMessage.InvalidData("Diagnostic.IndexLimit", "Package index exceeds 64 MiB.");
            }
            while ((stream.Position + bytes.Length) % 8 != 0)
            {
                writer.Write((byte)0);
            }
            writer.Write(bytes);
            writer.Write(SHA256.HashData(bytes));
            writer.Write((long)bytes.Length);
            writer.Write("NANOPK01"u8);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(raw);
            ArrayPool<byte>.Shared.Return(packed);
        }

        List<PackageFile> WriteSection(List<PayloadSource> sources)
        {
            PackagePaths.CheckEntries(sources.Select(file => file.TargetPath));
            var files = new List<PackageFile>();
            var used = 0;
            foreach (var file in sources.OrderBy(item => item.TargetPath, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                PackagePaths.RejectLink(file.SourcePath);
                using var input = File.OpenRead(file.SourcePath);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                int count;
                while ((count = input.Read(raw, used, LzmaBlock.CAPACITY - used)) != 0)
                {
                    token.ThrowIfCancellationRequested();
                    hash.AppendData(raw, used, count);
                    used += count;
                    if (used == LzmaBlock.CAPACITY)
                    {
                        FlushBlock();
                    }
                }
                files.Add(new(file.TargetPath, input.Position, Convert.ToHexStringLower(hash.GetHashAndReset()),
                    file.Component, file.Condition));
            }
            if (used > 0)
            {
                FlushBlock();
            }
            return files;

            void FlushBlock()
            {
                var count = LzmaBlock.Encode(raw.AsSpan(0, used), packed.AsSpan(0, LzmaBlock.ENCODED_LIMIT), level);
                writer.Write(used);
                writer.Write(count);
                writer.Write(packed, 0, count);
                used = 0;
            }
        }
    }
}
