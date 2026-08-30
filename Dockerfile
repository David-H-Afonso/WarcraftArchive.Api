# Build stage
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj and restore dependencies
COPY WarcraftArchive.Api.csproj .
RUN dotnet restore WarcraftArchive.Api.csproj

# Copy everything else and build
COPY . .
RUN dotnet publish WarcraftArchive.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

# Install curl for healthcheck
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

# Create directories for data persistence
RUN mkdir -p /data /data/keys/battlenet /data/storage /data/backups

# Copy published app
COPY --from=build /app/publish .

# Environment variables for configuration
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_ALLOWEDHOSTS=*
ENV DatabaseSettings__DatabasePath=/data/warcraftarchive.db
ENV BattleNet__DataProtectionKeyPath=/data/keys/battlenet
ENV MediaStorage__RootPath=/data/storage

# Configure volume for data persistence
VOLUME ["/data"]

# Expose port
EXPOSE 8080

# Health check
HEALTHCHECK --interval=30s --timeout=3s --start-period=15s --retries=3 \
  CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "WarcraftArchive.Api.dll"]
