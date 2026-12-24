namespace PhotoCli.Tests.UnitTests.Services;

public class ProcessLauncherUnitTests
{
	public static TheoryData<string?, string[]> SplitArgumentsData => new()
	{
		{ null, [] },
		{ "", [] },
		{ "   ", [] },
		{ "-a Preview", ["-a", "Preview"] },
		{ "  -a   Preview  ", ["-a", "Preview"] },
		{ "-a \"Visual Studio Code\"", ["-a", "Visual Studio Code"] },
		{ "-a 'Visual Studio Code' -W", ["-a", "Visual Studio Code", "-W"] },
		{ "-c 'echo \"$1\"' sh", ["-c", "echo \"$1\"", "sh"] },
		{ "--flag=\"a b\"", ["--flag=a b"] },
		{ "\"\"", [""] },
	};

	[Theory]
	[MemberData(nameof(SplitArgumentsData))]
	public void SplitArguments_GivenArgumentString_ShouldSplitOnWhitespaceKeepingQuotedWordsTogether(string? arguments, string[] expected)
	{
		ProcessLauncher.SplitArguments(arguments).Should().Equal(expected);
	}

	[Fact]
	public async Task Launch_GivenPathsWithSpaces_ShouldPassEachPathAsOneArgument()
	{
		// The launch itself runs /bin/sh, so these tests run on every platform but Windows (the platform check is replaced, see CreateSut).
		if (OperatingSystem.IsWindows())
			return;

		var sut = CreateSut("/bin/sh", "-c '[ \"$#\" -eq 2 ] && [ \"$1\" = \"/archive/my photos/a b.jpg\" ] && [ \"$2\" = \"/archive/c.jpg\" ]' sh");

		var launch = () => sut.Launch(["/archive/my photos/a b.jpg", "/archive/c.jpg"]);

		await launch.Should().NotThrowAsync();
	}

	[Fact]
	public async Task Launch_GivenCommandExitsWithNonZeroCode_ShouldThrow()
	{
		if (OperatingSystem.IsWindows())
			return;

		var sut = CreateSut("/bin/sh", "-c 'exit 3' sh");

		var launch = () => sut.Launch(["/archive/missing.jpg"]);

		(await launch.Should().ThrowAsync<PhotoCliException>()).WithMessage("*exited with code 3*");
	}

	[Fact]
	public async Task Launch_GivenMissingCommand_ShouldThrowPhotoCliException()
	{
		var sut = CreateSut("/not-existing-folder/not-existing-viewer", "");

		var launch = () => sut.Launch(["/archive/a.jpg"]);

		(await launch.Should().ThrowAsync<PhotoCliException>()).WithMessage("Failed to start preview process `/not-existing-folder/not-existing-viewer` for 1 file(s):*");
	}

	[Fact]
	public async Task Launch_GivenUnsupportedPlatform_ShouldThrowPhotoCliException()
	{
		var sut = CreateSut("/bin/sh", "-c 'exit 0' sh", isSupportedPlatform: false);

		var launch = () => sut.Launch(["/archive/a.jpg"]);

		(await launch.Should().ThrowAsync<PhotoCliException>()).WithMessage("Opening photos in a viewer is only supported on macOS.");
	}

	private static ProcessLauncher CreateSut(string command, string argumentPrefix, bool isSupportedPlatform = true)
	{
		var toolOptions = ToolOptionFakes.Create();
		toolOptions.MacOsCommand = command;
		toolOptions.MacOsArgumentPrefix = argumentPrefix;
		return new ProcessLauncher(toolOptions, NullLogger<ProcessLauncher>.Instance, isSupportedPlatform);
	}
}
