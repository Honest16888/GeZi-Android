#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PARENT_DIR="$(dirname "$REPO_ROOT")"
UPSTREAM_DIR="$PARENT_DIR/GeZi-downloader"
UPSTREAM_URL="https://github.com/huaotem-bot/GeZi-downloader.git"
UPSTREAM_TAG="v2.5.0"

# 1. Ensure sibling GeZi-downloader repo is present and pinned to the synced upstream tag (v2.5.0)
if [ ! -d "$UPSTREAM_DIR/.git" ]; then
  git clone --depth 1 --branch "$UPSTREAM_TAG" "$UPSTREAM_URL" "$UPSTREAM_DIR"
else
  current_head="$(git -C "$UPSTREAM_DIR" rev-parse HEAD 2>/dev/null || true)"
  target_head="$(git -C "$UPSTREAM_DIR" rev-parse "refs/tags/$UPSTREAM_TAG^{commit}" 2>/dev/null || true)"
  if [ -z "$target_head" ] || [ "$current_head" != "$target_head" ]; then
    git -C "$UPSTREAM_DIR" fetch --depth 1 origin "refs/tags/$UPSTREAM_TAG:refs/tags/$UPSTREAM_TAG"
    git -C "$UPSTREAM_DIR" checkout --detach "$UPSTREAM_TAG"
  fi
fi

# 2. Ensure OpenJDK 17 is installed (required by .NET 8 Android toolchain)
JAVA17_HOME="/usr/lib/jvm/java-17-openjdk-amd64"
if [ ! -d "$JAVA17_HOME" ]; then
  sudo DEBIAN_FRONTEND=noninteractive apt-get update -qq
  sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq openjdk-17-jdk-headless
fi

# 3. Ensure user-local .NET 8 SDK is installed in ~/.dotnet (writable for workload installs)
DOTNET_DIR="$HOME/.dotnet"
if [ ! -x "$DOTNET_DIR/dotnet" ] || ! "$DOTNET_DIR/dotnet" --list-sdks 2>/dev/null | grep -q '^8\.0\.'; then
  tmp_installer="$(mktemp)"
  trap 'rm -f "$tmp_installer"' EXIT
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$tmp_installer"
  bash "$tmp_installer" --channel 8.0 --install-dir "$DOTNET_DIR" --no-path
  rm -f "$tmp_installer"
  trap - EXIT
fi

export DOTNET_ROOT="$DOTNET_DIR"
export JAVA_HOME="$JAVA17_HOME"
export ANDROID_HOME="${ANDROID_HOME:-/opt/android-sdk}"
export ANDROID_SDK_ROOT="${ANDROID_SDK_ROOT:-$ANDROID_HOME}"
export PATH="$DOTNET_DIR:$DOTNET_DIR/tools:$JAVA_HOME/bin:$PATH"

# 4. Ensure .NET Android workload is installed
if ! dotnet workload list 2>/dev/null | awk '{print $1}' | grep -qx 'android'; then
  dotnet workload install android --skip-manifest-update || dotnet workload install android
fi

# 5. Persist PATH and SDK environment exports idempotently in ~/.bashrc
touch "$HOME/.bashrc"
sed -i '/case \$- in/,/esac/d' "$HOME/.bashrc" 2>/dev/null || true
for line in \
  'export DOTNET_ROOT="$HOME/.dotnet"' \
  'export JAVA_HOME="/usr/lib/jvm/java-17-openjdk-amd64"' \
  'export ANDROID_HOME="/opt/android-sdk"' \
  'export ANDROID_SDK_ROOT="/opt/android-sdk"' \
  'export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$JAVA_HOME/bin:$PATH"'
do
  grep -qxF "$line" "$HOME/.bashrc" || echo "$line" >> "$HOME/.bashrc"
done

# 6. Restore NuGet dependencies for Headless and Mobile projects
dotnet restore "$REPO_ROOT/src/GeZi.Headless/GeZi.Headless.csproj"
if [ -d "$ANDROID_HOME" ]; then
  dotnet restore "$REPO_ROOT/src/GeZi.Mobile/GeZi.Mobile.csproj" \
    -p:AndroidSdkDirectory="$ANDROID_HOME" \
    -p:JavaSdkDirectory="$JAVA_HOME"
fi
