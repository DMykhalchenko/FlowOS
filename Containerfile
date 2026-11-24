# Version stamped at build time by `flowos-github deploy build` (git-derived; ADR-0008).
ARG VERSION=0.0.0-dev

# The project-file tree, and nothing else — this stage exists ONLY so the `dotnet restore` layer
# below can survive a source-only change. Its output changes when a `.csproj` changes and at no other
# time, and podman/buildah keys a `COPY --from=<stage>` layer on the CONTENT it copies (measured on
# podman 4.9 with a control: editing a `.cs` kept the restore layer, editing a `.csproj` re-ran it),
# so the restore below is a cache hit for every change that does not touch a project file.
#
# Why a stage and not a wildcard COPY: `COPY src/**/*.csproj` FLATTENS the matched paths, and the
# solution has 112 project files whose directory layout is exactly what `dotnet restore` needs — the
# alternative is a generated 112-line COPY block that silently rots the next time a project is added.
# The SDK image is reused here rather than a smaller one purely to avoid pulling a second base image.
FROM mcr.microsoft.com/dotnet/sdk:10.0.300 AS projects
WORKDIR /projects
COPY src/ ./src/
COPY tests/ ./tests/
# The whitelist is deliberately wider than `*.csproj`: a nested Directory.Build.props/.targets,
# nuget.config or packages.lock.json is a restore INPUT, and there are none under src/ or tests/
# today — which is exactly why dropping them here would fail silently the day someone adds one
# (restore resolves a different graph, `--no-restore` publish honours it, build stays green).
RUN find . -type f \
      ! -name '*.csproj' ! -name '*.props' ! -name '*.targets' \
      ! -iname 'nuget.config' ! -name 'packages.lock.json' -delete \
    && find . -type d -empty -delete

# Pinned to the EXACT patch global.json requires (#4229) — global.json alone only governs a build
# invoked from the repo ROOT; nothing makes a Containerfile FROM line honour it, so this image was
# floating on whatever mcr.microsoft.com/dotnet/sdk:10.0 currently resolves to (10.0.301 the day this
# was found) while every other build in this repo compiled on exactly 10.0.300 (rollForward: disable).
# A Microsoft SDK patch could silently change the analyzer set under a deploy with no commit on our
# side — the same defect class as #4228 (container build omitting repo-root build configuration),
# found while fixing it. THIS TAG AND THE `COPY global.json` BELOW MOVE TOGETHER: global.json's
# rollForward is `disable`, so an image whose SDK doesn't match it EXACTLY fails with "SDK not found"
# the moment global.json is visible to it — bump global.json's version, bump this tag, in the same
# commit, or the build breaks outright rather than drifting quietly. The `projects` stage above
# carries the same tag deliberately: two stages, one pin, moved together.
FROM mcr.microsoft.com/dotnet/sdk:10.0.300 AS build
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
# The project files alone, from the stage above — restore needs the project graph and nothing else,
# and this is the last layer before it, so ORDER IS THE POINT: every COPY that follows the restore
# is a COPY whose churn no longer costs a restore (#4218).
COPY --from=projects /projects/ ./

# `-p:RequiresAspNetWebAssets=true` is NOT a tuning flag — without it this image ships a broken app.
# The Web SDK sets that property by looking at the FILES ON DISK: `RequiresAspNetWebAssets` is true
# only when the project's Content items already contain a `.razor`
# (Microsoft.NET.Sdk.Web.ProjectSystem.targets → ResolveRequiredWebAssets), and it is what adds the
# implicit Microsoft.AspNetCore.App.Internal.Assets package — the package that CARRIES
# wwwroot/_framework/blazor.web.js. Restoring a project-file-only tree therefore resolves a package
# graph WITHOUT it, `--no-restore` publish then honours that graph, and the published image silently
# loses the script `App.razor` loads: a blank app, from a build that succeeds and a CI that is green
# (CI does not build this file at all). Measured, not reasoned: 448 files published against 454.
#
# `-r linux-x64` (#11148): restore must carry the SAME runtime identifier as the publish below, or the
# `--no-restore` publish fails NETSDK1047 (the assets file has no target for the RID). Without a RID the
# publish carries every `runtimes/<rid>/` native asset of every package (win, osx, musl, loongarch):
# 229 MB published, 125 MB of it natives that never run in this Debian image. The runtime stage below is
# linux-x64 Debian; an arm64 host needs this RID and the base-image tag changed together.
RUN dotnet restore FlowOS.sln -r linux-x64 -p:RequiresAspNetWebAssets=true

