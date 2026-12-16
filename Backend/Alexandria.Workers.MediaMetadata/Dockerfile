# ===== BASE IMAGE =====
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-resolute-amd64@sha256:97e7d1dcc4e9456f8a4ddeef712886b459bb644a4cd05adae5959554270dce05 AS base
WORKDIR /app

# curl runs the container health check
RUN apt-get update && apt-get install -y --no-install-recommends \
    curl \
    && rm -rf /var/lib/apt/lists/*

# ===== BUILD IMAGE =====
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-resolute-amd64@sha256:c5d1621c865249ebc56f96d26d0ce97755891edb8f243a944dac722d57802519 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Copy all transitive csproj dependencies for layer caching
COPY ["Alexandria.Workers.MediaMetadata/Alexandria.Workers.MediaMetadata.csproj", "Alexandria.Workers.MediaMetadata/"]
COPY ["Alexandria.Infrastructure/Alexandria.Infrastructure.csproj", "Alexandria.Infrastructure/"]
COPY ["Alexandria.Services.Monitoring/Alexandria.Services.Monitoring.csproj", "Alexandria.Services.Monitoring/"]
COPY ["Alexandria.Common/Alexandria.Common.csproj", "Alexandria.Common/"]
COPY ["Alexandria.Data/Alexandria.Data.csproj", "Alexandria.Data/"]
COPY ["Alexandria.Data.Models/Alexandria.Data.Models.csproj", "Alexandria.Data.Models/"]
COPY ["Alexandria.Repositories/Alexandria.Repositories.csproj", "Alexandria.Repositories/"]
COPY ["Alexandria.Services.Preview/Alexandria.Services.Preview.csproj", "Alexandria.Services.Preview/"]
COPY ["Alexandria.Services.Storage/Alexandria.Services.Storage.csproj", "Alexandria.Services.Storage/"]
COPY ["Alexandria.Services.Streaming/Alexandria.Services.Streaming.csproj", "Alexandria.Services.Streaming/"]
COPY ["Alexandria.Services.User/Alexandria.Services.User.csproj", "Alexandria.Services.User/"]
COPY ["Alexandria.Dto/Alexandria.Dto.csproj", "Alexandria.Dto/"]

COPY ["Directory.Packages.props", "."]
COPY ["Directory.Build.props", "."]
COPY ["nuget.config", "."]

RUN dotnet restore "Alexandria.Workers.MediaMetadata/Alexandria.Workers.MediaMetadata.csproj"

COPY . .

WORKDIR "/src/Alexandria.Workers.MediaMetadata"
RUN dotnet publish "./Alexandria.Workers.MediaMetadata.csproj" -c $BUILD_CONFIGURATION -o /app/publish --no-restore /p:UseAppHost=false

# ===== FINAL RUNTIME =====
FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .

RUN groupadd --gid 1001 appgroup && useradd --uid 1001 --gid appgroup --no-create-home appuser
RUN mkdir -p /tmp/worker-scratch && chown appuser:appgroup /tmp/worker-scratch
RUN mkdir -p /data/staged /data/output && chown -R appuser:appgroup /data
USER appuser

ENTRYPOINT ["dotnet", "Alexandria.Workers.MediaMetadata.dll"]
