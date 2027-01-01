namespace PhotoCli.Utils;

/// <summary>
/// The settings file isn't valid JSON, or a value in it has another type than the setting. The message names the file and is meant for the user.
/// </summary>
public class UnreadableSettingsFileException : PhotoCliException
{
	public UnreadableSettingsFileException(string message, Exception innerException) : base(message, innerException)
	{
	}
}
