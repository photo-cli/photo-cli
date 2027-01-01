#region Global using

global using System.Globalization;
global using System.Net;
global using System.Reflection;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using PhotoCli.Models;
global using PhotoCli.Models.Enums;
global using PhotoCli.Options;
global using PhotoCli.Options.Validators;
global using PhotoCli.Runners;
global using PhotoCli.Services.Contracts;
global using PhotoCli.Services.Implementations;
global using PhotoCli.Utils;
global using PhotoCli.Utils.Extensions;
global using PhotoCli.Utils.Validators;
global using PhotoCli.Archive.Models;
global using PhotoCli.Archive.Models.Enums;
global using PhotoCli.Archive.Models.ReverseGeocode;
global using PhotoCli.Archive.Models.ReverseGeocode.BigDataCloud;
global using PhotoCli.Archive.Models.ReverseGeocode.GoogleMaps;
global using PhotoCli.Archive.Models.ReverseGeocode.OpenStreetMap;
global using PhotoCli.Archive.Options;
global using PhotoCli.Archive.Services.Contracts;
global using PhotoCli.Archive.Services.Contracts.ReverseGeocodes;
global using PhotoCli.Archive.Services.Implementations;
global using PhotoCli.Archive.Services.Implementations.ReverseGeocodes;
global using PhotoCli.Archive.Utils;
global using PhotoCli.Archive.Utils.Extensions;
global using PhotoCli.Archive.Utils.Logging;
using System.IO.Abstractions;
using CommandLine;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using PhotoCli.Archive.McpTools;
using PhotoCli.Utils.Logging;
using Spectre.Console;
using ValidationResult = FluentValidation.Results.ValidationResult;

#endregion

namespace PhotoCli;

public static class Program
{
	public static Task<int> Main(string[] args)
	{
		return Main(args, AnsiConsole.Console);
	}

	public static async Task<int> Main(IReadOnlyList<string> args, IAnsiConsole ansiConsole)
	{
		if (!ParseArgs(args, out var baseOptions, out var exitCode, ansiConsole))
			return (int)exitCode;

		try
		{
			return await RunVerb(baseOptions, ansiConsole);
		}
		catch (UnreadableSettingsFileException e)
		{
			// Standard error, as standard output is the channel of the MCP server.
			await Console.Error.WriteLineAsync(e.Message);
			return (int)ExitCode.AppSettingsInvalidFile;
		}
	}

	private static Task<int> RunVerb(object baseOptions, IAnsiConsole ansiConsole)
	{
		IHost host;
		switch (baseOptions)
		{
			case AddressOptions reverseGeocodeOptions:
				{
					var validationResultReverseGeocode = new AddressOptionsValidator().Validate(reverseGeocodeOptions);
					if (!validationResultReverseGeocode.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultReverseGeocode);
						return ReturnExitCode(ExitCode.AddressOptionsValidationFailed);
					}

					host = BuildHostWithReverseGeocode<AddressRunner, AddressOptions>(reverseGeocodeOptions, false, ansiConsole);
					break;
				}
			case InfoOptions infoOptions:
				var validationResultInfo = new InfoOptionsValidator().Validate(infoOptions);
				if (!validationResultInfo.IsValid)
				{
					WriteErrorOutputValidationErrors(validationResultInfo);
					return ReturnExitCode(ExitCode.InfoOptionsValidationFailed);
				}
				host = BuildHostWithReverseGeocode<InfoRunner, InfoOptions>(infoOptions, false, ansiConsole);
				break;
			case CopyOptions copyOptions:
				{
					var validationResultCopy = new CopyOptionsValidator().Validate(copyOptions);
					if (!validationResultCopy.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultCopy);
						return ReturnExitCode(ExitCode.CopyOptionsValidationFailed);
					}
					host = BuildHostWithReverseGeocode<CopyRunner, CopyOptions>(copyOptions, false, ansiConsole);
					break;
				}
			case ArchiveOptions archiveOptions:
				{
					var validationResultCopy = new ArchiveOptionsValidator().Validate(archiveOptions);
					if (!validationResultCopy.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultCopy);
						return ReturnExitCode(ExitCode.ArchiveOptionsValidationFailed);
					}

