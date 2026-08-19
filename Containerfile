# Version stamped at build time by `flowos-github deploy build` (git-derived; ADR-0008).
ARG VERSION=0.0.0-dev

# Pinned to the EXACT patch global.json requires (#4229) — global.json alone only governs a build
# invoked from the repo ROOT; nothing makes a Containerfile FROM line honour it, so this image was
# floating on whatever mcr.microsoft.com/dotnet/sdk:10.0 currently resolves to (10.0.301 the day this
# was found) while every other build in this repo compiled on exactly 10.0.300 (rollForward: disable).
# A Microsoft SDK patch could silently change the analyzer set under a deploy with no commit on our
# side — the same defect class as #4228 (container build omitting repo-root build configuration),
# found while fixing it. THIS TAG AND THE `COPY global.json` BELOW MOVE TOGETHER: global.json's
# rollForward is `disable`, so an image whose SDK doesn't match it EXACTLY fails with "SDK not found"
# the moment global.json is visible to it — bump global.json's version, bump this tag, in the same
# commit, or the build breaks outright rather than drifting quietly.
FROM mcr.microsoft.com/dotnet/sdk:10.0.300 AS build
ARG VERSION
WORKDIR /src

COPY FlowOS.sln ./
# Single source of truth for the product version (#2262) — Directory.Build.props reads it into
# VersionPrefix. The pipeline still passes VERSION=<base>+<sha> to override InformationalVersion.
COPY VERSION ./
COPY Directory.Build.props ./
COPY Directory.Packages.props ./
# The analyzer configuration, not a formatting preference — .editorconfig is where every analyzer
# severity and every scoped exception lives (#4207's CA2100 exceptions among them). Left out of this
# COPY list, the container publish compiles the same sources under a DIFFERENT diagnostic set than
# CI does: it silently loses every exception AND every category promotion, so it can fail on a
# suppressed rule while flowos/ci passes on the same sha (#4228 — staging deploy red on 3d14aac2).
COPY .editorconfig ./
# Enforces the FROM pin above from INSIDE the build, not just asserted by it: without this file the
# image's own SDK (whatever tag it is) restores unpinned, and the SAME image tag stops proving
# anything the moment someone changes the tag without checking this file existed. See the FROM
# comment — this and the tag pin are one change, not two.
COPY global.json ./
COPY src/ ./src/
COPY tests/ ./tests/

# Governed runtime config (e.g. config/trust/weights.neutral-v1.json) — referenced by Web csproj
# <Content Include> and packaged into the publish output (DEC-030 A).
COPY config/ ./config/
# Solar icon registry embedded as a resource by FlowOS.Web.csproj (TRC-ICON-ADAPTER-001).
# Only this file is needed from docs/ — targeted copy keeps build context minimal.
COPY docs/ui/icon-registry.solar.reference.json ./docs/ui/icon-registry.solar.reference.json

RUN dotnet restore FlowOS.sln
RUN dotnet publish ./src/Web/FlowOS.Web/FlowOS.Web.csproj -c Release -o /app/publish --no-restore \
    -p:InformationalVersion=${VERSION}

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG VERSION
WORKDIR /app

# Npgsql negotiates auth via System.Net.Security, which P/Invokes libgssapi_krb5.so.2. The .NET
# Debian runtime image deliberately omits Kerberos/GSSAPI, so startup migrations crash with
# "libgssapi_krb5.so.2: cannot open shared object file". Install the GSSAPI runtime library.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Static OCI labels. image.source links the GHCR package to the repo (inherits visibility/access,
# surfaces it on the repo page); version/revision/created are added per-build by `deploy build`.
LABEL org.opencontainers.image.source="https://github.com/DMykhalchenko/FlowOS" \
      org.opencontainers.image.url="https://github.com/DMykhalchenko/FlowOS" \
      org.opencontainers.image.title="FlowOS Web" \
      org.opencontainers.image.description="FlowOS — practitioner platform (Blazor Server) web host" \
      org.opencontainers.image.vendor="FlowOS"

ENV ASPNETCORE_URLS=http://+:8080
ENV FLOWOS_VERSION=${VERSION}
EXPOSE 8080

ENTRYPOINT ["dotnet", "FlowOS.Web.dll"]
