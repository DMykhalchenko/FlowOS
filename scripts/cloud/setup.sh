#!/usr/bin/env bash
# Cloud sessions only (docs/process/cloud-agents.md): install exactly the .NET SDK pinned in
# global.json (the image's default is the latest SDK, which global.json refuses: rollForward
# disable) and PowerShell, which dev.ps1 needs. Idempotent and always exits 0 so it can never
# block a session start.
set -x

[ "${CLAUDE_CODE_REMOTE:-}" = "true" ] || exit 0

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
sdk_version="$(jq -r '.sdk.version' "$repo_root/global.json")"
dotnet_root=/usr/share/dotnet

if [ -n "$sdk_version" ] && ! "$dotnet_root/dotnet" --list-sdks 2>/dev/null | grep -q "^$sdk_version "; then
  curl -fsSL --retry 3 https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh -o /tmp/dotnet-install.sh &&
    bash /tmp/dotnet-install.sh --version "$sdk_version" --install-dir "$dotnet_root"
  ln -sf "$dotnet_root/dotnet" /usr/local/bin/dotnet
fi

if ! command -v pwsh >/dev/null 2>&1; then
  dotnet tool install --global PowerShell || true
  ln -sf "$HOME/.dotnet/tools/pwsh" /usr/local/bin/pwsh
fi

{
  set +x
  printf 'cloud tools:'
  for tool in dotnet pwsh docker gh jq python3 node; do
    printf ' %s=%s' "$tool" "$(command -v "$tool" >/dev/null 2>&1 && "$tool" --version 2>/dev/null | head -n1 || echo absent)"
  done
  echo
}

exit 0
