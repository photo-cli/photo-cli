using System.IO.Abstractions;
using FluentValidation;

namespace PhotoCli.Runners;

public class SettingsRunner : IConsoleRunner
{
	private readonly SettingsOptions _cliOptions;
	private readonly IConsoleWriter _consoleWriter;
	private readonly IFileSystem _fileSystem;
	private readonly ToolOptions _toolOptions;
	private readonly IValidator<ToolOptions> _toolOptionsValidator;

	public SettingsRunner(SettingsOptions cliOptions, ToolOptions toolOptions, IFileSystem fileSystem, IValidator<ToolOptions> toolOptionsValidator, IConsoleWriter consoleWriter)
	{
		_cliOptions = cliOptions;
		_fileSystem = fileSystem;
		_toolOptionsValidator = toolOptionsValidator;
		_consoleWriter = consoleWriter;
		_toolOptions = toolOptions;
	}

	public async Task<ExitCode> Execute()
	{
		if (_cliOptions.Key != null && _cliOptions.Value != null)
		{
			if (_cliOptions.Key == nameof(ToolOptions.LogLevel))
			{
				if (_toolOptions.LogLevel == null)
					throw new PhotoCliException("LogLevel dictionary should be already initialized or at least as with default values");

				var valuesSplitByEqualSign = _cliOptions.Value.Split("=").Select(s => s.Trim()).ToArray();
				if (valuesSplitByEqualSign.Length != 2)
				{
					_consoleWriter.WriteError("LogLevel setting requires a value in the format of Namespace=LogLevel, e.g. Default=Information , System.Net.Http.HttpClient=Error");
					return ExitCode.InvalidSettingsLogLevelChange;
				}
				// The keys of the settings file are read without regard to their case: a second one that differs only in that makes the file unreadable.
				var namespaceValue = _toolOptions.LogLevel.Keys.FirstOrDefault(key => key.Equals(valuesSplitByEqualSign[0], StringComparison.OrdinalIgnoreCase)) ?? valuesSplitByEqualSign[0];
				var logLevelRaw = valuesSplitByEqualSign[1];

				var savedLogLevel = ToolOptions.Default();
				savedLogLevel.LogLevel = new Dictionary<string, string> { [namespaceValue] = logLevelRaw };
				if (!Validate(savedLogLevel, _cliOptions.Key))
					return ExitCode.InvalidSettingsValue;
				_toolOptions.LogLevel[namespaceValue] = logLevelRaw;
			}
			else
			{
				var property = GetPropertyByKey();
				if (property == null)
					return ExitCode.PropertyNotFound;
				if (property.PropertyType == typeof(string[]))
				{
					var values = _cliOptions.Value.Split(",").Select(s => s.Trim()).ToArray();
					property.SetValue(_toolOptions, values);
				}
				else if (property.PropertyType.BaseType == typeof(ValueType) || property.PropertyType == typeof(string))
				{
					if (!TryConvertValue(_cliOptions.Value, property, out var propertyValue))
						return ExitCode.InvalidSettingsValue;
					property.SetValue(_toolOptions, propertyValue);
				}
				else
				{
					throw new PhotoCliException("Not defined setting type to set");
				}

				if (!Validate(_toolOptions, _cliOptions.Key))
					return ExitCode.InvalidSettingsValue;
			}

			var settingsFilePath = await PersistToSettingsFile(_toolOptions);
			_consoleWriter.WriteSuccess($"Settings have been saved to {settingsFilePath}");
		}
		else if (_cliOptions.Key != null)
		{
			var property = GetPropertyByKey();
			if (property == null)
				return ExitCode.PropertyNotFound;
			if (property.PropertyType.BaseType == typeof(Array))
				ConsoleWriteArrayProperty(property);
			else if (property.PropertyType == typeof(Dictionary<string, string>))
				ConsoleWriteStringDictionary(property, false);
			else
				ConsoleWriteBasicProperty(property);
		}
		else if (_cliOptions.Reset)
		{
			// Without a user settings file the shipped defaults apply again. Without a user folder the shipped file is the user settings file: never delete it.
			var userSettingsFilePath = AppSettingsLocation.UserSettingsFilePath;
			if (userSettingsFilePath == AppSettingsLocation.DefaultSettingsFilePath)
				await PersistToSettingsFile(ToolOptions.Default());
			else if (_fileSystem.File.Exists(userSettingsFilePath))
				_fileSystem.File.Delete(userSettingsFilePath);
			_consoleWriter.WriteSuccess("Settings have been reset");
		}
		else
		{
			foreach (var property in typeof(ToolOptions).GetProperties())
			{
				if (property.PropertyType.BaseType == typeof(Array))
					ConsoleWriteArrayProperty(property);
				else if (property.PropertyType == typeof(Dictionary<string, string>))
					ConsoleWriteStringDictionary(property, true);
				else
					ConsoleWriteBasicProperty(property);
			}
		}

		return ExitCode.Success;
	}

