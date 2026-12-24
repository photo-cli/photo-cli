# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files and restore
COPY Directory.Build.props Directory.Packages.props ./
COPY src/PhotoCli/PhotoCli.csproj src/PhotoCli/
COPY src/PhotoCli.Archive/PhotoCli.Archive.csproj src/PhotoCli.Archive/
RUN dotnet restore src/PhotoCli/PhotoCli.csproj

# Copy everything and build
COPY . .
RUN dotnet publish src/PhotoCli/PhotoCli.csproj -c Release -o /app/publish
RUN dotnet publish src/PhotoCli/PhotoCli.csproj -c Debug -o /app/debug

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