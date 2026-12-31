namespace PhotoCli.Archive.Options;

public interface IActionableReverseGeocodeOptions : IReverseGeocodeOptions
{
	MissingReverseGeocodeAction MissingReverseGeocodeAction { get; }
}
