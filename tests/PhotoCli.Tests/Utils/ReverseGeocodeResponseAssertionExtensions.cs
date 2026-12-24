namespace PhotoCli.Tests.Utils;

/// <summary>
/// Verifies live reverse geocode responses against the contract photo-cli relies on, not against the data of one coordinate at one point in time.
/// Providers keep editing their map data: entries get reordered, and optional fields appear or disappear depending on what is found at a coordinate.
/// So fields the provider returns on every response, and fields photo-cli reads, are required; optional fields only need to be present on any entry of a list,
/// which still proves their JSON mapping works.
/// </summary>
public static class ReverseGeocodeResponseAssertionExtensions
{
	public static void Verify(this BigDataCloudResponse? response)
	{
		if (response == null)
			throw new ArgumentNullException(nameof(response));

		using (new AssertionScope())
		{
			response.Latitude.Should().NotBeNull();
			response.Longitude.Should().NotBeNull();
			response.PlusCode.Should().NotBeNull();
			response.LocalityLanguageRequested.Should().NotBeNull();
			response.Continent.Should().NotBeNull();
			response.ContinentCode.Should().NotBeNull();
			response.CountryName.Should().NotBeNull();
			response.CountryCode.Should().NotBeNull();
			response.PrincipalSubdivision.Should().NotBeNull();
			response.City.Should().NotBeNull();
			response.Locality.Should().NotBeNull();
			response.Postcode.Should().NotBeNull();

			response.LocalityInfo.Should().NotBeNull();

			var administrative = response.LocalityInfo?.Administrative;
			administrative.Should().NotBeNullOrEmpty();
			if (administrative != null)
			{
				// Read by BigDataCloudReverseGeocodeService to build the address, so every entry needs them.
				administrative.Should().AllSatisfy(a =>
				{
					a.AdminLevel.Should().NotBeNull();
					a.Order.Should().NotBeNull();
					(a.Name ?? a.IsoName).Should().NotBeNullOrWhiteSpace();
				});

				// Optional per entry, e.g. only ISO 3166 levels (country, region) have ISO fields.
				administrative.Should().Contain(a => a.Name != null);
				administrative.Should().Contain(a => a.Description != null);
				administrative.Should().Contain(a => a.IsoName != null);
				administrative.Should().Contain(a => a.IsoCode != null);
				administrative.Should().Contain(a => a.WikiDataId != null);
				administrative.Should().Contain(a => a.GeoNameId != null);
			}

			// Not read by photo-cli, only shown by the full response listing; which entries exist (postal code, time zone, continent, ...) and their order changes.
			var informative = response.LocalityInfo?.Informative;
			informative.Should().NotBeNullOrEmpty();
			if (informative != null)
			{
				informative.Should().AllSatisfy(i =>
				{
					i.Name.Should().NotBeNullOrWhiteSpace();
					i.Order.Should().NotBeNull();
				});
				informative.Should().Contain(i => i.Description != null);
			}
		}
	}

	public static void Verify(this OpenStreetMapResponse? response)
	{
		if (response == null)
			throw new ArgumentNullException(nameof(response));

		using (new AssertionScope())
		{
			response.PlaceId.Should().NotBeNull();
			response.Lat.Should().NotBeNull();
			response.Lon.Should().NotBeNull();
			response.DisplayName.Should().NotBeNull();
			response.OsmType.Should().NotBeNull();
			response.Licence.Should().NotBeNull();
			response.OsmId.Should().NotBeNull();
			response.BoundingBox.Should().HaveCount(4, "the bounding box is [min latitude, max latitude, min longitude, max longitude]");
			response.Address.Should().NotBeNull();

			if (response.Address != null)
			{
				response.Address.Country.Should().NotBeNullOrWhiteSpace();
				response.Address.CountryCode.Should().NotBeNullOrWhiteSpace();

				// Which address parts are returned depends on the place OpenStreetMap matches at the coordinate (a military area one day, a parking lot the next),
				// so only require that something below country level was mapped.
				var belowCountryValues = typeof(OpenStreetMapAddress).GetProperties()
					.Where(p => p.Name is not (nameof(OpenStreetMapAddress.Country) or nameof(OpenStreetMapAddress.CountryCode)))
					.Select(p => p.GetValue(response.Address) as string);
				belowCountryValues.Should().Contain(v => !string.IsNullOrWhiteSpace(v), "an address should have at least one part below country level, found: {0}", response.Address);
			}
		}
	}

	public static void Verify(this GoogleMapsResponse? response)
	{
		if (response == null)
			throw new ArgumentNullException(nameof(response));

		using (new AssertionScope())
		{
			response.Status.Should().Be("OK");

			response.Results.Should().NotBeNull().And.NotBeEmpty();

			response.Results?.FirstOrDefault()?.FormattedAddress.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.PlaceId.Should().NotBeNull();

			response.Results?.FirstOrDefault()?.AddressComponents.Should().NotBeNull().And.NotBeEmpty();
			response.Results?.FirstOrDefault()?.AddressComponents?.FirstOrDefault()?.LongName.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.AddressComponents?.FirstOrDefault()?.ShortName.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.AddressComponents?.FirstOrDefault()?.Types.Should().NotBeNull().And.NotBeEmpty();

			response.Results?.FirstOrDefault()?.Geometry.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.LocationType.Should().NotBeNull();

			response.Results?.FirstOrDefault()?.Geometry?.Location.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Location?.Lat.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Location?.Lng.Should().NotBeNull();

			response.Results?.FirstOrDefault()?.Geometry?.Viewport.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Northeast.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Northeast?.Lat.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Northeast?.Lng.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Southwest.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Southwest?.Lat.Should().NotBeNull();
			response.Results?.FirstOrDefault()?.Geometry?.Viewport?.Southwest?.Lng.Should().NotBeNull();

			response.Results?.FirstOrDefault()?.Types.Should().NotBeNull().And.NotBeEmpty();

			response.PlusCode.Should().NotBeNull();
			response.PlusCode?.CompoundCode.Should().NotBeNull();
			response.PlusCode?.GlobalCode.Should().NotBeNull();
		}
	}
}
