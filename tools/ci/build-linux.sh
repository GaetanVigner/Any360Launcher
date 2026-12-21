#!/usr/bin/env bash
# The launcher's Linux CI job, run on an Ubuntu 22.04 machine or WSL distro (prepared by tools/ci/setup-linux.sh):
# tests, then for each edition the NativeAOT library (dotnet publish linux-x64) and the Tauri shell with its bundles
# (AppImage and .deb; Steam: the unpacked depot content), as .github/workflows/ci.yml does on GitHub; then each
# package is started once to check that it loads its library (start_check, no window).
#
#   tools/ci/build-linux.sh --source <repo.tar | repo folder> --out <folder> [--netvue <NetVue checkout>]
#                           [--editions "Open Standalone Steam"] [--skip-tests] [--work <folder>] [--flatpak]
#
# --source: a tarball (git archive, what tools/ci/build-local.ps1 passes) or a folder, copied into the work folder.
# NetVue's packages: with --netvue, from that checkout's local feeds as in development (artifacts/nuget, the npm
# registry storage served by a local Verdaccio, packages/tauri/netvue-shell for Cargo); without it, from GitHub
# Packages as in CI (tools/ci/use-github-packages.mjs, NETVUE_TOKEN with read:packages).
# --flatpak: the Open edition also as a Flatpak bundle (packaging/flatpak, docs/FLATPAK.md), with flatpak-builder and
# the GNOME 51 SDK installed for the build user (tools/ci/setup-linux.sh).
# Output: <out>/<Edition>-linux-x64/ with the bundles (or the depot), and <out>/logs/.
set -euo pipefail
export PATH="$HOME/.cargo/bin:$HOME/.local/bin:$PATH"
SOURCE= OUT= NETVUE= EDITIONS="Open Standalone Steam" TESTS=1 WORK="$HOME/any360launcher-ci" FLATPAK=0
while [ $# -gt 0 ]; do
  case "$1" in
    --source) SOURCE="$2"; shift ;;
    --out) OUT="$2"; shift ;;
    --netvue) NETVUE="$2"; shift ;;
    --editions) EDITIONS="$2"; shift ;;
    --skip-tests) TESTS=0 ;;
    --work) WORK="$2"; shift ;;
    --flatpak) FLATPAK=1 ;;
    *) echo "unknown option $1" >&2; exit 2 ;;
  esac
  shift
done
[ -n "$SOURCE" ] && [ -n "$OUT" ] || { echo "usage: build-linux.sh --source <tar|folder> --out <folder> [...]" >&2; exit 2; }
SRC="$WORK/src"; LOGS="$OUT/logs"
mkdir -p "$OUT" "$LOGS" "$WORK"
step() { echo "== $* ($(date +%T))"; }
# start_check <label> <command...>: the package loads and starts the app library without opening a window
# (NetVue's NETVUE_CHECK_LOAD), in a scratch data folder.
start_check() {
  local label="$1" log="$LOGS/start-$1.log"; shift
  NETVUE_CHECK_LOAD=1 ANY360_LAUNCHER_DATA="$WORK/check-data" ANY360_HOME="$WORK/check-data" \
    timeout 120 "$@" > "$log" 2>&1 || true
  grep -q '^\[netvue\] loaded ' "$log" || { echo "FAILED: $label does not load its library (log: $log)"; tail -20 "$log"; exit 1; }
  echo "   $label: $(grep '^\[netvue\] loaded ' "$log")"
}
run() {  # run <log name> <command...>: the output goes to the log, its end to the console on failure
  local log="$LOGS/$1.log"; shift
  "$@" > "$log" 2>&1 || { echo "FAILED: $* (log: $log)"; tail -40 "$log"; exit 1; }
}

step "source"
rm -rf "$SRC"; mkdir -p "$SRC"
if [ -d "$SOURCE" ]; then rsync -a --exclude node_modules --exclude 'bin/' --exclude 'obj/' --exclude target "$SOURCE/" "$SRC/"
else tar -xf "$SOURCE" -C "$SRC"; fi
cd "$SRC"

if [ -n "$NETVUE" ]; then
  step "NetVue packages from $NETVUE"
  # npm: NetVue's Verdaccio storage holds the very tarballs the lock file names.
  if ! curl -fs -m 2 http://127.0.0.1:4873/-/ping >/dev/null; then
    V="$WORK/verdaccio"; mkdir -p "$V"
    [ -x "$V/node_modules/.bin/verdaccio" ] || run verdaccio-install npm install --prefix "$V" verdaccio@6 --no-audit --no-fund
    rm -rf "$V/storage"; cp -r "$NETVUE/artifacts/npm-registry-storage" "$V/storage"
    sed -e "s#^storage: .*#storage: $V/storage#" "$NETVUE/tools/verdaccio/config.yaml" > "$V/config.yaml"
    nohup "$V/node_modules/.bin/verdaccio" --config "$V/config.yaml" > "$LOGS/verdaccio.log" 2>&1 &
    for _ in $(seq 30); do curl -fs -m 1 http://127.0.0.1:4873/-/ping >/dev/null && break; sleep 1; done
  fi
  # NuGet: the local feed, wherever the checkout is.
  sed -i "s#value=\"[^\"]*artifacts/nuget\"#value=\"$NETVUE/artifacts/nuget\"#" nuget.config
  # Cargo: the Tauri shell crate from the checkout instead of NetVue's git repository.
  mkdir -p app/editions/.cargo
  printf '\n[patch."https://github.com/GaetanVigner/NetVue"]\nnetvue-shell = { path = "%s/packages/tauri/netvue-shell" }\n' \
    "$NETVUE" >> app/editions/.cargo/config.toml
