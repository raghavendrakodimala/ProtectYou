using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Identity;
using ProtectYou.Infrastructure.Seeding;

namespace ProtectYou.Api.IntegrationTests.Documents;

/// <summary>Builders for E40 requests and test files (T7.03).</summary>
internal static class UploadSupport
{
    /// <summary>An open claim of the seed (assigned to adjuster A; any adjuster may attach).</summary>
    public const string OpenClaim = "UK-MOT-000123";

    public static byte[] Pdf(int extraBytes = 0, byte fill = 0x20) => Build("%PDF-1.7\n"u8, extraBytes, fill);

    public static byte[] Png(int extraBytes = 0) => Build([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], extraBytes, 0x01);

    public static byte[] Jpeg(int extraBytes = 0) => Build([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46], extraBytes, 0x02);

    public static byte[] Heic() => Build([0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x68, 0x65, 0x69, 0x63], 64, 0x03);

    public static byte[] PlainText() => Encoding.UTF8.GetBytes("This is plain text renamed to .pdf");

    public static string Token(WorkbenchFactory factory, SeedUser user) =>
        factory.Services.GetRequiredService<ITokenIssuer>()
            .Issue(User.Create(user.Id, user.Username, user.Username, user.Role, _ => "not-a-hash")).AccessToken;

    /// <summary>A form with the fields in the order given, then the file section; null values are left out.</summary>
    public static MultipartFormDataContent Form(
        string? documentType,
        string? confirmed,
        byte[]? file,
        string fileName = "photo.pdf",
        string fileField = "file")
    {
        var form = new MultipartFormDataContent();
        if (documentType is not null)
        {
            form.Add(new StringContent(documentType), "documentType");
        }

        if (confirmed is not null)
        {
            form.Add(new StringContent(confirmed), "confirmedClaimNumber");
        }

        if (file is not null)
        {
            var part = new ByteArrayContent(file);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                // MultipartFormDataContent.Add refuses an empty or blank file name; write the header by hand.
                part.Headers.TryAddWithoutValidation("Content-Disposition", $"form-data; name=\"{fileField}\"; filename=\"{fileName}\"");
                form.Add(part);
            }
            else
            {
                form.Add(part, fileField, fileName);
            }
        }

        return form;
    }

    public static HttpRequestMessage Request(string claim, string? bearer, string? key, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/claims/{claim}/documents", UriKind.Relative))
        {
            Content = content,
        };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return request;
    }

    public static string NewKey() => Guid.NewGuid().ToString("N");

    public static string[] FilesUnder(string root) =>
        Directory.Exists(root) ? Directory.GetFiles(root, "*", SearchOption.AllDirectories) : [];

    private static byte[] Build(ReadOnlySpan<byte> signature, int extraBytes, byte fill)
    {
        var bytes = new byte[signature.Length + extraBytes];
        signature.CopyTo(bytes);
        Array.Fill(bytes, fill, signature.Length, extraBytes);
        return bytes;
    }
}
