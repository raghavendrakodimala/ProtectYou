using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Documents;
using ProtectYou.Domain.Documents;
using static ProtectYou.Api.IntegrationTests.Documents.UploadSupport;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>
/// Task T7.03: <see cref="DocumentFiling.HashOnlyAsync"/> and <see cref="DocumentFiling.FileAsync"/> (design.md G-3, LLD-7
/// "File name normalisation", SQ-09). Run on the host's real store and a per-factory root; needs no database.
/// </summary>
public sealed class AttachDocumentFilingTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static async Task<(ProtectYou.Domain.SharedKernel.Result<FiledFile> Result, string Root)> FileAsync(
        ProbeWorkbenchFactory factory, byte[] bytes, string? name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var filing = scope.ServiceProvider.GetRequiredService<DocumentFiling>();
        using var stream = new MemoryStream(bytes);
        return (await filing.FileAsync(stream, name, Cancellation), factory.DocumentsRoot);
    }

    [Theory]
    [InlineData("../../x/y\\evil\u0007name .pdf", "evilname .pdf")]
    [InlineData("C:\\Users\\a\\scan.pdf", "scan.pdf")]
    [InlineData("a\tb\nc.pdf", "abc.pdf")]
    [InlineData("  spaced.pdf  ", "spaced.pdf")]
    [InlineData("", "document.pdf")]
    [InlineData("folder/", "document.pdf")]
    [InlineData("\u0001\u0002", "document.pdf")]
    [InlineData(null, "document.pdf")]
    public async Task A_file_name_keeps_the_last_segment_without_control_characters_or_gets_a_default(string? name, string expected)
    {
        await using var factory = new ProbeWorkbenchFactory();

        var (result, root) = await FileAsync(factory, Pdf(50), name);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, result.Value.Facts.OriginalFileName);
        Assert.Equal(DetectedFileKind.Pdf, result.Value.Facts.Kind);
        Assert.Equal(Pdf(50).Length, result.Value.Facts.SizeBytes);
        Assert.True(File.Exists(Path.Combine(root, result.Value.Facts.StorageKey)));
    }

    [Fact]
    public async Task The_hash_covers_the_whole_file_including_the_header_and_matches_hash_only()
    {
        await using var factory = new ProbeWorkbenchFactory();
        var bytes = Pdf(200_000, fill: 0x41);

        var (result, _) = await FileAsync(factory, bytes, "a.pdf");
        await using var scope = factory.Services.CreateAsyncScope();
        using var again = new MemoryStream(bytes);
        var hashOnly = await scope.ServiceProvider.GetRequiredService<DocumentFiling>().HashOnlyAsync(again, Cancellation);

        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), result.Value.Sha256);
        Assert.Equal(result.Value.Sha256, hashOnly);
    }

    [Fact]
    public async Task The_key_is_year_month_and_a_32_digit_id_and_a_file_shorter_than_the_header_is_detected_from_what_it_has()
    {
        await using var factory = new ProbeWorkbenchFactory();

        var (result, _) = await FileAsync(factory, [0xFF, 0xD8, 0xFF], "tiny.jpg");

        Assert.True(result.IsSuccess);
        Assert.Matches(@"^[0-9]{4}/[0-9]{2}/[0-9a-f]{32}$", result.Value.Facts.StorageKey);
        Assert.Equal(DetectedFileKind.Jpeg, result.Value.Facts.Kind);
        Assert.Equal(3, result.Value.Facts.SizeBytes);
    }

    [Fact]
    public async Task A_cancelled_stream_deletes_the_partial_file_and_rethrows()
    {
        await using var factory = new ProbeWorkbenchFactory();
        using var cancel = new CancellationTokenSource();
        await using var scope = factory.Services.CreateAsyncScope();
        var filing = scope.ServiceProvider.GetRequiredService<DocumentFiling>();
        await using var stream = new CancellingStream(Pdf(0), cancel);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => filing.FileAsync(stream, "a.pdf", cancel.Token));

        Assert.Empty(FilesUnder(factory.DocumentsRoot));
    }

    /// <summary>Delivers the header, then cancels the token and fails the next read.</summary>
    private sealed class CancellingStream(byte[] header, CancellationTokenSource cancel) : Stream
    {
        private int sent;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (sent < header.Length)
            {
                var n = Math.Min(buffer.Length, header.Length - sent);
                header.AsMemory(sent, n).CopyTo(buffer);
                sent += n;
                return ValueTask.FromResult(n);
            }

            cancel.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(0);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
