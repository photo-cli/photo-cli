using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PhotoCli.Archive.Services.Implementations;

public class ProcessLauncher : IProcessLauncher
{
	private readonly ToolOptions _toolOptions;
	private readonly ILogger<ProcessLauncher> _logger;

	public ProcessLauncher(ToolOptions toolOptions, ILogger<ProcessLauncher> logger)
	{
		_toolOptions = toolOptions;
		_logger = logger;
	}

	public async Task Launch(IEnumerable<string> filePaths)
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
		{
			_logger.LogWarning("Process launch is only supported on macOS");
			return;
		}

		var filePathsList = filePaths.ToList();
		if (!filePathsList.Any())
		{
			_logger.LogWarning("No file paths provided for preview");
			return;
		}

		var processStartInfo = new ProcessStartInfo { FileName = _toolOptions.MacOsCommand };
		// ArgumentList passes each entry as one argv element, so paths with spaces or quotes stay intact.
		foreach (var prefixArgument in SplitArguments(_toolOptions.MacOsArgumentPrefix))
			processStartInfo.ArgumentList.Add(prefixArgument);
		foreach (var filePath in filePathsList)
			processStartInfo.ArgumentList.Add(filePath);

		var process = Process.Start(processStartInfo);
		if (process == null)
			throw new PhotoCliException("Failed to start preview process");

		await process.WaitForExitAsync();
		if (process.ExitCode != 0)
			throw new PhotoCliException($"Preview process `{_toolOptions.MacOsCommand}` exited with code {process.ExitCode} while opening {filePathsList.Count} file(s)");
	}

	/// <summary>
	/// Splits a configured argument string on whitespace; single or double quotes group words, e.g. <c>-a "Visual Studio Code"</c>.
	/// </summary>
	internal static List<string> SplitArguments(string? arguments)
	{
		var result = new List<string>();
		if (string.IsNullOrWhiteSpace(arguments))
			return result;

		var current = new StringBuilder();
		var hasToken = false;
		char? quote = null;
		foreach (var c in arguments)
		{
			if (quote.HasValue)
			{
				if (c == quote.Value)
					quote = null;
				else
					current.Append(c);
			}
			else if (c is '"' or '\'')
			{
				quote = c;
				hasToken = true;
			}
			else if (char.IsWhiteSpace(c))
			{
				if (hasToken)
				{
					result.Add(current.ToString());
					current.Clear();
					hasToken = false;
				}
			}
			else
			{
				current.Append(c);
				hasToken = true;
			}
		}

		if (hasToken)
			result.Add(current.ToString());
		return result;
	}
}
