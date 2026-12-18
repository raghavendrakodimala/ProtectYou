using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ProtectYou.Application.Caseload;

/// <summary>The fictional masked-account digits of a payee (LD-17): no bank data is stored (FR-127).</summary>
public static class PayeeMask
{
    private const uint Modulus = 10_000;

    /// <summary>
    /// <c>d4</c> of LD-17: the first 4 bytes of SHA-256 of the payee id's 16 bytes (<see cref="Guid.ToByteArray()"/>), as a
    /// big-endian unsigned integer, modulo 10,000.
    /// </summary>
    /// <param name="payeeId">The payee id.</param>
    /// <returns>A number from 0 to 9999; the Api zero-pads it to four digits.</returns>
    public static int Digits(Guid payeeId)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(payeeId.ToByteArray(), hash);
        return (int)(BinaryPrimitives.ReadUInt32BigEndian(hash) % Modulus);
    }
}
