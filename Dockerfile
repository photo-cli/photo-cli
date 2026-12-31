# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files and restore for the image's own platform (linux-x64 or linux-arm64), so only its native libraries (SkiaSharp, ImageMagick, SQLite) are published
COPY Directory.Build.props Directory.Packages.props ./
COPY src/PhotoCli/PhotoCli.csproj src/PhotoCli/
COPY src/PhotoCli.Archive/PhotoCli.Archive.csproj src/PhotoCli.Archive/
RUN dotnet restore src/PhotoCli/PhotoCli.csproj --use-current-runtime

# Copy everything and build. VERSION is the release version (a build argument of the release workflows); without it the assemblies report the SDK default.
COPY . .
ARG VERSION
RUN dotnet publish src/PhotoCli/PhotoCli.csproj -c Release -o /app/publish --use-current-runtime --self-contained false ${VERSION:+/p:Version=$VERSION}
RUN dotnet publish src/PhotoCli/PhotoCli.csproj -c Debug -o /app/debug --use-current-runtime --self-contained false ${VERSION:+/p:Version=$VERSION}

# Runtime stage
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
WORKDIR /app

# Copy published app
COPY --from=build /app/publish .

# Create directories for mounting photos
RUN mkdir -p /photos/input /photos/output

ENTRYPOINT ["dotnet", "PhotoCli.dll"]

# Debug stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS debug
WORKDIR /app

# Install vsdbg (Visual Studio debugger)
RUN apt-get update && apt-get install -y wget unzip \
    && wget https://aka.ms/getvsdbgsh -O /tmp/getvsdbg.sh \
    && chmod +x /tmp/getvsdbg.sh \
    && /tmp/getvsdbg.sh -v latest -l /vsdbg \
    && rm /tmp/getvsdbg.sh \
    && apt-get clean \
    && rm -rf /var/lib/apt/lists/*

# Copy debug build
COPY --from=build /app/debug .

# Create directories for mounting photos
RUN mkdir -p /photos/input /photos/output

# Expose debugger port
EXPOSE 5000

# Keep container running for debugger attachment (don't start the app)
ENTRYPOINT ["tail", "-f", "/dev/null"]