using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using ProtectYou.Api.Common;
using ProtectYou.Api.Documents;
using ProtectYou.Application.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Api.Communications;

/// <summary>
/// Reads the E38 and E39 multipart body as a stream, with no form binding and no buffering to disk (LLD-7 "Streaming
/// upload", SEC-05). Fields come first: <c>repairerId</c>, <c>text</c>, <c>confirmedClaimNumber</c>, then one
/// <c>documentTypes[]</c> per file; then the <c>files[]</c> sections, which stream lazily to the use case. A repeated scalar
/// field, an unknown section, a file before its fields, a field after a file, a missing <c>confirmedClaimNumber</c> with
/// files and a <c>documentTypes[]</c> count different from the file count are refusals (400) with
/// <see cref="ValidationRules"/> tokens, never text (H52) and never a submitted value (SEC-11).
/// </summary>
public static class MessageMultipartReader
{
    /// <summary>The <c>repairerId</c> field.</summary>
    public const string RepairerIdField = "repairerId";

    /// <summary>The <c>text</c> field.</summary>
    public const string TextField = "text";

    /// <summary>The <c>documentTypes[]</c> field.</summary>
    public const string DocumentTypesField = "documentTypes[]";

    /// <summary>The <c>files[]</c> section.</summary>
    public const string FilesField = "files[]";

    /// <summary>Reads the fields and opens the file sections.</summary>
    /// <param name="request">The request.</param>
    /// <param name="defaults">The business defaults (the configured document types).</param>
    /// <param name="ct">The request token.</param>
    /// <returns>The parts, or the 400 refusal.</returns>
    public static async Task<Result<MessageParts>> ReadAsync(HttpRequest request, BusinessDefaultsSnapshot defaults, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(defaults);

        if (!MultipartRequestReader.TryOpenReader(request, out var reader))
        {
            return Refuse(MultipartRequestReader.BodyField, ValidationRules.Invalid);
        }

        Guid? repairerId = null;
        string? text = null;
        string? confirmed = null;
        List<DocumentType> types = [];
        MultipartSection? firstFile = null;
        try
        {
            while (await reader.ReadNextSectionAsync(ct) is { } section)
            {
                if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                    || !disposition.IsFormDisposition() && !disposition.IsFileDisposition()
                    || HeaderUtilities.RemoveQuotes(disposition.Name).Value is not { } name)
                {
                    return Refuse(MultipartRequestReader.BodyField, ValidationRules.Invalid);
                }

                if (disposition.IsFileDisposition())
                {
                    if (!string.Equals(name, FilesField, StringComparison.Ordinal))
                    {
                        return Refuse(MultipartRequestReader.BodyField, ValidationRules.Unexpected);
                    }

                    if (repairerId is null)
                    {
                        return Refuse(RepairerIdField, ValidationRules.Required);
                    }

                    if (text is null)
                    {
                        return Refuse(TextField, ValidationRules.Required);
                    }

                    if (confirmed is null)
                    {
                        return Refuse(MultipartRequestReader.ConfirmedClaimNumberField, ValidationRules.Required);
                    }

                    firstFile = section;
                    break;
                }

                var value = await MultipartRequestReader.ReadFieldAsync(section, ct);
                switch (name)
                {
                    case RepairerIdField:
                        if (repairerId is not null)
                        {
                            return Refuse(RepairerIdField, ValidationRules.Unexpected);
                        }

                        if (value is null || !Guid.TryParseExact(value, "D", out var id))
                        {
                            return Refuse(RepairerIdField, value is null ? ValidationRules.TooLong : ValidationRules.Invalid);
                        }

                        repairerId = id;
                        break;
                    case TextField:
                        if (text is not null)
                        {
                            return Refuse(TextField, ValidationRules.Unexpected);
                        }

                        // A text over the 16 KB cap is longer than any allowed text; the domain would refuse it as well.
                        if (value is null)
                        {
                            return Refuse(TextField, ValidationRules.TooLong);
                        }

                        text = value;
                        break;
                    case MultipartRequestReader.ConfirmedClaimNumberField:
                        if (confirmed is not null)
                        {
                            return Refuse(MultipartRequestReader.ConfirmedClaimNumberField, ValidationRules.Unexpected);
                        }

                        if (value is null)
                        {
                            return Refuse(MultipartRequestReader.ConfirmedClaimNumberField, ValidationRules.TooLong);
                        }

                        confirmed = value;
                        break;
                    case DocumentTypesField:
                        if (value is null || MultipartRequestReader.ConfiguredType(value, defaults) is not { } type)
                        {
                            return Refuse(DocumentTypesField, value is null ? ValidationRules.TooLong : ValidationRules.Invalid);
                        }

                        types.Add(type);
                        break;
                    default:
                        return Refuse(MultipartRequestReader.BodyField, ValidationRules.Unexpected);
                }
            }
        }
        catch (InvalidDataException)
        {
            return Refuse(MultipartRequestReader.BodyField, ValidationRules.Invalid);
        }
        catch (DecoderFallbackException)
        {
            return Refuse(MultipartRequestReader.BodyField, ValidationRules.Invalid);
        }

