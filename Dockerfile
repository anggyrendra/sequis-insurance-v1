# syntax=docker/dockerfile:1.7
# ---------------------------------------------------------------------------
# Build stage
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy only the project files first so `dotnet restore` is cached independently
# of source changes.
COPY src/Sequis.Insurance.Domain/Sequis.Insurance.Domain.csproj src/Sequis.Insurance.Domain/
COPY src/Sequis.Insurance.Application/Sequis.Insurance.Application.csproj src/Sequis.Insurance.Application/
COPY src/Sequis.Insurance.Infrastructure/Sequis.Insurance.Infrastructure.csproj src/Sequis.Insurance.Infrastructure/
COPY src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj src/Sequis.Insurance.Api/
RUN dotnet restore src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj

# Now copy the rest of the sources and publish.
COPY . .
RUN dotnet publish src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj \
        -c Release \
        -o /app/publish \
        --no-restore \
        /p:UseAppHost=false

# ---------------------------------------------------------------------------
# Runtime stage
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# curl is only needed for the container health check.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_NOLOGO=true

EXPOSE 8080

# Run as the non-root user shipped with the ASP.NET runtime image.
USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
    CMD curl --fail --silent http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "Sequis.Insurance.Api.dll"]
