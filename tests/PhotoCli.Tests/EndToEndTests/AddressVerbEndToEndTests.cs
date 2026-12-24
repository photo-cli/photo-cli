namespace PhotoCli.Tests.EndToEndTests;

public class AddressVerbEndToEndTests : BaseEndToEndTests
{
	public static TheoryData<string[]> FullResponse = new()
	{
		CommandLineArgumentsFakes.AddressBuildCommandLineOptions(TestImagesPathHelper.HasGpsCoordinate.FilePath, AddressListType.FullResponse, ReverseGeocodeProvider.BigDataCloud, BigDataCloudAdminLevelsFakes.Valid())
	};

	[Trait(TestCategories.Category, TestCategories.LiveApi)]
	[Theory]
	[MemberData(nameof(FullResponse))]
	public async Task Full_Response_Should_Be_Valid_BigDataCloud_Response(string[] args)
	{
		var actualOutput = await RunMainRaw(args);
		var bigDataCloudResponse = JsonSerializer.Deserialize<BigDataCloudResponse>(actualOutput);
		bigDataCloudResponse.Verify();
	}


	public static TheoryData<string[]> SelectedProperties = new()
	{
		CommandLineArgumentsFakes.AddressBuildCommandLineOptions(TestImagesPathHelper.HasGpsCoordinate.FilePath, AddressListType.SelectedProperties, ReverseGeocodeProvider.BigDataCloud, new List<int> { 2, 4, 6, 8 })
	};

	[Trait(TestCategories.Category, TestCategories.LiveApi)]
	[Theory]
	[MemberData(nameof(SelectedProperties))]
	public async Task Listing_Selected_Properties_Each_Line_Should_Be_Valid_Word(string[] args)
	{
		var actualOutput = await RunMainRaw(args);
		// Address names can contain any character (e.g. "Madrid, Comunidad de", "L'Aquila"), so only check that each line is a non-empty bare value, not a "key: value" pair.
		OutputEachLineShouldMatchWithRegex(actualOutput, @"^(?!AdminLevel\d+: ).+$");
	}

	public static TheoryData<string[]> AllProperties = new()
	{
		CommandLineArgumentsFakes.AddressBuildCommandLineOptions(TestImagesPathHelper.HasGpsCoordinate.FilePath, AddressListType.AllAvailableProperties, ReverseGeocodeProvider.BigDataCloud, new List<int> { 2, 4, 6, 8 })
	};

	[Trait(TestCategories.Category, TestCategories.LiveApi)]
	[Theory]
	[MemberData(nameof(AllProperties))]
	public async Task Listing_All_Properties_Each_Line_Should_Match_With_AdminLevel_And_Its_Value(string[] args)
	{
		var actualOutput = await RunMainRaw(args);
		// Admin levels can have two digits (e.g. 10) and address names can contain any character, see Listing_Selected_Properties_Each_Line_Should_Be_Valid_Word.
		OutputEachLineShouldMatchWithRegex(actualOutput, @"^AdminLevel\d+: .+$");
	}

	private static void OutputEachLineShouldMatchWithRegex(string actualOutput, string regex)
	{
		var lines = actualOutput.Split(Environment.NewLine);
		using (new AssertionScope())
		{
			foreach (var line in lines)
				line.Should().MatchRegex(regex);
		}
	}


	public static TheoryData<string[], string> NotExistingImage = new()
	{
		{
			// A placeholder key, so the test doesn't need a real one: the missing file stops the run before any request is sent.
			CommandLineArgumentsFakes.AddressBuildCommandLineOptions("file-doesnt-exits.jpg", AddressListType.AllAvailableProperties, ReverseGeocodeProvider.BigDataCloud, BigDataCloudAdminLevelsFakes.Valid(),
				"placeholder-key"),
			"Process failed with a error code 26 (InputFileNotExists)"
		}
	};

	[Theory]
	[MemberData(nameof(NotExistingImage))]
	public async Task NotExistingImage_Should_Exit_With_InputFileNotExists_And_Output_Should_Match_With_Expected(string[] args, string expectedOutput)
	{
		var actualOutput = await RunMainRaw(args, ExitCode.InputFileNotExists);
		StringsShouldMatchDiscardingLineEndings(actualOutput, expectedOutput);
	}
}
