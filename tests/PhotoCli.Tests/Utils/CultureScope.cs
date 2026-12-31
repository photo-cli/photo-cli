namespace PhotoCli.Tests.Utils;

/// <summary>Runs the code of a using block with another culture, as on a computer with that language and region.</summary>
public sealed class CultureScope : IDisposable
{
	private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;

	public CultureScope(string cultureName)
	{
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
	}

	public void Dispose()
	{
		CultureInfo.CurrentCulture = _previousCulture;
	}
}