COPY src/ ./src/
# tests/ is deliberately NOT copied here: the only reason it was ever in the build stage was to let
# `dotnet restore FlowOS.sln` see the test projects, and their .csproj now arrive from the stage
# above. `dotnet publish` builds the Web project's ProjectReference closure, all of it under src/.
# Governed runtime config (e.g. config/trust/weights.neutral-v1.json) — referenced by Web csproj
# <Content Include> and packaged into the publish output (DEC-030 A).
COPY config/ ./config/
# Solar icon registry embedded as a resource by FlowOS.Web.csproj (TRC-ICON-ADAPTER-001).
# Only this file is needed from docs/ — targeted copy keeps build context minimal.
COPY docs/ui/icon-registry.solar.reference.json ./docs/ui/icon-registry.solar.reference.json
# Release changelog (#6974): FlowOS.Web.csproj embeds docs/changelog/*.md for /me/whats-new. Without this COPY the
# glob matches nothing and the page silently shows "no updates yet" — the build still succeeds. The COPY
# itself fails when docs/changelog is absent from the context (.containerignore re-includes it).
COPY docs/changelog/ ./docs/changelog/
# Help-centre articles (#9893): FlowOS.Web.csproj embeds docs/help/articles/*.md for /help. Without this COPY the glob matches
# nothing and /help silently shows no articles — the build still succeeds (staging 09.11: «Нічого не знайдено»). The COPY itself
# fails when docs/help/articles is absent from the context (.containerignore re-includes it).
COPY docs/help/articles/ ./docs/help/articles/
# Guides (#10319): FlowOS.Web.csproj embeds docs/guides/*.md for /guides. Without this COPY the glob matches nothing and /guides
# answers 404 as if no guide were published — the build still succeeds (staging 13.11: a published guide, /guides 404). The COPY
# itself fails when docs/guides is absent from the context (.containerignore re-includes it).
COPY docs/guides/ ./docs/guides/
# Link-card wordmark (#7545): FlowOS.Web.csproj embeds the brand's wordmark-mono.svg so the server-drawn cards use the canonical mark and not a copy of its path. Without this COPY the csproj
# fails with CS1566 (staging 24.11: container-build). Targeted: the brand folder holds sample rasters the image does not need.
COPY docs/ui/components/FlowWordmark/brand/wordmark-mono.svg ./docs/ui/components/FlowWordmark/brand/wordmark-mono.svg

