#!/usr/bin/env bash
# Signs a release folder with GPG: SHA256SUMS of every file, a detached ASCII signature (.asc) of each file and of
# SHA256SUMS, and the public key beside them (any360-launcher-signing-key.asc), so anyone can check what they got:
#
#   gpg --import any360-launcher-signing-key.asc
#   gpg --verify SHA256SUMS.asc SHA256SUMS && sha256sum -c SHA256SUMS
#   gpg --verify <file>.asc <file>
#
# Run it in a terminal (gpg asks for the key's passphrase through pinentry; its agent keeps it for the run):
#   tools/ci/sign-release.sh <release folder> [key id or email]
# Without a key: create one first (your name or project and an email, a passphrase you choose):
#   gpg --quick-generate-key "Any360 Launcher releases <you@example.com>" ed25519 sign 3y
# The launcher's self-update (app/plugins/LauncherUpdate) trusts only the key compiled into ReleaseKey.cs
# (1811C0DEF11FC4A3D25D58D69A5071678D0C90AD): a release signed with another key is offered to nobody.
set -euo pipefail
DIR="${1:?release folder}"
KEY="${2:-}"
cd "$DIR"
if [ -z "$KEY" ]; then
  KEY="$(gpg --list-secret-keys --with-colons | awk -F: '/^sec/ {print $5; exit}')"
  [ -n "$KEY" ] || { echo "no GPG secret key: create one first (see the header of this script)" >&2; exit 1; }
fi
echo "Signing with $(gpg --list-secret-keys --keyid-format long "$KEY" | sed -n 2p | tr -s ' ')"
export GPG_TTY="$(tty)"
rm -f SHA256SUMS SHA256SUMS.asc ./*.asc any360-launcher-signing-key.asc
files=()
for f in *; do [ -f "$f" ] && files+=("$f"); done
[ "${#files[@]}" -gt 0 ] || { echo "nothing to sign in $DIR" >&2; exit 1; }
sha256sum -- "${files[@]}" > SHA256SUMS
for f in "${files[@]}" SHA256SUMS; do
  gpg --yes --local-user "$KEY" --armor --detach-sign --output "$f.asc" -- "$f"
  gpg --verify "$f.asc" "$f" 2>/dev/null && echo "signed $f"
done
gpg --armor --export "$KEY" > any360-launcher-signing-key.asc
fpr="$(gpg --with-colons --fingerprint "$KEY" | awk -F: '/^fpr/ {print $10; exit}')"
[ "$fpr" = 1811C0DEF11FC4A3D25D58D69A5071678D0C90AD ] || echo "WARNING: $fpr is not the key the launcher's self-update trusts (ReleaseKey.cs)" >&2
echo "Public key: any360-launcher-signing-key.asc ($(gpg --with-colons --fingerprint "$KEY" | awk -F: '/^fpr/ {print $10; exit}'))"
