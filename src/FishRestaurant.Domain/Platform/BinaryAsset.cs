using System.Security.Cryptography;
using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Platform;

/// <summary>Binary blobs (logo, product images) stored in the DB so every station and agent can use them.</summary>
public sealed class BinaryAsset : Entity<int>
{
    private BinaryAsset()
    {
        Kind = string.Empty;
        ContentType = string.Empty;
        Data = [];
        Sha256 = string.Empty;
    }

    public BinaryAsset(string kind, string contentType, byte[] data, DateTime createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(data);
        Kind = kind;
        ContentType = contentType;
        Data = data;
        Sha256 = Convert.ToHexString(SHA256.HashData(data));
        CreatedAtUtc = createdAtUtc;
    }

    public string Kind { get; private set; }

    public string ContentType { get; private set; }

    public byte[] Data { get; private set; }

    public string Sha256 { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
}
