# 0.5.0 (unreleased)
- `archive`, `copy`, `info` and `address` no longer stop with "Sequence contains more than one element" on a photo that holds its EXIF or GPS data twice (written by some editing apps and phones): the first block that has the taken date or the coordinate is read
- `archive` copies the companion file (`mov`) of a photo that is in the archive already, instead of failing with the exit code `FileVerifyErrors`: the video of a photo archived without it, or one that an interrupted run didn't copy
- `archive` copies a photo whose file is missing in the archive folder again without adding a second record of it, which listed the photo twice
- `archive` adds the photos that an interrupted run copied into the archive folder without saving them to the database
- `archive --dry-run` no longer deletes the source photos with `--delete-on-source`, no longer changes or creates albums, and works with `--album-type Individual`
- `copy` ends with the new exit code 29 (`FileCopyErrors`) when some photos couldn't be copied, instead of reporting success; the other photos and the report are still written
- `copy --group-by AddressHierarchy` requires a reverse geocode provider like `AddressFlat`, instead of copying every photo into the output folder itself
- `LocationIq` and `OpenStreetMapFoundation` no longer share cached addresses, responses without an address are no longer cached, and `archive` no longer fails on a coordinate that is cached more than once (for example in two languages)
- photos without write permission (a locked memory card, a read-only mount) can be read
- `hif` photos are found without a `SupportedExtensions` setting too (the built-in default lacked the extension the shipped settings file has)
- the shipped settings file names the separator between the taken date and the hash of an archived file `ArchivePhotoTakenDateHashSeparator`, the name the setting is read by; it was misspelled there and ignored (the default `-` applied either way)
- `help archive`, `archive --help` and the `photocli` agent skill no longer offer `--album-type NoAlbumLinking`, which the verb refuses: leave the option out to archive without an album
- the archive step lives in the archive library (`IArchivePipeline`, registered by `AddArchiveWriteServices`), so applications that reference the library add photos to an archive exactly like the `archive` verb; its classes moved from the `PhotoCli.*` to the `PhotoCli.Archive.*` namespaces, and a `LogLevel` setting written for the old name of a service (`PhotoCli.Services.Implementations.ReverseGeocodes`) still applies
- applications that reference the archive library name folders and files by the Gregorian taken date and send coordinates with a decimal point whatever the language of the computer is, like the `archive` verb always did
- applications that reference the archive library can change the `LogLevel` of a `ToolOptions` without changing the defaults of the next one
- settings are saved to `~/.config/photo-cli/appsettings.json` (`%APPDATA%\photo-cli` on Windows, or `PHOTO_CLI_SETTINGS_FILE`) instead of the installation folder, so they survive upgrades and work on read-only installs; settings saved by earlier versions inside a Homebrew or dotnet tool installation don't carry over, save them again
- `settings --reset` works with an invalid settings file too, as the message about invalid settings says: it stopped with the same error (exit code 2). A settings file that isn't valid JSON, or has a text for a number, ends every other verb with exit code 2 and one line that says what to correct, instead of a crash
- `settings --key ... --value ...` corrects a refused value in the settings file, instead of stopping because of it (exit code 2)
- `settings` refuses a value of the wrong type (`InvalidSettingsValue`, exit code 41) instead of ending with an unexpected error, a `ConnectionLimit` of 0, which made every later command except `mcp` crash, and a `CoordinatePrecision` over 15
- MCP `view_*` tools return photos as inline images in the chat (Claude Desktop / claude.ai), downscaled and JPEG-encoded server-side; `open_*` tools still open full-resolution originals in macOS Preview
- MCP `view_*` tools render HEIC/HEIF photos (through ImageMagick), apply the EXIF orientation and strip location and camera metadata from the inline copies; the dotnet tool bundles ImageMagick for Apple silicon macOS, Linux x64/arm64 and Windows x64 only, standalone executables and Docker images for their own platform
- MCP `view_*` tools render JPEG, PNG, WebP, GIF and BMP photos with SkiaSharp (MIT license) instead of SixLabors.ImageSharp 3.1.12, which has known high severity vulnerabilities and whose fixed versions need a license key to build; photos with a color profile (Display P3, Adobe RGB) are converted to sRGB; the dotnet tool bundles SkiaSharp for macOS, Linux x64/arm64 (glibc and musl) and Windows x64/arm64, on 32-bit systems the view tools report photos as unsupported
- `mcp` server opens the archive database read-only and checks it before starting: a missing database (exit code 60) or one this version can't read (new exit code 63, `ArchiveDatabaseIncompatible`) stops it with a message on standard error instead of creating an empty database; it uses your settings (`MacOsCommand`, `MacOsArgumentPrefix`) and environment variables
- MCP tools reject invalid dates, coordinates and radiuses instead of widening the query, cap their results (500 for search, nearby and list tools, 200 photos to open at once), don't render photos over 200 megapixels, and `open_*` tools report a failure or an unsupported platform instead of success; `get_statistics` groups addresses and `find_near_location` filters by a bounding box in SQL instead of loading every photo
- date range queries (`list` verb, MCP date range tools, `search_photos`) accept the end date 9999-12-31 instead of failing, and an end date with a time of day ends at that time instead of reaching into the next day; `search_photos` matches `%` and `_` in the location text literally
- MCP list, view and open tools read only the photos they return (one more, to tell that more matched) from the archive database, in date order, instead of loading every matching photo; their note says "More than 500 photos matched" instead of the exact count, and the `mcp` server doesn't track the entities it reads
- `archive --auto-reverse-geocode-album` no longer creates two albums with the same name: an address level gets no album of its own when every archived photo with its name has the name on a level above too (a single level address is also its formatted address, a city-state is its own region, a city lies in the state named after it), as the album of the level above holds its photos; another place named like an existing album (Georgia the country and the US state, New York the state and a village in England, or a user defined album) gets its own album with the first free number, `Georgia (2)`; an address album holds every photo with its name on its level (Springfield in Illinois and in Missouri), and the albums depend on the archived photos only, not on how they were split into archive runs; album lookups by name no longer fail on archives that already have such duplicates, they read the user defined album, then the oldest
- the photos of an album (`list` verb, MCP album tools) are listed once each, in date order, even when the album's photo ids and date range both match a photo; deleted photos and albums are left out of album lookups
- MCP date arguments with a `Z` or an offset (`2023-12-31T00:00:00Z`) keep the written date and time instead of being converted to the server's time zone, as photo taken dates have no offset
- MCP `get_statistics` answers a `null` groupBy with the list of valid values instead of an error
- `mcp` server reports a damaged or truncated archive database (exit code 63) and a database another program keeps locked (new exit code 64, `ArchiveDatabaseLocked`) in one line instead of crashing, and opens an archive database on a network share that SQLite can't lock immutable, as it does in a read-only folder; `ArchiveSchema.Check` returns the new `Unreadable` status for a damaged database, and still throws the SQLite errors that may pass on a retry, such as a database locked by a writer (SQLITE_BUSY)
- MCP tools split into read-only query tools and the `open_*` tools that start the local viewer, photo paths are resolved inside the archive folder only
- MCP `view_*` and `open_*` tools find the photos of an archive created on Windows (paths stored with backslashes) when they run on macOS or Linux, the `list` verb prints their paths with the separators of the platform, and `get_photo` and `view_photo` find a photo whether its path is written with slashes or backslashes
- albums with more than 32766 photo ids can be listed and viewed (`list` verb, MCP album tools) instead of failing with "too many SQL variables"
- invalid `list` options end with the new exit code 18 (`ListOptionsValidationFailed`) instead of 14
- photos with spaces in their paths open in the viewer, and a viewer that fails is reported
- `photo-cli --version` ends with exit code 0 instead of 1, and in the container image it reports the released version instead of 1.0.0; `photo-cli help` names the `archive` and `list` verbs too
- help texts of `archive`, `address`, `copy`, `info`, `list` and `mcp` corrected: which options are required, what `--dry-run` writes and `--delete-on-source` deletes, which photos a `DateRange` album takes, and examples whose description didn't match their command
- the free tier warning of LocationIq shows the rate limit
- `list` verb prints each photo path on one line, whatever its length: with `--raw` (or on Linux) long paths were broken at the console width, 80 columns when the output goes to a file or a pipe; it no longer shows a progress spinner, which wrote a `-` line into redirected output
- `find_near_location` no longer fails when a photo lies exactly on the opposite side of the globe from the searched location
- upgrade to MCP C# SDK 2.4 (MCP protocol revision 2026-07-28, still compatible with older clients)
- `skill` verb writes a `photocli` agent skill into `.claude/skills/photocli` of the current folder (or `~/.claude` with `--global`), so AI agents can guide you through options, verify the command with you, run it and summarize the statistics

