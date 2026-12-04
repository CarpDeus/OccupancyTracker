FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY V2/OccupancyTracker.Shared/OccupancyTracker.Shared.csproj V2/OccupancyTracker.Shared/
COPY V2/OccupancyTracker.Backend/OccupancyTracker.Backend.csproj V2/OccupancyTracker.Backend/
COPY V2/OccupancyTracker.Api/OccupancyTracker.Api.csproj V2/OccupancyTracker.Api/
COPY V2/OccupancyTracker.Migrator/OccupancyTracker.Migrator.csproj V2/OccupancyTracker.Migrator/
COPY V2/OccupancyTracker/OccupancyTracker.csproj V2/OccupancyTracker/
# Restore must see Razor components to include the Blazor framework assets.
COPY V2/ V2/
RUN dotnet restore V2/OccupancyTracker.Api/OccupancyTracker.Api.csproj \
    && dotnet restore V2/OccupancyTracker.Migrator/OccupancyTracker.Migrator.csproj \
    && dotnet restore V2/OccupancyTracker/OccupancyTracker.csproj

FROM build AS api-publish
RUN dotnet publish V2/OccupancyTracker.Api/OccupancyTracker.Api.csproj \
    -c Release --no-restore -o /out /p:UseAppHost=false

FROM build AS ui-publish
RUN dotnet publish V2/OccupancyTracker/OccupancyTracker.csproj \
    -c Release --no-restore -o /out /p:UseAppHost=false

FROM build AS migrator-publish
RUN dotnet publish V2/OccupancyTracker.Migrator/OccupancyTracker.Migrator.csproj \
    -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrator
WORKDIR /app
USER app
COPY --from=migrator-publish /out/ ./
ENTRYPOINT ["dotnet", "OccupancyTracker.Migrator.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /var/lib/occupancy/keys \
    && chown app:app /var/lib/occupancy/keys
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeyPath=/var/lib/occupancy/keys
EXPOSE 8080
USER app

FROM runtime AS api
COPY --from=api-publish /out/ ./
HEALTHCHECK --interval=10s --timeout=5s --start-period=60s --retries=3 \
    CMD curl --fail --silent http://localhost:8080/api/ready || exit 1
ENTRYPOINT ["dotnet", "OccupancyTracker.Api.dll"]

FROM runtime AS ui
COPY --from=ui-publish /out/ ./
HEALTHCHECK --interval=10s --timeout=5s --start-period=15s --retries=3 \
    CMD curl --fail --silent --output /dev/null http://localhost:8080/ \
        && curl --fail --silent --output /dev/null http://localhost:8080/_framework/blazor.web.js || exit 1
ENTRYPOINT ["dotnet", "OccupancyTracker.dll"]
