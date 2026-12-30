namespace PhotoCli.Archive.Options;

public class ToolOptions
{
	public const string YearFormatDefault = "yyyy";
	public const string MonthFormatDefault = "MM";
	public const string DayFormatDefault = "dd";
	public const string DateFormatWithMonthDefault = "yyyy.MM";
	public const string DateFormatWithDayDefault = "yyyy.MM.dd";
	public const string DateTimeFormatWithMinutesDefault = "yyyy.MM.dd_HH.mm";
	public const string DateTimeFormatWithSecondsDefault = "yyyy.MM.dd_HH.mm.ss";
	public const string AddressSeparatorDefault = "-";
	public const string FolderAppendSeparatorDefault = "-";
	public const string DayRangeSeparatorDefault = "-";
	public const string SameNameNumberSeparatorDefault = "-";
	public const string PhotoFormatInvalidFolderNameDefault = "invalid-photo-format";
	public const string NoPhotoTakenDateFolderNameDefault = "no-photo-taken-date";
	public const string NoAddressFolderNameDefault = "no-address";
	public const string NoAddressAndPhotoTakenDateFolderNameDefault = "no-address-and-no-photo-taken-date";
	public const string PhotoOrganizerReportCsvDefault = "photo-cli-report.csv";
	public const string DryRunCsvReportFileNameDefault = "photo-cli-dry-run.csv";
	public const string ArchivePhotoTakenDateHashSeparatorDefault = "-";
	public const byte ConnectionLimitDefault = 4;
	public const byte CoordinatePrecisionDefault = 4;
	public static readonly string[] SupportedExtensionsDefault = ["jpg", "jpeg", "heic", "png", "hif"];
	public static readonly string[] CompanionExtensionsDefault = ["mov"];
	public const bool LogCategoryNameOutputDefault = false;
	public const string MacOsCommandDefault = "open";
	public const string MacOsArgumentPrefixDefault = "-a Preview";
	public static readonly Dictionary<string, string> LogLevelDefault = new()
	{
		{ "Default", nameof(Microsoft.Extensions.Logging.LogLevel.Error) },
		{ "PhotoCli", nameof(Microsoft.Extensions.Logging.LogLevel.Warning) },
		{ "PhotoCli.Services.Implementations.ReverseGeocodes", nameof(Microsoft.Extensions.Logging.LogLevel.Warning) },
		{ "Polly", nameof(Microsoft.Extensions.Logging.LogLevel.Warning) },
		{ "Microsoft", nameof(Microsoft.Extensions.Logging.LogLevel.Warning) },
		{ "System.Net.Http.HttpClient", nameof(Microsoft.Extensions.Logging.LogLevel.Warning) },
	};