					host = BuildHostWithReverseGeocode<ArchiveRunner, ArchiveOptions>(archiveOptions, true, ansiConsole,
						toolOptionsRaw => ArchiveDatabaseOptionsFactory.FromArchive(archiveOptions, toolOptionsRaw));

					break;
				}
			case SettingsOptions settingsOptions:
				{
					var validationResultSettings = new SettingsOptionsValidator().Validate(settingsOptions);
					if (!validationResultSettings.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultSettings);
						return ReturnExitCode(ExitCode.SettingsOptionsValidationFailed);
					}
					// The reset is the way out of a settings file with invalid values or invalid JSON, so it doesn't read the file.
					host = BuildHost<SettingsRunner, SettingsOptions>(settingsOptions, ansiConsole, useSettingsFile: !settingsOptions.Reset);
					break;
				}
			case ListOptions listOptions:
				{
					var validationResultList = new ListOptionsValidator().Validate(listOptions);
					if (!validationResultList.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultList);
						return ReturnExitCode(ExitCode.ListOptionsValidationFailed);
					}
					host = BuildHost<ListRunner, ListOptions>(listOptions, ansiConsole,
						toolOptionsRaw => ArchiveDatabaseOptionsFactory.FromList(listOptions, toolOptionsRaw));
					break;
				}
			case McpOptions mcpOptions:
				{
					var validationResultMcp = new McpOptionsValidator().Validate(mcpOptions);
					if (!validationResultMcp.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultMcp);
						return ReturnExitCode(ExitCode.McpOptionsValidationFailed);
					}
					return RunMcpServer(mcpOptions);
				}
			case SkillOptions skillOptions:
				{
					var validationResultSkill = new SkillOptionsValidator().Validate(skillOptions);
					if (!validationResultSkill.IsValid)
					{
						WriteErrorOutputValidationErrors(validationResultSkill);
						return ReturnExitCode(ExitCode.SkillOptionsValidationFailed);
					}
					host = BuildHost<SkillRunner, SkillOptions>(skillOptions, ansiConsole);
					break;
				}
			default:
				throw new PhotoCliException($"Not defined: {baseOptions}");
		}

		using var serviceScope = host.Services.CreateScope();
		return MainWithServiceProvider(serviceScope.ServiceProvider);
	}

	private static void WriteErrorOutputValidationErrors(ValidationResult validationResult)
	{
		var ansiConsoleExtended = new AnsiConsoleExtended(AnsiConsole.Console);
		foreach (var validationResultError in validationResult.Errors)
			ansiConsoleExtended.WriteLine(validationResultError.ErrorMessage, Color.Red);
	}

	public static async Task<int> MainWithServiceProvider(IServiceProvider serviceProvider)
	{
		var consoleWriter = serviceProvider.GetRequiredService<IConsoleWriter>();
		var toolOptions = serviceProvider.GetRequiredService<ToolOptions>();
		var toolOptionsValidator = serviceProvider.GetRequiredService<IValidator<ToolOptions>>();

		var toolOptionsValidationResult = toolOptionsValidator.Validate(toolOptions);
		// Saving a setting is a way to correct one that is refused: the settings verb validates it before it saves.
		var savesASetting = serviceProvider.GetService<SettingsOptions>() is { Key: not null, Value: not null };
		if (!toolOptionsValidationResult.IsValid && !savesASetting)
		{
			var settingsFilePath = AppSettingsLocation.SettingsFilePath(serviceProvider.GetRequiredService<IFileSystem>());
			consoleWriter.WriteError($"{settingsFilePath} has some invalid settings. "
				+ $"Correct them via `{OptionNames.ApplicationAlias} {OptionNames.SettingsVerb} --{OptionNames.KeyOptionNameLong} (name) --{OptionNames.ValueOptionNameLong} (value)`, "
				+ $"or reset all settings via `{OptionNames.ApplicationAlias} {OptionNames.SettingsVerb} --{OptionNames.ResetOptionNameLong}`");
			foreach (var validationResultError in toolOptionsValidationResult.Errors)
				consoleWriter.WriteError(validationResultError.ToString());
			return (int)ExitCode.AppSettingsInvalidFile;
		}

		if (toolOptionsValidationResult.IsValid)
		{
			ServicePointManager.DefaultConnectionLimit = toolOptions.ConnectionLimit;
		}

		var validationRuntimeExitCode = ValidateRuntimeValidations(serviceProvider, consoleWriter);
		if (validationRuntimeExitCode.HasValue)
			return (int)validationRuntimeExitCode.Value;

		var apiKeyStore = serviceProvider.GetRequiredService<ApiKeyStore>();
		var apiKeyStoreValidationResult = new ApiKeyStoreValidator().Validate(apiKeyStore);
		if (!apiKeyStoreValidationResult.IsValid)
		{
			foreach (var validationResultError in apiKeyStoreValidationResult.Errors)
				Console.Error.WriteLine(validationResultError);
			return (int)ExitCode.ApiKeyStoreValidationFailed;
		}

		var consoleRunner = serviceProvider.GetRequiredService<IConsoleRunner>();
		var logger = serviceProvider.GetRequiredService<ILogger<IConsoleRunner>>();
		ExitCode exitCode;
		try
		{
			// The list verb reports no progress, and scripts read its output: when the output is redirected, the status would be written into it as text.
			exitCode = consoleRunner is ListRunner
				? await consoleRunner.Execute()
				: await AnsiConsole.Status()
					.Spinner(Spinner.Known.Dots2)
					.SpinnerStyle(Style.Parse("blue"))
					.StartAsync("-",
						async spectreStatusContext =>
						{
							consoleWriter.InitializeSpectreContext(spectreStatusContext);
							return await consoleRunner.Execute();
						});
		}
		catch (Exception e)
		{
			logger.LogCritical(e, "Unhandled exception");
			exitCode = ExitCode.UnexpectedError;
		}
		var exitCodeValue = (int)exitCode;
		if (exitCode != ExitCode.Success)
			consoleWriter.WriteError($"Process failed with a error code {exitCodeValue} ({exitCode})");
		else
			logger.LogInformation("{Type}, exists with code {ProcessCode} ({ExitCodeEnum})", consoleRunner.GetType().Name, exitCodeValue, exitCode);
		return exitCodeValue;
	}

	public static IHost BuildHost<TConsoleRunner, TOptions>(TOptions options, IAnsiConsole ansiConsole,
		Func<ToolOptionsRaw, ArchiveDatabaseOptions?>? archiveDatabaseOptionsFactory = null, bool useSettingsFile = true)
		where TOptions : class where TConsoleRunner : IConsoleRunner
	{
		return BuildHostCore<TConsoleRunner>((services, _) =>
		{
			services.AddSingleton(options);
			services.AddSingleton(new ApiKeyStore());
		}, ansiConsole, archiveDatabaseOptionsFactory, useSettingsFile);
	}

	public static IHost BuildHostWithReverseGeocode<TConsoleRunner, TOptions>(TOptions options, bool useDbReverseGeocodeCache, IAnsiConsole ansiConsole,
		Func<ToolOptionsRaw, ArchiveDatabaseOptions?>? archiveDatabaseOptionsFactory = null)
		where TOptions : class, IReverseGeocodeOptions where TConsoleRunner : IConsoleRunner
	{
		return BuildHostCore<TConsoleRunner>((services, configuration) =>
		{
			services.AddSingleton<IReverseGeocodeOptions>(options);
			services.AddSingleton(options);

			if (options is IArchivePipelineOptions archivePipelineOptions)
			{
				services.AddSingleton(archivePipelineOptions);
			}

			services.AddReverseGeocodeServices(ApiKeyStore.Build(configuration, options), UserAgent.Instance(), useDbReverseGeocodeCache);
		}, ansiConsole, archiveDatabaseOptionsFactory);
	}

	private static IHost BuildHostCore<TConsoleRunner>(Action<IServiceCollection, IConfigurationRoot>? additionalConfigureServices, IAnsiConsole ansiConsole,
		Func<ToolOptionsRaw, ArchiveDatabaseOptions?>? archiveDatabaseOptionsFactory = null, bool useSettingsFile = true) where TConsoleRunner : IConsoleRunner
	{
		Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

		var builder = new HostBuilder().ConfigureServices(services =>
		{
			var (configuration, toolOptionsRaw) = useSettingsFile ? ReadSettings(new FileSystem()) : (new ConfigurationBuilder().Build(), new ToolOptionsRaw());

			services.Configure<ToolOptionsRaw>(configuration);

			var toolOptions = new ToolOptions(toolOptionsRaw);

			services.AddTransient(typeof(IConsoleRunner), typeof(TConsoleRunner));
			services.AddTransient<IFileSystem, FileSystem>();
			services.AddArchivePipelineServices();
			services.AddArchiveDatabaseWriteServices();
			services.AddTransient<ICsvService, CsvService>();
			services.AddTransient<IExifOrganizerService, ExifOrganizerService>();
			services.AddTransient<IFolderRenamerService, FolderRenamerService>();
			services.AddTransient<IValidator<ToolOptions>, ToolOptionsValidator>();
			services.AddTransient<IProcessLauncher, ProcessLauncher>();

			services.AddSingleton(configuration);
			services.AddSingleton(toolOptions);
			services.AddSingleton<IConsoleWriter, ConsoleWriter>();
			services.AddSingleton<Statistics>();
			services.AddSingleton<ILoggerProvider, AnsiConsoleLoggerProvider>();
			services.AddSingleton(ansiConsole);
			services.AddSingleton<AnsiConsoleExtended>();

			additionalConfigureServices?.Invoke(services, configuration);

			if (archiveDatabaseOptionsFactory != null)
			{
				var archiveDatabaseOptions = archiveDatabaseOptionsFactory(toolOptionsRaw);
				if (archiveDatabaseOptions != null)
				{
					services.AddSingleton(archiveDatabaseOptions);
					services.AddSingleton<IArchivePathResolver, ArchivePathResolver>();
				}
			}
		});
		return builder.UseConsoleLifetime().Build();
	}

	private static (IConfigurationRoot Configuration, ToolOptionsRaw ToolOptionsRaw) ReadSettings(IFileSystem fileSystem)
	{
		try
		{
			var configuration = AppSettingsLocation.BuildConfiguration(fileSystem);
			return (configuration, configuration.Get<ToolOptionsRaw>() ?? new ToolOptionsRaw());
		}
		// Not JSON, a value of another type than the setting (a text for a number), or no permission to read the file.
		catch (Exception e) when (e is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
		{
			// The innermost message says where the JSON is wrong, but for a wrong type only the outer one names the setting.
			var reason = e is InvalidOperationException ? e.Message : e.GetBaseException().Message;
			throw new UnreadableSettingsFileException($"{AppSettingsLocation.SettingsFilePath(fileSystem)} can't be read: {reason} "
				+ $"Correct the file, or reset all settings via `{OptionNames.ApplicationAlias} {OptionNames.SettingsVerb} --{OptionNames.ResetOptionNameLong}`", e);
		}
	}

	private static bool ParseArgs(IReadOnlyList<string> args, out object parsedObject, out ExitCode exitCode, IAnsiConsole ansiConsole)
	{
		var commandLineArgsParsed = Parser.Default.ParseArguments<CopyOptions, InfoOptions, ArchiveOptions, AddressOptions, SettingsOptions, ListOptions, McpOptions, SkillOptions>(args);
		if (commandLineArgsParsed.Tag == ParserResultType.NotParsed)
		{
			var notParsedResult = (NotParsed<object>)commandLineArgsParsed;
			if (notParsedResult.Errors.IsHelp())
			{
				switch (args.Count)
				{
					case 1:
						HelpTextBuilder.ExtendedHelpWritingToConsole(ansiConsole);
						break;
					case 2:
						var helpVerb = args[1];
						// Can't use CommandLineParser's UsageExamples when using Nullable Reference Types. ref: https://github.com/commandlineparser/commandline/issues/714 , we are building on our own.
						HelpTextBuilder.ExampleUsages(helpVerb, ansiConsole);
						break;
				}

				exitCode = ExitCode.Success;
			}
			else if (notParsedResult.Errors.IsVersion())
			{
				exitCode = ExitCode.Success;
			}
			else
			{
				if (args.Count == 0)
					HelpTextBuilder.ExtendedHelpWritingToConsole(ansiConsole);
				exitCode = ExitCode.ParseArgsFailed;
			}
			parsedObject = null!;
			return false;
		}

		parsedObject = ((Parsed<object>)commandLineArgsParsed).Value;
		exitCode = ExitCode.Unset;
		return true;
	}

	private static Task<int> ReturnExitCode(ExitCode exitCode)
	{
		return Task.FromResult((int)exitCode);
	}

	private static async Task<int> RunMcpServer(McpOptions options)
	{
		var fileSystem = new FileSystem();
		var (_, toolOptionsRaw) = ReadSettings(fileSystem);
		var toolOptions = new ToolOptions(toolOptionsRaw);

		// Standard output is the MCP channel: startup errors go to standard error.
		var toolOptionsValidator = new ToolOptionsValidator(Microsoft.Extensions.Logging.Abstractions.NullLogger<ToolOptionsValidator>.Instance);
		var toolOptionsExitCode = McpServerStartup.ValidateToolOptions(toolOptions, toolOptionsValidator, fileSystem, Console.Error);
		if (toolOptionsExitCode.HasValue)
		{
			return (int)toolOptionsExitCode.Value;
		}

		var archiveDatabaseOptions = ArchiveDatabaseOptionsFactory.FromMcp(options, toolOptionsRaw);
		var (databaseExitCode, immutable) = await McpServerStartup.CheckArchiveDatabase(archiveDatabaseOptions, fileSystem, Console.Error);
		if (databaseExitCode.HasValue)
		{
			return (int)databaseExitCode.Value;
		}

		var builder = Host.CreateApplicationBuilder();
		builder.Logging.ClearProviders();
		builder.Services.AddArchiveReadServices(archiveDatabaseOptions, readOnly: true, toolOptions, immutable);
		builder.Services.AddArchiveLocalServices();

		// stdio runs on the user's machine for a local client, so it also gets the tools that open photos in the local viewer.
		builder.Services
			.AddMcpServer()
			.WithStdioServerTransport()
			.WithTools<ArchiveQueryMcpTools>()
			.WithTools<ArchiveLocalMcpTools>();

		await builder.Build().RunAsync();
		return (int)ExitCode.Success;
	}

	private static ExitCode? ValidateRuntimeValidations(IServiceProvider serviceProvider, IConsoleWriter consoleWriter)
	{
		var archiveOptions = serviceProvider.GetService<ArchiveOptions>();
		if (archiveOptions != null)
			return ValidateArchiveRuntimeValidations(serviceProvider, consoleWriter);
		return null;
	}

	private static ExitCode? ValidateArchiveRuntimeValidations(IServiceProvider serviceProvider, IConsoleWriter consoleWriter)
	{
		var archiveDatabaseOptions = serviceProvider.GetService<ArchiveDatabaseOptions>();
		if (archiveDatabaseOptions == null || archiveDatabaseOptions.Path.IsMissing())
		{
			var outputPathInfo = BaseValidator<ArchiveOptions>.GetOptionFormatByType(typeof(ArchiveOptions), nameof(ArchiveOptions.OutputPath));
			consoleWriter.WriteError($"{outputPathInfo} is required");
			return ExitCode.ArchiveOptionsValidationFailed;
		}
		return null;
	}
}
