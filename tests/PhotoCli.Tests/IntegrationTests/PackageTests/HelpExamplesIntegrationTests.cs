using CommandLine;
using FluentValidation;
using FluentValidation.Results;
using Spectre.Console.Testing;

namespace PhotoCli.Tests.IntegrationTests.PackageTests;

/// <summary>A command shown by <c>photo-cli help (verb)</c> is copied and run: the parser and the validators must accept every one of them.</summary>
public partial class HelpExamplesIntegrationTests
{
	public static readonly TheoryData<string> Verbs =
	[
		OptionNames.CopyVerb, OptionNames.InfoVerb, OptionNames.AddressVerb, OptionNames.ArchiveVerb, OptionNames.ListVerb, OptionNames.SettingsVerb, OptionNames.SkillVerb,
	];

	[Theory]
	[MemberData(nameof(Verbs))]
	public void EveryExample_ShouldBeAcceptedByTheParserAndTheValidator(string verb)
	{
		var console = new TestConsole { Profile = { Width = 10_000 } };
		HelpTextBuilder.ExampleUsages(verb, console);
		var examples = console.Lines.Where(line => line.StartsWith($"{OptionNames.ApplicationAlias} ", StringComparison.Ordinal)).ToList();

		examples.Should().NotBeEmpty();
		using (new AssertionScope())
		{
			foreach (var example in examples)
			{
				var arguments = Argument().Matches(example).Select(match => match.Value.Trim('"')).Skip(1).ToArray();
				arguments.First().Should().Be(verb, example);
				Errors(arguments).Should().BeEmpty(example);
			}
		}
	}

	/// <summary>What the shell passes for a word, or for several words in quotes.</summary>
	[GeneratedRegex("\"[^\"]*\"|\\S+")]
	private static partial Regex Argument();

	private static IEnumerable<string> Errors(string[] arguments)
	{
		var parserResult = Parser.Default.ParseArguments<CopyOptions, InfoOptions, ArchiveOptions, AddressOptions, SettingsOptions, ListOptions, SkillOptions>(arguments);
		return parserResult.MapResult(
			(CopyOptions options) => ErrorsOf(new CopyOptionsValidator(), options),
			(InfoOptions options) => ErrorsOf(new InfoOptionsValidator(), options),
			(ArchiveOptions options) => ErrorsOf(new ArchiveOptionsValidator(), options),
			(AddressOptions options) => ErrorsOf(new AddressOptionsValidator(), options),
			(SettingsOptions options) => ErrorsOf(new SettingsOptionsValidator(), options),
			(ListOptions options) => ErrorsOf(new ListOptionsValidator(), options),
			(SkillOptions options) => ErrorsOf(new SkillOptionsValidator(), options),
			errors => errors.Select(error => error.ToString()!));
	}

	private static IEnumerable<string> ErrorsOf<TOptions>(IValidator<TOptions> validator, TOptions options) => validator.Validate(options).Errors.Select((ValidationFailure error) => error.ErrorMessage);
}
