#!/usr/bin/env bash
# Prepares an Ubuntu 22.04 machine, container or WSL distro to build the launcher's Linux editions the way CI does
# (tools/ci/build-linux.sh): the packages of the workflow's Linux job, the .NET 10 SDK, Node 22 and Rust, plus
# flatpak-builder and the GNOME 51 runtime and SDK from Flathub for the build user (build-linux.sh --flatpak).
#
#   sudo bash tools/ci/setup-linux.sh [build user]      (as root under WSL: wsl -d Ubuntu-22.04 -u root -- bash …)
#
# The build user (default: the one who ran sudo) gets Rust through rustup. Needs network access.
set -euo pipefail
[ "$(id -u)" = 0 ] || { echo "run as root" >&2; exit 1; }
BUILD_USER="${1:-${SUDO_USER:-}}"
[ -n "$BUILD_USER" ] || { echo "say which user builds: setup-linux.sh <user>" >&2; exit 1; }
export DEBIAN_FRONTEND=noninteractive

apt-get update
# The workflow's packages (WebKitGTK 4.1 for Tauri 2, clang and zlib for NativeAOT), plus what a WSL distro lacks.
apt-get install -y --no-install-recommends ca-certificates curl git build-essential clang zlib1g-dev pkg-config \
  libwebkit2gtk-4.1-dev libayatana-appindicator3-dev librsvg2-dev patchelf libssl-dev file unzip xz-utils rsync \
  flatpak flatpak-builder

if ! command -v dotnet >/dev/null || ! dotnet --list-sdks | grep -q '^10\.'; then
  curl -fsSL -o /tmp/dotnet-install.sh https://dot.net/v1/dotnet-install.sh
  bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet
  ln -sf /usr/share/dotnet/dotnet /usr/local/bin/dotnet
fi
dotnet --list-sdks

if ! command -v node >/dev/null; then
  V=v22.12.0
  curl -fsSL -o /tmp/node.tar.xz "https://nodejs.org/dist/$V/node-$V-linux-x64.tar.xz"
  mkdir -p /opt/node && tar -xJf /tmp/node.tar.xz -C /opt/node --strip-components=1
  ln -sf /opt/node/bin/node /opt/node/bin/npm /opt/node/bin/npx /usr/local/bin/
fi
node --version

su - "$BUILD_USER" -c 'command -v ~/.cargo/bin/cargo >/dev/null || (curl -fsSL https://sh.rustup.rs | sh -s -- -y --profile minimal)'
su - "$BUILD_USER" -c '~/.cargo/bin/cargo --version'
su - "$BUILD_USER" -c 'flatpak remote-add --user --if-not-exists flathub https://dl.flathub.org/repo/flathub.flatpakrepo &&
  flatpak install --user -y --noninteractive flathub org.gnome.Platform//51 org.gnome.Sdk//51'
echo "Ready: build with tools/ci/build-linux.sh (or tools/ci/build-local.ps1 from Windows)."