else
  step "NetVue packages from GitHub Packages"
  run github-packages node tools/ci/use-github-packages.mjs
fi

step "npm install"
run npm-install npm ci --no-audit --no-fund

if [ "$TESTS" = 1 ]; then
  step "tests"
  run js-build npm run build --workspaces --if-present
  run js-tests npm test
  run dotnet-tests dotnet test app/tests/Any360Launcher.Tests -c Release
  grep -hE 'Tests +[0-9]+ passed|Passed!|Réussi' "$LOGS/js-tests.log" "$LOGS/dotnet-tests.log" | sed 's/\x1b\[[0-9;]*m//g' || true
fi

step "restore the modules"
for p in app/plugins/*/*.csproj app/src/*/*.csproj; do run "restore-$(basename "$p" .csproj)" dotnet restore "$p" -r linux-x64; done

export CARGO_TARGET_DIR="$WORK/cargo-target"   # kept between runs: Tauri is long to build once
export APPIMAGE_EXTRACT_AND_RUN=1              # the AppImage tools without FUSE (containers, WSL)
for edition in $EDITIONS; do
  lower="$(echo "$edition" | tr 'A-Z' 'a-z')"
  dest="$OUT/$edition-linux-x64"; rm -rf "$dest"; mkdir -p "$dest"
  step "$edition: NativeAOT library"
  run "publish-$lower" dotnet publish "app/editions/$edition" -c Release -r linux-x64 -o "app/publish/$edition"
  step "$edition: Tauri shell"
  rm -rf "$CARGO_TARGET_DIR/release/bundle"
  if [ "$edition" = Steam ]; then
    (cd "app/editions/$edition/shell" && run "tauri-$lower" npx --yes @tauri-apps/cli@2 build --config tauri.bundle.conf.json --no-bundle)
    cp -R "app/publish/$edition/." "$dest/"
    cp "$CARGO_TARGET_DIR/release/any360launcher-$lower" "$dest/"
    start_check "$lower-depot" "$dest/any360launcher-$lower"
  else
    (cd "app/editions/$edition/shell" && run "tauri-$lower" npx --yes @tauri-apps/cli@2 build --config tauri.bundle.conf.json --bundles appimage,deb)
    cp "$CARGO_TARGET_DIR"/release/bundle/appimage/*.AppImage "$CARGO_TARGET_DIR"/release/bundle/deb/*.deb "$dest/"
    step "$edition: start checks"
    start_check "$lower-appimage" "$(ls "$dest"/*.AppImage)"
    rm -rf "$WORK/deb-check"; dpkg-deb -x "$(ls "$dest"/*.deb)" "$WORK/deb-check"
    start_check "$lower-deb" "$WORK/deb-check/usr/bin/any360launcher-$lower"
  fi
  if [ "$FLATPAK" = 1 ] && [ "$edition" = Open ]; then
    step "$edition: Flatpak"
    app=io.github.gaetanvigner.any360launcher
    version="$(sed -n 's/^version *= *"\(.*\)"/\1/p' "app/editions/$edition/shell/Cargo.toml" | head -1)"
    fp="$WORK/flatpak"; rm -rf "$fp/stage"; mkdir -p "$fp/stage/launcher" "$fp/stage/icons"
    cp packaging/flatpak/$app.yml "$fp/"
    cp packaging/flatpak/$app.desktop "$fp/stage/"
    sed -e "s/@VERSION@/$version/" -e "s/@DATE@/$(date +%F)/" packaging/flatpak/$app.metainfo.xml > "$fp/stage/$app.metainfo.xml"
    { echo '<?xml version="1.0" encoding="UTF-8"?>'; echo "<components version=\"0.14\" origin=\"$app\">"
      sed -e '1d' -e "s|^</component>|  <bundle type=\"flatpak\">app/$app/x86_64/master</bundle>\n  <icon type=\"cached\" width=\"128\" height=\"128\">$app.png</icon>\n</component>|" \
        "$fp/stage/$app.metainfo.xml"
      echo '</components>'; } | gzip -9n > "$fp/stage/$app.xml.gz"
    cp -R "app/publish/$edition/." "$fp/stage/launcher/"
    cp "$CARGO_TARGET_DIR/release/any360launcher-$lower" "$fp/stage/launcher/"
    cp "app/editions/$edition/shell/icons/"{32x32,128x128,128x128@2x}.png "$fp/stage/icons/"
    (cd "$fp" && run "flatpak-$lower" flatpak-builder --user --force-clean --disable-rofiles-fuse \
       --install-deps-from=flathub --state-dir="$fp/.flatpak-builder" --repo="$fp/repo" "$fp/build" "$app.yml")
    (cd "$fp" && start_check "$lower-flatpak" flatpak-builder --run \
       "$fp/build" "$app.yml" env -u ANY360_LAUNCHER_DATA -u ANY360_HOME NETVUE_CHECK_LOAD=1 any360launcher)
    run "flatpak-bundle-$lower" flatpak build-bundle --runtime-repo=https://dl.flathub.org/repo/flathub.flatpakrepo \
      "$fp/repo" "$dest/Any360Launcher_${version}_x86_64.flatpak" "$app"
  fi
  ls -la "$dest" | tail -n +2
done
step "done: $OUT"