	private bool TryConvertValue(string value, PropertyInfo property, out object? propertyValue)
	{
		try
		{
			propertyValue = Convert.ChangeType(value, property.PropertyType);
			return true;
		}
		catch (Exception e) when (e is FormatException or OverflowException or InvalidCastException)
		{
			_consoleWriter.WriteError($"{value} is not a valid value for {property.Name}");
			propertyValue = null;
			return false;
		}
	}

	/// <summary>Only the setting to save (of the log levels, only the one to save): another one that is refused too must not keep this one from being corrected.</summary>
	private bool Validate(ToolOptions options, string key)
	{
		var errorsOfSetting = _toolOptionsValidator.Validate(options).Errors.Where(error => error.PropertyName == key).ToList();
		foreach (var validationResultError in errorsOfSetting)
			_consoleWriter.WriteError(validationResultError.ToString());
		return errorsOfSetting.Count == 0;
	}

	/// <summary>
	/// Saves every setting to the user settings file, which then replaces the shipped defaults (<see cref="AppSettingsLocation.SettingsFilePath"/>).
	/// The folder of the executable isn't written: package managers replace it on every upgrade and the user may not be able to write to it.
	/// </summary>
	private async Task<string> PersistToSettingsFile(ToolOptions options)
	{
		var userSettingsFilePath = AppSettingsLocation.UserSettingsFilePath;
		var userSettingsFolder = _fileSystem.Path.GetDirectoryName(userSettingsFilePath);
		if (userSettingsFolder.IsPresent())
			_fileSystem.Directory.CreateDirectory(userSettingsFolder);

		await using var stream = _fileSystem.FileStream.New(userSettingsFilePath, FileMode.Create);
		await JsonSerializer.SerializeAsync(stream, options, new JsonSerializerOptions { WriteIndented = true });
		return userSettingsFilePath;
	}

	private PropertyInfo? GetPropertyByKey()
	{
		return _cliOptions.Key != null ? typeof(ToolOptions).GetProperty(_cliOptions.Key) : null;
	}

	private void ConsoleWriteBasicProperty(PropertyInfo property)
	{
		ConsoleWriteKeyValue(property.Name, property.GetValue(_toolOptions)?.ToString());
	}

	private void ConsoleWriteArrayProperty(PropertyInfo property)
	{
		var arrayValue = (object[]?)property.GetValue(_toolOptions);
		var values = arrayValue != null ? string.Join(",", arrayValue) : string.Empty;
		ConsoleWriteKeyValue(property.Name, values);
	}

	private void ConsoleWriteStringDictionary(PropertyInfo property, bool outputWithDictionaryName)
	{
		if (property.GetValue(_toolOptions) is not Dictionary<string, string> dictionary)
			throw new PhotoCliException($"{property.Name} is not a string dictionary");
		foreach (var (key, value) in dictionary)
		{
			var keyToOutput = outputWithDictionaryName ? $"{property.Name}.{key}" : key;
			ConsoleWriteKeyValue(keyToOutput, value);
		}
	}

	private void ConsoleWriteKeyValue(string key, string? value)
	{
		_consoleWriter.RawWriteLine($"{key}={value}");
	}
}
