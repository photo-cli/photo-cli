using System.Globalization;

namespace PhotoCli.Archive.Utils.Extensions;

internal static class DateTimeExtensions
{
	/// <summary>The culture photo-cli sets for itself.</summary>
	private static readonly CultureInfo NameCulture = CultureInfo.GetCultureInfo("en-US");

	/// <summary>
	/// The date as a part of a file or folder name, the same on every computer: an application that references the library can run with another culture, whose
	/// calendar may count the years differently (2548 for 2005 in Thailand).
	/// </summary>
	public static string ToName(this DateTime dateTime, string format)
	{
		return dateTime.ToString(format, NameCulture);
	}
}
