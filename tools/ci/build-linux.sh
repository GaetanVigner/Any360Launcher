#!/usr/bin/env bash
# The launcher's Linux CI job, run on an Ubuntu 22.04 machine or WSL distro (prepared by tools/ci/setup-linux.sh):
# tests, then for each edition the NativeAOT library (dotnet publish linux-x64) and the Tauri shell with its bundles
# (AppImage and .deb; Steam: the unpacked depot content), as .github/workflows/ci.yml does on GitHub.
#
#   tools/ci/build-linux.sh --source <repo.tar | repo folder> --out <folder> [--netvue <NetVue checkout>]
#                           [--editions "Open Standalone Steam"] [--skip-tests] [--work <folder>]
#
# --source: a tarball (git archive, what tools/ci/build-local.ps1 passes) or a folder, copied into the work folder.
# NetVue's packages: with --netvue, from that checkout's local feeds as in development (artifacts/nuget, the npm
# registry storage served by a local Verdaccio, packages/tauri/netvue-shell for Cargo); without it, from GitHub
# Packages as in CI (tools/ci/use-github-packages.mjs, NETVUE_TOKEN with read:packages).
# Output: <out>/<Edition>-linux-x64/ with the bundles (or the depot), and <out>/logs/.
set -euo pipefail
export PATH="$HOME/.cargo/bin:$PATH"
SOURCE= OUT= NETVUE= EDITIONS="Open Standalone Steam" TESTS=1 WORK="$HOME/any360launcher-ci"
while [ $# -gt 0 ]; do
  case "$1" in
    --source) SOURCE="$2"; shift ;;
    --out) OUT="$2"; shift ;;
    --netvue) NETVUE="$2"; shift ;;
    --editions) EDITIONS="$2"; shift ;;
    --skip-tests) TESTS=0 ;;
    --work) WORK="$2"; shift ;;
    *) echo "unknown option $1" >&2; exit 2 ;;
  esac
  shift
done
[ -n "$SOURCE" ] && [ -n "$OUT" ] || { echo "usage: build-linux.sh --source <tar|folder> --out <folder> [...]" >&2; exit 2; }
SRC="$WORK/src"; LOGS="$OUT/logs"
mkdir -p "$OUT" "$LOGS" "$WORK"
step() { echo "== $* ($(date +%T))"; }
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
  else
    (cd "app/editions/$edition/shell" && run "tauri-$lower" npx --yes @tauri-apps/cli@2 build --config tauri.bundle.conf.json --bundles appimage,deb)
    cp "$CARGO_TARGET_DIR"/release/bundle/appimage/*.AppImage "$CARGO_TARGET_DIR"/release/bundle/deb/*.deb "$dest/"
  fi
  ls -la "$dest" | tail -n +2
done
step "done: $OUT"
