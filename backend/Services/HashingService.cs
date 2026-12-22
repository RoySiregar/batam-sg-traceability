using System.Security.Cryptography;
using System.Text;

namespace BatamSg.Api.Services;

public static class HashingService
{
    public static byte[] Sha256(ReadOnlySpan<byte> data) => SHA256.HashData(data);

    public static string Sha256Hex(ReadOnlySpan<byte> data) =>
        "0x" + Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public static string Sha256Hex(string text) =>
        Sha256Hex(Encoding.UTF8.GetBytes(text));

    public static byte[] HexToBytes(string hex)
    {
        var value = hex.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        if (value.Length == 0 || value.Length % 2 != 0)
        {
            throw new FormatException("Hex value must have an even number of characters.");
        }

        return Convert.FromHexString(value);
    }

    public static string BytesToHex(ReadOnlySpan<byte> bytes) =>
        "0x" + Convert.ToHexString(bytes).ToLowerInvariant();
}
