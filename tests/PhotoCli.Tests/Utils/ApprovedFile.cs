namespace PhotoCli.Tests.Utils;

/// <summary>
/// Compares generated text with a checked-in approved file of the ApprovedFiles folder, so a change of a contract (the public API of PhotoCli.Archive, the MCP tool
/// schemas) shows up as a diff in the pull request. To accept a change, run the tests with the environment variable <see cref="UpdateEnvironmentVariable"/> set to 1:
/// the approved files of the source folder are rewritten with the generated text. Review and commit the diff.
/// </summary>
public static class ApprovedFile
{
	public const string UpdateEnvironmentVariable = "PHOTO_CLI_UPDATE_APPROVED_FILES";
	private const string FolderName = "ApprovedFiles";
	private const int MaxListedLines = 40;

	public static void Verify(string fileName, string generated)
	{
		generated = generated.ReplaceLineEndings("\n");
		if (Environment.GetEnvironmentVariable(UpdateEnvironmentVariable) == "1")
		{
			File.WriteAllText(Path.Combine(SourceFolder(), FolderName, fileName), generated);
			return;
		}

		var approvedPath = Path.Combine(AppContext.BaseDirectory, FolderName, fileName);
		var approved = File.Exists(approvedPath) ? File.ReadAllText(approvedPath).ReplaceLineEndings("\n") : string.Empty;
		if (generated == approved)
		{
			return;
		}

		var generatedLines = generated.Split('\n');
		var approvedLines = approved.Split('\n');
		var differences = approvedLines.Except(generatedLines).Select(line => $"- {line}")
			.Concat(generatedLines.Except(approvedLines).Select(line => $"+ {line}"))
			.Take(MaxListedLines);
		Assert.Fail($"{fileName} differs from the generated text (- approved, + generated):\n{string.Join('\n', differences)}\n\n"
			+ $"If the change is intended, run the tests with {UpdateEnvironmentVariable}=1 to rewrite tests/PhotoCli.Tests/{FolderName}/{fileName}, then review and commit it.");
	}

	private static string SourceFolder()
	{
		var folder = new DirectoryInfo(AppContext.BaseDirectory);
		while (folder != null && !File.Exists(Path.Combine(folder.FullName, "PhotoCli.Tests.csproj")))
		{
			folder = folder.Parent;
		}
		return folder?.FullName ?? throw new InvalidOperationException($"No PhotoCli.Tests.csproj in a parent folder of {AppContext.BaseDirectory}");
	}
}