# The `test -f` is the guard for the paragraph above, and it is part of THIS RUN deliberately: it must
# fail the build, and a separate RUN would both weaken that and re-introduce DL3059. If the property
# above is ever renamed by an SDK update, or the restore/source split is edited without reading this,
# the image stops building instead of quietly serving a page whose script 404s.
# Declared HERE, not at the top of the stage, and that placement is the whole caching change working
# or not working in production. `deploy build` passes VERSION=<base>+<sha> — a DIFFERENT value on
# every deploy — and podman/buildah invalidates from the ARG's DECLARATION, not from its first use
# (measured: a layer below an unused `ARG` re-ran when only the build-arg changed). Above the restore
# it would therefore bust the restore layer on every single deploy, and a plain `podman build` could
# never reveal it: with no --build-arg the value stays at the 0.0.0-dev default, i.e. constant.
#
# ONE DELIBERATE CONSEQUENCE, measured. MSBuild property names are case-insensitive and environment
# variables become properties, so this ARG's env var also sets `$(Version)` for every project it is
# visible to. It used to be visible to `dotnet restore`, which bakes each project's version into its
# project.assets.json — so every module DLL was stamped <base>+<sha> as well. Below the restore it no
# longer is, and module libraries now read the VERSION file's 0.5.0 while FlowOS.Web keeps the full
# InformationalVersion. Nothing reads the module versions: both consumers (AssetVersion,
# ObservabilityExtensions) read the ENTRY assembly's InformationalVersion, verified still stamped,
# as is the FLOWOS_VERSION env below. Restoring the old stamping would mean putting this ARG back
# above the restore, which is the defect this comment is about.
ARG VERSION
RUN dotnet publish ./src/Web/FlowOS.Web/FlowOS.Web.csproj -c Release -r linux-x64 --self-contained false -o /app/publish --no-restore \
    -p:InformationalVersion=${VERSION} \
    && test -f /app/publish/wwwroot/_framework/blazor.web.js

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Npgsql negotiates auth via System.Net.Security, which P/Invokes libgssapi_krb5.so.2. The .NET
# Debian runtime image deliberately omits Kerberos/GSSAPI, so startup migrations crash with
# "libgssapi_krb5.so.2: cannot open shared object file". Install the GSSAPI runtime library.
# curl (#6972) is the container readiness probe, invoked by the `healthcheck:` block in compose — the
# local compose.yaml declares it here; the deploy composes (deploy/flowos/*/compose.yaml) get the same
# block in flowos-ops#2256. The aspnet runtime image ships no HTTP client and the dash shell has no
# /dev/tcp fallback, so curl is the smallest thing that can probe /health/ready from inside the
# container. The healthcheck is NOT a Containerfile HEALTHCHECK on purpose: these images build in OCI
# format (ADR-0008), which silently drops a HEALTHCHECK instruction — so it is declared in compose,
# where podman honours it regardless of image format.
# flowos-ops#2843: a mirror that stalls used to hold the step until the deploy's 1800 s kill (2026-11-19, staging stuck on an
# older build for it). Retries and a per-connection timeout make a stalled download fail or retry in a minute, not in half
# an hour. A mirror that is slow but moving is not bounded by this.
RUN apt-get -o Acquire::Retries=3 -o Acquire::http::Timeout=60 -o Acquire::https::Timeout=60 update \
    && apt-get -o Acquire::Retries=3 -o Acquire::http::Timeout=60 -o Acquire::https::Timeout=60 install -y --no-install-recommends libgssapi-krb5-2 curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Static OCI labels. image.source links the GHCR package to the repo (inherits visibility/access,
# surfaces it on the repo page). version/revision/created are NOT declared here — each differs on
# every build, which a LABEL instruction can't express — and are instead passed as --label flags by
# the staging deploy's container-build step (DeployStepBuilder/OciLabelArgs, flowos-ops#1952),
# alongside the existing --build-arg VERSION. A `podman build` run by hand, outside that pipeline,
# will therefore carry only the five labels below.
LABEL org.opencontainers.image.source="https://github.com/DMykhalchenko/FlowOS" \
      org.opencontainers.image.url="https://github.com/DMykhalchenko/FlowOS" \
      org.opencontainers.image.title="FlowOS Web" \
      org.opencontainers.image.description="FlowOS — practitioner platform (Blazor Server) web host" \
      org.opencontainers.image.vendor="FlowOS"

ENV ASPNETCORE_URLS=http://+:8080
# Same reason as the build stage's ARG: declared below the apt layer so a new VERSION does not
# re-run apt-get on every deploy.
ARG VERSION
ENV FLOWOS_VERSION=${VERSION}
EXPOSE 8080

# Non-root (#11148). The aspnet image ships the `app` user (uid 1654, .NET 8+); nothing below needs root, and
# a compromised process should not be root in the container. Every path the app WRITES is under /var/flowos
# (appsettings.json: the DataProtection key ring, Media, Privacy:Export and Signing:Artifacts filesystem
# roots) — created and handed to `app` here so a fresh volume mounted over one inherits that ownership.
# VOLUMES THAT ALREADY EXIST are root-owned and keep it: the deploy composes mount dp-keys and media with
# `:U` (flowos-ops, same issue) so podman chowns them at start — that change has to be live BEFORE this image.
# Nothing under /app is written at runtime (it is read-only for `app`); a new write path belongs under /var/flowos.
RUN mkdir -p /var/flowos/dp-keys /var/flowos/media /var/flowos/privacy-exports /var/flowos/signed-artifacts \
    && chown -R app:app /var/flowos
USER app

ENTRYPOINT ["dotnet", "FlowOS.Web.dll"]
