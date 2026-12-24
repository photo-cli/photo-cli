using Spectre.Console.Testing;

namespace PhotoCli.Tests.UnitTests.Services;

public class AnsiConsoleExtendedUnitTests
{
	private const int ConsoleWidth = 80;

	[Theory]
	[InlineData("short.jpg")]
	[InlineData("photo-archive/2008/07/31/2008.07.31_10.50.00-2665326e7f3c88201cf6de78e7abb3c05ee68e11.jpg")]
	[InlineData("photo archive/with spaces/2008/07/31/2008.07.31_10.50.00-2665326e7f3c88201cf6de78e7abb3c05ee68e11.jpg")]
	[InlineData("photo-archive/[red]not markup[/]/2008/07/31/2008.07.31_10.50.00-2665326e7f3c88201cf6de78e7abb3c05ee68e11.jpg")]
	public void RawWriteLine_GivenTextOfAnyLength_ShouldWriteItUnchangedOnOneLine(string value)
	{
		var testConsole = new TestConsole { Profile = { Width = ConsoleWidth } };
		var sut = new AnsiConsoleExtended(testConsole);

		sut.RawWriteLine(value);
		sut.RawWriteLine("next");

		testConsole.Output.Should().Be($"{value}\nnext\n");
	}
}
