using ProtectYou.Domain.Documents;

namespace ProtectYou.Domain.Tests.Documents;

/// <summary>
/// File kind detection and the kind→MIME table (T2.16; LLD-2.3, LLD-7 sniffing bullet; FR-75; AC-44.x; SAR-2-06(b);
/// A-T2.16): the kind comes from the first 8 bytes only (PDF, JPEG, PNG, else <c>Unknown</c>, HEIC and renamed files
/// included), and <see cref="FileKindContentTypes"/> maps the three accepted kinds and has no <c>Unknown</c> entry.
/// </summary>
public sealed class FileSignatureTests
{
    public static TheoryData<byte[], DetectedFileKind> Headers => new()
    {
        { [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37], DetectedFileKind.Pdf },
        { [0x25, 0x50, 0x44, 0x46, 0x2D], DetectedFileKind.Pdf },
        { [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46], DetectedFileKind.Jpeg },
        { [0xFF, 0xD8, 0xFF, 0xE1, 0x12, 0x34, 0x45, 0x78], DetectedFileKind.Jpeg },
        { [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], DetectedFileKind.Png },
    };

    public static TheoryData<byte[]> UnknownHeaders => new()
    {
        // HEIC: ....ftypheic (AC-44.x).
        { [0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70] },

        // Plain text renamed to .pdf: "Hello wo".
        { [0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x20, 0x77, 0x6F] },

        // ZIP / DOCX renamed to .jpg.
        { [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00] },

        // GIF renamed to .png.
        { [0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00] },

        // Truncated signatures: "%PDF" without the dash, JPEG and PNG cut short.
        { [0x25, 0x50, 0x44, 0x46] },
        { [0xFF, 0xD8] },
        { [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A] },

        // PNG with one wrong byte.
        { [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0B] },

        // Empty file.
        { [] },
    };

    [Fact]
    public void HeaderLength_is_the_length_of_the_longest_signature()
    {
        // The reader slices exactly HeaderLength bytes (no literal 8): the PNG signature must fit in it whole.
        Assert.Equal(8, FileSignature.HeaderLength);
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.Equal(FileSignature.HeaderLength, png.Length);
        Assert.Equal(DetectedFileKind.Png, FileSignature.Detect(png.AsSpan(0, FileSignature.HeaderLength)));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8 })]
    [InlineData(new byte[] { 0x25 })]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A })]
    public void A_span_shorter_than_its_signature_is_Unknown(byte[] header)
    {
        Assert.True(header.Length < FileSignature.HeaderLength);
        Assert.Equal(DetectedFileKind.Unknown, FileSignature.Detect(header));
    }

    [Theory]
    [MemberData(nameof(Headers))]
    public void Known_signature_is_detected(byte[] header, DetectedFileKind expected)
    {
        Assert.Equal(expected, FileSignature.Detect(header));
    }

    [Theory]
    [MemberData(nameof(UnknownHeaders))]
    public void HEIC_renamed_truncated_and_empty_files_are_Unknown(byte[] header)
    {
        Assert.Equal(DetectedFileKind.Unknown, FileSignature.Detect(header));
    }

    [Fact]
    public void Signature_must_be_at_the_start()
    {
        byte[] shifted = [0x00, 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E];

        Assert.Equal(DetectedFileKind.Unknown, FileSignature.Detect(shifted));
    }

    [Fact]
    public void Content_type_table_holds_exactly_the_three_accepted_kinds()
    {
        Assert.Equal(
            [
                (DetectedFileKind.Pdf, "application/pdf"),
                (DetectedFileKind.Jpeg, "image/jpeg"),
                (DetectedFileKind.Png, "image/png"),
            ],
            FileKindContentTypes.Table.OrderBy(entry => entry.Key).Select(entry => (entry.Key, entry.Value)));
        Assert.False(FileKindContentTypes.Table.ContainsKey(DetectedFileKind.Unknown));
    }

    [Fact]
    public void Content_type_table_cannot_be_changed_through_its_interface()
    {
        var table = Assert.IsAssignableFrom<IDictionary<DetectedFileKind, string>>(FileKindContentTypes.Table);

        Assert.True(table.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => table[DetectedFileKind.Unknown] = "application/octet-stream");
    }

    [Theory]
    [InlineData(DetectedFileKind.Pdf, "application/pdf")]
    [InlineData(DetectedFileKind.Jpeg, "image/jpeg")]
    [InlineData(DetectedFileKind.Png, "image/png")]
    public void Of_returns_the_content_type_of_an_accepted_kind(DetectedFileKind kind, string expected)
    {
        Assert.Equal(expected, FileKindContentTypes.Of(kind));
    }

    [Theory]
    [InlineData(DetectedFileKind.Unknown)]
    [InlineData((DetectedFileKind)99)]
    public void Of_throws_for_a_kind_without_an_entry(DetectedFileKind kind)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => FileKindContentTypes.Of(kind));

        Assert.Equal("kind", exception.ParamName);
    }
}
