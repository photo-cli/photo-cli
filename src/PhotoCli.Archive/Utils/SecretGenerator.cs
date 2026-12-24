using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace PhotoCli.Archive.Utils;

public static class SecretGenerator
{
	public static string Base64UrlToken(int byteLength)
	{
		return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(byteLength));
	}

	public static string Code(string alphabet, int length)
	{
		return RandomNumberGenerator.GetString(alphabet, length);
	}

	/// <summary>
	/// Constant time comparison, so the time taken doesn't reveal how many leading characters of a guess are correct.
	/// </summary>
	public static bool FixedTimeEquals(string? candidate, string secret)
	{
		if (candidate == null)
			return false;
		return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(secret));
	}
}
