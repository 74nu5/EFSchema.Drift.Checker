#!/bin/bash
# SessionStart hook: provision the .NET 10 SDK so builds, tests and linters work
# in Claude Code on the web (the base image ships many toolchains but not .NET).
#
# Runs synchronously. Idempotent: skips the SDK download when a matching SDK is
# already present, and only appends env exports once.
set -euo pipefail

# Only needed in the remote (web) environment; local machines have their own SDK.
if [ "${CLAUDE_CODE_REMOTE:-}" != "true" ]; then
  exit 0
fi

DOTNET_CHANNEL="10.0"
DOTNET_DIR="$HOME/.dotnet"

# Everything informational goes to stderr so the hook's stdout stays clean.
log() { echo "[session-start] $*" >&2; }

install_sdk() {
  if [ -x "$DOTNET_DIR/dotnet" ] && "$DOTNET_DIR/dotnet" --list-sdks 2>/dev/null | grep -q '^10\.'; then
    log ".NET $DOTNET_CHANNEL SDK already present: $("$DOTNET_DIR/dotnet" --version)"
    return 0
  fi

  log "Installing .NET $DOTNET_CHANNEL SDK into $DOTNET_DIR ..."
  local script
  script="$(mktemp)"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$script"
  bash "$script" --channel "$DOTNET_CHANNEL" --install-dir "$DOTNET_DIR" 1>&2
  rm -f "$script"
  log "Installed .NET SDK: $("$DOTNET_DIR/dotnet" --version)"
}

install_sdk

export PATH="$DOTNET_DIR:$PATH"
export DOTNET_ROOT="$DOTNET_DIR"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1

# Persist the toolchain for the rest of the session (agent loop + later tool calls).
if [ -n "${CLAUDE_ENV_FILE:-}" ] && ! grep -q 'DOTNET_ROOT' "$CLAUDE_ENV_FILE" 2>/dev/null; then
  {
    echo "export PATH=\"$DOTNET_DIR:\$PATH\""
    echo "export DOTNET_ROOT=\"$DOTNET_DIR\""
    echo "export DOTNET_CLI_TELEMETRY_OPTOUT=1"
    echo "export DOTNET_NOLOGO=1"
  } >> "$CLAUDE_ENV_FILE"
fi

# Warm the NuGet cache (cached with the container). 'restore' (not 'ci') so the
# cache is reused on subsequent runs.
log "Restoring NuGet packages ..."
dotnet restore 1>&2

log "Ready."