	public ToolOptions(ToolOptionsRaw options)
	{
		YearFormat = options.YearFormat ?? YearFormatDefault;
		MonthFormat = options.MonthFormat ?? MonthFormatDefault;
		DayFormat = options.DayFormat ?? DayFormatDefault;
		DateFormatWithMonth = options.DateFormatWithMonth ?? DateFormatWithMonthDefault;
		DateFormatWithDay = options.DateFormatWithDay ?? DateFormatWithDayDefault;
		DateTimeFormatWithMinutes = options.DateTimeFormatWithMinutes ?? DateTimeFormatWithMinutesDefault;
		DateTimeFormatWithSeconds = options.DateTimeFormatWithSeconds ?? DateTimeFormatWithSecondsDefault;
		AddressSeparator = options.AddressSeparator ?? AddressSeparatorDefault;
		FolderAppendSeparator = options.FolderAppendSeparator ?? FolderAppendSeparatorDefault;
		DayRangeSeparator = options.DayRangeSeparator ?? DayRangeSeparatorDefault;
		SameNameNumberSeparator = options.SameNameNumberSeparator ?? SameNameNumberSeparatorDefault;
		PhotoFormatInvalidFolderName = options.PhotoFormatInvalidFolderName ?? PhotoFormatInvalidFolderNameDefault;
		NoPhotoTakenDateFolderName = options.NoPhotoTakenDateFolderName ?? NoPhotoTakenDateFolderNameDefault;
		NoAddressFolderName = options.NoAddressFolderName ?? NoAddressFolderNameDefault;
		NoAddressAndPhotoTakenDateFolderName = options.NoAddressAndPhotoTakenDateFolderName ?? NoAddressAndPhotoTakenDateFolderNameDefault;
		CsvReportFileName = options.CsvReportFileName ?? PhotoOrganizerReportCsvDefault;
		DryRunCsvReportFileName = options.DryRunCsvReportFileName ?? DryRunCsvReportFileNameDefault;
		ConnectionLimit = options.ConnectionLimit ?? ConnectionLimitDefault;
		BigDataCloudApiKey = options.BigDataCloudApiKey;
		GoogleMapsApiKey = options.GoogleMapsApiKey;
		LocationIqApiKey = options.LocationIqApiKey;
		ArchivePath = options.ArchivePath;
		ArchiveDatabasePath = options.ArchiveDatabasePath;
		ArchivePhotoTakenDateHashSeparator = options.ArchivePhotoTakenDateHashSeparator ?? ArchivePhotoTakenDateHashSeparatorDefault;
		CoordinatePrecision = options.CoordinatePrecision ?? CoordinatePrecisionDefault;
		SupportedExtensions = options.SupportedExtensions ?? SupportedExtensionsDefault;
		CompanionExtensions = options.CompanionExtensions ?? CompanionExtensionsDefault;
		LogCategoryNameOutput = options.LogCategoryNameOutput ?? LogCategoryNameOutputDefault;
		MacOsCommand = options.MacOsCommand ?? MacOsCommandDefault;
		MacOsArgumentPrefix = options.MacOsArgumentPrefix ?? MacOsArgumentPrefixDefault;
		// A copy: saving a log level changes the dictionary, which must not change the defaults of the process.
		LogLevel = options.LogLevel ?? new Dictionary<string, string>(LogLevelDefault);
	}

	public Dictionary<string, string>? LogLevel { get; set; }
	public string YearFormat { get; set; }
	public string MonthFormat { get; set; }
	public string DayFormat { get; set; }

	public string DateFormatWithMonth { get; set; }
	public string DateFormatWithDay { get; set; }
	public string DateTimeFormatWithMinutes { get; set; }
	public string DateTimeFormatWithSeconds { get; set; }
	public string AddressSeparator { get; set; }
	public string FolderAppendSeparator { get; set; }
	public string DayRangeSeparator { get; set; }
	public string SameNameNumberSeparator { get; set; }
	public string PhotoFormatInvalidFolderName { get; set; }
	public string NoPhotoTakenDateFolderName { get; set; }
	public string NoAddressFolderName { get; set; }
	public string NoAddressAndPhotoTakenDateFolderName { get; set; }

	public string CsvReportFileName { get; set; }
	public string DryRunCsvReportFileName { get; set; }

	public byte ConnectionLimit { get; set; }
	public string? BigDataCloudApiKey { get; set; }
	public string? GoogleMapsApiKey { get; set; }
	public string? LocationIqApiKey { get; set; }
	public string? ArchivePath { get; set; }
	public string? ArchiveDatabasePath { get; set; }
	public byte CoordinatePrecision { get; set; }
	public string ArchivePhotoTakenDateHashSeparator { get; set; }
	public string[] SupportedExtensions { get; set; }
	public string[] CompanionExtensions { get; set; }
	public bool LogCategoryNameOutput { get; set; }
	public string MacOsCommand { get; set; }
	public string MacOsArgumentPrefix { get; set; }

	public static ToolOptions Default()
	{
		return new ToolOptions(new ToolOptionsRaw());
	}
}
