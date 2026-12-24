namespace PhotoCli.Archive.Utils;

public static class Constants
{
	public const string CsvExtensionRegex = @"^.*\.(csv|CSV)$";
	public const string PhotoExtensionRegex = @"^.*\.(jpg|JPG|jpeg|JPEG|heic|HEIC|hif|HIF)$";
	public const string AppSettingsFileName = "appsettings.json";
	public const string VerifyFileHashFileName = "sha1.lst";
	public const string ArchiveSQLiteDatabaseFileName = "photo-cli.sqlite3";
	public const string SkillsResourcePrefix = "Skills/";
	public const string SkillName = "photocli";
	public const string ClaudeDirectoryName = ".claude";
	public const string ClaudeConfigDirectoryEnvironmentKey = "CLAUDE_CONFIG_DIR";
}
