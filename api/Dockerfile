# Straapp API. Build from the api/ folder:  docker build -t straapp-api api
# infra/deploy.sh adds the version:  --build-arg APP_VERSION=1.2.3 --build-arg GIT_COMMIT=abc1234
#   --build-arg BUILD_TIMESTAMP=2026-01-01T00:00:00Z   (without them GET /api/version says 0.0.0)

# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer is cached until a dependency changes.
# Directory.Build.props sets the version from the build args below; VERSION itself isn't in this context.
COPY Straapp.slnx Directory.Build.props ./
COPY src/Straapp.Domain/Straapp.Domain.csproj src/Straapp.Domain/
COPY src/Straapp.Application/Straapp.Application.csproj src/Straapp.Application/
COPY src/Straapp.Infrastructure/Straapp.Infrastructure.csproj src/Straapp.Infrastructure/
COPY src/Straapp.Persistence/Straapp.Persistence.csproj src/Straapp.Persistence/
COPY src/Straapp.Api/Straapp.Api.csproj src/Straapp.Api/
COPY tests/Straapp.UnitTests/Straapp.UnitTests.csproj tests/Straapp.UnitTests/
RUN dotnet restore Straapp.slnx

COPY src/ src/
COPY tests/ tests/
# A failing test stops the build, so a broken API never becomes an image (and deploy.sh stops here).
RUN dotnet test tests/Straapp.UnitTests -c Release --no-restore

# After the tests, so a new version doesn't invalidate the cached layers above.
ARG APP_VERSION=0.0.0
ARG GIT_COMMIT=
ARG BUILD_TIMESTAMP=
RUN dotnet publish src/Straapp.Api/Straapp.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false \
    "/p:AppVersion=${APP_VERSION}" "/p:SourceRevisionId=${GIT_COMMIT}" "/p:BuildTimestamp=${BUILD_TIMESTAMP}"

# ---- run ----
# Chiseled: no shell or package manager, runs as a non-root user. "extra" adds ICU and time zones.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
ARG APP_VERSION=0.0.0
ARG GIT_COMMIT=
LABEL org.opencontainers.image.title="straapp-api" \
      org.opencontainers.image.version="${APP_VERSION}" \
      org.opencontainers.image.revision="${GIT_COMMIT}"
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

ENTRYPOINT ["dotnet", "Straapp.Api.dll"]