        if (repairerId is null)
        {
            return Refuse(RepairerIdField, ValidationRules.Required);
        }

        if (text is null)
        {
            return Refuse(TextField, ValidationRules.Required);
        }

        return Result<MessageParts>.Success(
            new MessageParts(repairerId.Value, text, confirmed, types, Files(reader, firstFile, types, ct)));
    }

    // The files stream one at a time; the use case reads each to its end before asking for the next. A section that is
    // not a file, a file beyond the types and a shortfall of files are refused while streaming (the use case deletes
    // what it wrote before the exception propagates).
    private static async IAsyncEnumerable<IncomingFile> Files(
        MultipartReader reader, MultipartSection? first, IReadOnlyList<DocumentType> types, [EnumeratorCancellation] CancellationToken ct)
    {
        var section = first;
        var index = 0;
        while (section is not null)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                || !disposition.IsFileDisposition()
                || !string.Equals(HeaderUtilities.RemoveQuotes(disposition.Name).Value, FilesField, StringComparison.Ordinal))
            {
                throw new MalformedUploadException(MultipartRequestReader.BodyField, ValidationRules.Unexpected);
            }

            if (index >= types.Count)
            {
                throw new MalformedUploadException(DocumentTypesField, ValidationRules.Invalid);
            }

            yield return new IncomingFile(types[index], MultipartRequestReader.FileNameOf(disposition), section.Body);
            index++;

            try
            {
                section = await reader.ReadNextSectionAsync(ct);
            }
            catch (InvalidDataException)
            {
                throw new MalformedUploadException(MultipartRequestReader.BodyField, ValidationRules.Invalid);
            }
        }

        if (index != types.Count)
        {
            throw new MalformedUploadException(DocumentTypesField, ValidationRules.Invalid);
        }
    }

    private static Result<MessageParts> Refuse(string field, string rule) =>
        Result<MessageParts>.Failure(MultipartRequestReader.ValidationError(field, rule));
}

/// <summary>What the reader hands the endpoint once the fields are read.</summary>
/// <param name="RepairerId">The <c>repairerId</c> field.</param>
/// <param name="Text">The <c>text</c> field.</param>
/// <param name="ConfirmedClaimNumber">The <c>confirmedClaimNumber</c> field; null when absent (then there are no files).</param>
/// <param name="DocumentTypes">The <c>documentTypes[]</c> values.</param>
/// <param name="Files">The files, streamed lazily.</param>
public sealed record MessageParts(
    Guid RepairerId,
    string Text,
    string? ConfirmedClaimNumber,
    IReadOnlyList<DocumentType> DocumentTypes,
    IAsyncEnumerable<IncomingFile> Files);
