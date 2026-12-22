using System.Security.Cryptography;
using System.Text;

namespace BatamSg.Api.Services;

public sealed record MerkleResult(string Root, IReadOnlyList<string> Leaves);

public sealed class MerkleService
{
    // Leaf: SHA256(0x00 || canonicalJson)
    // Node: SHA256(0x01 || left || right)
    // Odd node at a level is duplicated.
    public MerkleResult Compute(IReadOnlyList<string> canonicalItems)
    {
        if (canonicalItems.Count == 0)
        {
            throw new ArgumentException("At least one batch item is required for a Merkle root.", nameof(canonicalItems));
        }

        var leaves = new List<byte[]>(canonicalItems.Count);
        var leafHex = new List<string>(canonicalItems.Count);

        foreach (var item in canonicalItems)
        {
            var payload = Encoding.UTF8.GetBytes(item);
            var prefixed = new byte[payload.Length + 1];
            prefixed[0] = 0x00;
            Buffer.BlockCopy(payload, 0, prefixed, 1, payload.Length);

            var leaf = SHA256.HashData(prefixed);
            leaves.Add(leaf);
            leafHex.Add(HashingService.BytesToHex(leaf));
        }

        var layer = leaves;
        while (layer.Count > 1)
        {
            var next = new List<byte[]>((layer.Count + 1) / 2);
            for (var i = 0; i < layer.Count; i += 2)
            {
                var left = layer[i];
                var right = i + 1 < layer.Count ? layer[i + 1] : left;
                next.Add(HashNode(left, right));
            }

            layer = next;
        }

        return new MerkleResult(HashingService.BytesToHex(layer[0]), leafHex);
    }

    private static byte[] HashNode(byte[] left, byte[] right)
    {
        var buffer = new byte[1 + left.Length + right.Length];
        buffer[0] = 0x01;
        Buffer.BlockCopy(left, 0, buffer, 1, left.Length);
        Buffer.BlockCopy(right, 0, buffer, 1 + left.Length, right.Length);
        return SHA256.HashData(buffer);
    }
}