# 0.4.1 (2026-09-06)
- custom database path option on archive, list and mcp verbs to point directly at a SQLite database file instead of the default location inside the archive folder
- archive folder path and database path can be saved as settings, so list and mcp verbs work without passing them each time

# 0.4.0 (2026-04-13)
- archive verb now supports named & address album metadata linking to photos
- MCP server support for the archive folder to ask your language model about your photos
- introducing list verb to view/output photos on archived folders base on metadata
- refactored console output to be more interactive with colors and table support
- introducing container (docker,podman) support
- reverse geocode caching persists between each archive runs
- customizable logging infrastructure
- upgrade to .NET 10

# 0.3.1 - 0.3.3
- Homebrew & standalone executable builds by release automation.

# 0.3.0 (2024-07-27)

- Companion file support
- Resilience in reserve geocoding requests
- Upgraded to .NET 8
- Configurable supported photos

# 0.2.1 (2024-03-06)

- Fixing unable to set non-string setting values [@RecepCil](https://github.com/RecepCil)

# 0.2.0 (2024-02-21)

- Archive verb & small fixes & test improvements
- Cache reverse geocode results by [@RecepCil](https://github.com/RecepCil)
- Verifying address responses with regex

# 0.1.0 (2023-06-13)

- HEIC & JPEG file support [@RecepCil](https://github.com/RecepCil)
- Verify file hash
- Invalid photo format prevention, error handling

# 0.0.1 (2023-02-13)

- Getting address without giving reverse geocoding specific properties
- Reverse geocode provider MapQuest removed, service deprecated

# 0.0.0 (2022-08-01)

- First public release.
`copy`, `info`, `address` and `settings` verbs developed
  with this essential options;

- FolderProcessType: Single, SubFoldersPreserveFolderHierarchy,FlattenAllSubFolders

- NamingStyle: Numeric, Day, DateTimeWithMinutes, DateTimeWithSeconds, Address, DayAddress, DateTimeWithMinutesAddress, DateTimeWithSecondsAddress, AddressDay, AddressDateTimeWithMinutes, AddressDateTimeWithSeconds

- FolderAppendType: FirstYearMonthDay, FirstYearMonth, FirstYear, DayRange, MatchingMinimumAddress

- GroupByFolderType: YearMonthDay, YearMonth, Year, AddressFlat, AddressHierarchy

- ReverseGeocodeProvider: BigDataCloud, OpenStreetMapFoundation, GoogleMaps, MapQuest, LocationIq
