using Spectre.Console;
using Spectre.Console.Rendering;

namespace PhotoCli.Utils.Extensions;

public class AnsiConsoleExtended
{
	private readonly IAnsiConsole _console;

	public AnsiConsoleExtended(IAnsiConsole console)
	{
		_console = console;
	}

	public void WriteLineWithTime(string value)
	{
		WriteLineWithTime(value, Color.Default.ToMarkup());
	}

	public void WriteLineWithTime(string value, Color color)
	{
		WriteLineWithTime(value, color.ToMarkup());
	}

	public void WriteLineWithTime(string value, string spectreFormat)
	{
		var withTime = $"[[{DateTime.Now:HH:mm:ss}]] {value}";
		WriteLine(withTime, spectreFormat);
	}

	public void WriteLine(string value)
	{
		WriteLine(value, Color.Default.ToMarkup());
	}

	public void WriteLine(string value, Color color)
	{
		WriteLine(value, color.ToMarkup());
	}

	public void WriteLine(string value, string spectreFormat)
	{
		_console.Write(new Markup($"[{spectreFormat}]{value}[/]\n").Overflow(Overflow.Crop));
	}

	public string OutputTextByFormat(string text, Color color)
	{
		return OutputTextByFormat(text, color.ToMarkup());
	}

	public string OutputTextByFormat(string text, string format)
	{
		return $"[{format}]{text}[/]";
	}

	public string OutputBetweenNewLines(string text)
	{
		return $"\n{text}\n";
	}

	public string EscapeMarkup(string text)
	{
		return text.Replace("[", "[[").Replace("]", "]]");
	}

	public void EmptyLine()
	{
		_console.WriteLine("");
	}

	public void WriteTable(Table table)
	{
		_console.Write(table);
	}

	/// <summary>
	/// Writes the value as it is on one line, for output that is read by scripts. The WriteLine of Spectre.Console would break it at the console width,
	/// which is 80 columns when the output goes to a file or a pipe.
	/// </summary>
	public void RawWriteLine(string value)
	{
		_console.Write(new UnwrappedLine(value));
	}

	/// <summary>
	/// A line without the text layout of Spectre.Console. It is still written through the console, so it doesn't mix with a progress status shown at the same time.
	/// </summary>
	private sealed class UnwrappedLine(string value) : Renderable
	{
		protected override IEnumerable<Segment> Render(RenderOptions options, int maxWidth)
		{
			return [new Segment(value), Segment.LineBreak];
		}
	}
}
