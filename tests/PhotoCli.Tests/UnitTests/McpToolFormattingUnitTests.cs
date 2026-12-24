using PhotoCli.Archive.McpTools;

namespace PhotoCli.Tests.UnitTests;

public class McpToolFormattingUnitTests
{
	#region TryParseDate

	// Photo taken dates are the camera's clock time without an offset: a date argument must keep the written clock time whatever the server's time zone is.
	[Theory]
	[InlineData("2023-12-31T00:00:00Z")]
	[InlineData("2023-12-31T00:00:00+05:00")]
	[InlineData("2023-12-31T00:00:00-08:00")]
	[InlineData("2023-12-31T00:00:00+14:00")]
	[InlineData("2023-12-31T00:00:00-11:00")]
	[InlineData("2023-12-31")]
	public void TryParseDate_GivenValueWithOrWithoutOffset_ShouldKeepTheWrittenClockTime(string value)
	{
		McpToolFormatting.TryParseDate(value, "endDate", out var date, out var error).Should().BeTrue();

		error.Should().BeNull();
		date.Should().Be(new DateTime(2023, 12, 31));
		date!.Value.Kind.Should().NotBe(DateTimeKind.Local);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void TryParseDate_GivenNoValue_ShouldBeNoFilter(string? value)
	{
		McpToolFormatting.TryParseDate(value, "startDate", out var date, out var error).Should().BeTrue();

		date.Should().BeNull();
		error.Should().BeNull();
	}

	[Fact]
	public void TryParseDateRange_GivenInvalidStart_ShouldReportStartAndLeaveEndNull()
	{
		McpToolFormatting.TryParseDateRange("someday", "2023-12-31", out var start, out var end, out var error).Should().BeFalse();

		error.Should().Be("Invalid startDate 'someday': use an ISO 8601 date, e.g. 2023-01-31.");
		start.Should().BeNull();
		end.Should().BeNull();
	}

	#endregion

	#region TooManyPhotosToOpen

	[Fact]
	public void TooManyPhotosToOpen_GivenTheCap_ShouldAllowOpeningThem()
	{
		McpToolFormatting.TooManyPhotosToOpen(200).Should().BeNull();
	}

	[Fact]
	public void TooManyPhotosToOpen_GivenThePhotosReadOverTheCap_ShouldExplain()
	{
		McpToolFormatting.TooManyPhotosToOpen(McpToolFormatting.OpenedPhotosToRead)
			.Should().Be("More than 200 photos matched, open_* opens at most 200 at once. Narrow the query (a shorter date range, an album).");
	}

	#endregion
}
