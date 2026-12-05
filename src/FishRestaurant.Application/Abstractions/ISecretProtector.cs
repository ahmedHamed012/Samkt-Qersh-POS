namespace FishRestaurant.Application.Abstractions;

/// <summary>Machine-bound encryption for secrets stored on a station (DPAPI LocalMachine).</summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    string Unprotect(string protectedText);
}
