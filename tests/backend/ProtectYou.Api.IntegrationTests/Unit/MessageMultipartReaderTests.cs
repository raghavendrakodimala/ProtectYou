using System.Text;
using Microsoft.AspNetCore.Http;
using ProtectYou.Api.Communications;
using ProtectYou.Api.Documents;
using ProtectYou.Api.IntegrationTests.Unit.Text;
using ProtectYou.Application.Communications;

namespace ProtectYou.Api.IntegrationTests.Unit;

/// <summary>
/// The E38 and E39 multipart reader (T7.05; LLD-7 "Streaming upload"): field order, one <c>documentTypes[]</c> per file,
/// the count and order refusals, and the request limit derived from configuration (SA-04). Pure, no database.
/// </summary>
public sealed class MessageMultipartReaderTests
{
    private const string Boundary = "XBOUNDARYX";
    private static readonly string RepairerId = Guid.NewGuid().ToString("D");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static DefaultHttpContext Context(params (string Name, string? File, string Value)[] sections)
    {
        var body = new StringBuilder();
        foreach (var (name, file, value) in sections)
        {
            body.Append("--").Append(Boundary).Append("\r\n");
            body.Append("Content-Disposition: form-data; name=\"").Append(name).Append('"');
            if (file is not null)
            {
                body.Append("; filename=\"").Append(file).Append('"');
            }

            body.Append("\r\n\r\n").Append(value).Append("\r\n");
        }

        body.Append("--").Append(Boundary).Append("--\r\n");
        var context = new DefaultHttpContext();
        context.Request.ContentType = "multipart/form-data; boundary=" + Boundary;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body.ToString()));
        return context;
    }

    private static async Task<List<IncomingFile>> DrainAsync(MessageParts parts)
    {
        var files = new List<IncomingFile>();
        await foreach (var file in parts.Files.WithCancellation(Cancellation))
        {
            using var reader = new StreamReader(file.Content);
            await reader.ReadToEndAsync(Cancellation);
            files.Add(file);
        }

        return files;
    }

    [Fact]
    public async Task Fields_then_files_are_read_in_order_with_one_type_per_file()
    {
        var context = Context(
            ("repairerId", null, RepairerId),
            ("text", null, "Hello"),
            ("confirmedClaimNumber", null, ""),
            ("documentTypes[]", null, "Photo"),
            ("documentTypes[]", null, "Photo"),
            ("files[]", "a.pdf", "%PDF-1"),
            ("files[]", "b.pdf", "%PDF-2"));

        var parts = await MessageMultipartReader.ReadAsync(context.Request, LetterSamples.Snapshot([]), Cancellation);

        Assert.True(parts.IsSuccess);
        Assert.Equal(Guid.Parse(RepairerId), parts.Value.RepairerId);
        Assert.Equal("Hello", parts.Value.Text);
        Assert.Equal(string.Empty, parts.Value.ConfirmedClaimNumber);
        Assert.Equal(2, parts.Value.DocumentTypes.Count);
        Assert.Equal(["a.pdf", "b.pdf"], (await DrainAsync(parts.Value)).Select(f => f.FileName));
    }

    [Fact]
    public async Task A_message_without_files_needs_no_confirmation()
    {
        var context = Context(("repairerId", null, RepairerId), ("text", null, "Hello"));

        var parts = await MessageMultipartReader.ReadAsync(context.Request, LetterSamples.Snapshot([]), Cancellation);

        Assert.True(parts.IsSuccess);
        Assert.Null(parts.Value.ConfirmedClaimNumber);
        Assert.Empty(await DrainAsync(parts.Value));
    }

    [Fact]
    public async Task A_file_without_confirmedClaimNumber_is_refused_before_streaming()
    {
        var context = Context(
            ("repairerId", null, RepairerId), ("text", null, "Hello"), ("documentTypes[]", null, "Photo"), ("files[]", "a.pdf", "%PDF-1"));

        var parts = await MessageMultipartReader.ReadAsync(context.Request, LetterSamples.Snapshot([]), Cancellation);

        Assert.False(parts.IsSuccess);
    }

    [Fact]
    public async Task A_field_after_a_file_is_refused_while_streaming()
    {
        var context = Context(
            ("repairerId", null, RepairerId),
            ("text", null, "Hello"),
            ("confirmedClaimNumber", null, ""),
            ("documentTypes[]", null, "Photo"),
            ("files[]", "a.pdf", "%PDF-1"),
            ("text", null, "again"));

        var parts = await MessageMultipartReader.ReadAsync(context.Request, LetterSamples.Snapshot([]), Cancellation);

        Assert.True(parts.IsSuccess);
        await Assert.ThrowsAsync<MalformedUploadException>(() => DrainAsync(parts.Value));
    }

    [Fact]
    public async Task A_type_count_different_from_the_file_count_is_refused_while_streaming()
    {
        var context = Context(
            ("repairerId", null, RepairerId),
            ("text", null, "Hello"),
            ("confirmedClaimNumber", null, ""),
            ("documentTypes[]", null, "Photo"),
            ("documentTypes[]", null, "Photo"),
            ("files[]", "a.pdf", "%PDF-1"));

        var parts = await MessageMultipartReader.ReadAsync(context.Request, LetterSamples.Snapshot([]), Cancellation);

        Assert.True(parts.IsSuccess);
        await Assert.ThrowsAsync<MalformedUploadException>(() => DrainAsync(parts.Value));
    }

    [Fact]
    public async Task A_repeated_scalar_field_or_an_unknown_section_is_refused()
    {
        var repeated = Context(("repairerId", null, RepairerId), ("repairerId", null, RepairerId), ("text", null, "Hello"));
        var unknown = Context(("repairerId", null, RepairerId), ("text", null, "Hello"), ("surprise", null, "x"));

        Assert.False((await MessageMultipartReader.ReadAsync(repeated.Request, LetterSamples.Snapshot([]), Cancellation)).IsSuccess);
        Assert.False((await MessageMultipartReader.ReadAsync(unknown.Request, LetterSamples.Snapshot([]), Cancellation)).IsSuccess);
    }

    [Fact]
    public void The_request_limit_is_derived_from_the_configured_caps()
    {
        var snapshot = LetterSamples.Snapshot([]);

        var limit = MessageEndpoints.RequestLimit(snapshot);

        Assert.Equal(
            (snapshot.MaxDocumentsPerMessage * snapshot.MaxDocumentBytes) + (snapshot.MessageText.Max * 4L) + DocumentEndpoints.FormOverheadBytes,
            limit);
    }
}
