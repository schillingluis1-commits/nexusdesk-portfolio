# Build from the repository root (needs global.json and Directory.*.props):
#   docker build -f src/backend/NexusDesk.Api/Dockerfile -t nexusdesk-api .

# ---- Build ------------------------------------------------------------------
# Same Ubuntu release (noble) as the runtime image, so native libraries copied from here fit.
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /repo

# Restore first, using only project files, so the layer is cached until dependencies change.
# Every project the API depends on must be listed here (new module => new lines).
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/backend/NexusDesk.SharedKernel/NexusDesk.SharedKernel.csproj src/backend/NexusDesk.SharedKernel/
COPY src/backend/NexusDesk.Http/NexusDesk.Http.csproj src/backend/NexusDesk.Http/
COPY src/backend/NexusDesk.Persistence/NexusDesk.Persistence.csproj src/backend/NexusDesk.Persistence/
COPY src/backend/Modules/Identity/NexusDesk.Identity.Core/NexusDesk.Identity.Core.csproj src/backend/Modules/Identity/NexusDesk.Identity.Core/
COPY src/backend/Modules/Identity/NexusDesk.Identity.Infrastructure/NexusDesk.Identity.Infrastructure.csproj src/backend/Modules/Identity/NexusDesk.Identity.Infrastructure/
COPY src/backend/Modules/Crm/NexusDesk.Crm.Core/NexusDesk.Crm.Core.csproj src/backend/Modules/Crm/NexusDesk.Crm.Core/
COPY src/backend/Modules/Crm/NexusDesk.Crm.Infrastructure/NexusDesk.Crm.Infrastructure.csproj src/backend/Modules/Crm/NexusDesk.Crm.Infrastructure/
COPY src/backend/Modules/Catalog/NexusDesk.Catalog.Core/NexusDesk.Catalog.Core.csproj src/backend/Modules/Catalog/NexusDesk.Catalog.Core/
COPY src/backend/Modules/Catalog/NexusDesk.Catalog.Infrastructure/NexusDesk.Catalog.Infrastructure.csproj src/backend/Modules/Catalog/NexusDesk.Catalog.Infrastructure/
COPY src/backend/Modules/Identity/NexusDesk.Identity.Contracts/NexusDesk.Identity.Contracts.csproj src/backend/Modules/Identity/NexusDesk.Identity.Contracts/
COPY src/backend/Modules/Crm/NexusDesk.Crm.Contracts/NexusDesk.Crm.Contracts.csproj src/backend/Modules/Crm/NexusDesk.Crm.Contracts/
COPY src/backend/Modules/Catalog/NexusDesk.Catalog.Contracts/NexusDesk.Catalog.Contracts.csproj src/backend/Modules/Catalog/NexusDesk.Catalog.Contracts/
COPY src/backend/Modules/Billing/NexusDesk.Billing.Core/NexusDesk.Billing.Core.csproj src/backend/Modules/Billing/NexusDesk.Billing.Core/
COPY src/backend/Modules/Billing/NexusDesk.Billing.Infrastructure/NexusDesk.Billing.Infrastructure.csproj src/backend/Modules/Billing/NexusDesk.Billing.Infrastructure/
COPY src/backend/Modules/Audit/NexusDesk.Audit.Infrastructure/NexusDesk.Audit.Infrastructure.csproj src/backend/Modules/Audit/NexusDesk.Audit.Infrastructure/
COPY src/backend/NexusDesk.Api/NexusDesk.Api.csproj src/backend/NexusDesk.Api/
RUN dotnet restore src/backend/NexusDesk.Api/NexusDesk.Api.csproj

COPY src/backend/ src/backend/
RUN dotnet publish src/backend/NexusDesk.Api/NexusDesk.Api.csproj \
    --configuration Release --no-restore --output /app

# The PDF library's qpdf part (attaches the e-invoice XML to ZUGFeRD PDFs) needs zlib, which the chiseled image
# lacks. Copy Ubuntu's own build of it rather than giving up the chiseled image.
RUN mkdir /native-deps && cp /usr/lib/$(uname -m)-linux-gnu/libz.so.1* /native-deps/

# Empty folder for the cookie-signing keys (DataProtection:KeysPath). The chiseled image has no shell to create it.
RUN mkdir /data-protection-keys

# ---- Runtime ----------------------------------------------------------------
# Chiseled image: no shell, no package manager, runs as non-root by default.
# "-extra" adds the time zone database: invoice dates are German calendar dates (Europe/Berlin).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /app .
COPY --from=build /native-deps /usr/local/lib/nexusdesk
ENV LD_LIBRARY_PATH=/usr/local/lib/nexusdesk
# Owned by the image's non-root user (app, uid 1654), so a Docker volume mounted here is writable for it.
COPY --from=build --chown=1654:1654 /data-protection-keys /var/lib/nexusdesk/keys

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NexusDesk.Api.dll"]
