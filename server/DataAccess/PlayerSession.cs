using System.Security.Cryptography;

namespace DataAccess;

/// <summary>
/// What a browser needs to reclaim its seat later. The token is the secret half — it is handed
/// only to the player it belongs to, over their own connection.
/// </summary>
public sealed record PlayerSession(Guid PlayerId, string Token, string RoomCode);

public static class PlayerTokens
{
    private const int TokenBytes = 32;

    public static string New() => Base64Url(RandomNumberGenerator.GetBytes(TokenBytes));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class RoomCodes
{
    // I, O, 0 and 1 are left out so codes are easy to read out loud.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Length = 4;

    public static string New()
    {
        var chars = new char[Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }
}
