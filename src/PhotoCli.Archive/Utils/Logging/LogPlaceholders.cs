namespace PhotoCli.Archive.Utils.Logging;

/// <summary>
/// Names of the message template values that hold file paths (<see cref="LoggerExtensions"/>): a logger that formats its own output can tell them from the
/// rest of the message, for example to print them as they are instead of as markup.
/// </summary>
public static class LogPlaceholders
{
	public const string Path = "Path";
	public const string Path1 = "Path1";
	public const string Path2 = "Path2";
}
