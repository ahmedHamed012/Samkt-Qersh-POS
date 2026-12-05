using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using FishRestaurant.Application.Abstractions;

namespace FishRestaurant.Infrastructure.Security;

/// <summary>
/// DPAPI with <see cref="DataProtectionScope.LocalMachine"/>: any process on this PC can decrypt, nothing off it can
/// (ADR-005). The extra entropy stops other DPAPI-aware software from trivially reading our blobs.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FishRestaurant.Station.v1");

    public string Protect(string plainText)
    {
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.LocalMachine);
        return Convert.ToBase64String(bytes);
    }

    public string Unprotect(string protectedText)
    {
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, DataProtectionScope.LocalMachine);
        return Encoding.UTF8.GetString(bytes);
    }
}
