#!/usr/bin/env bash
# Packs the published native program the way a release offers it.
#
#   scripts/package.sh <published folder> <version> <system> <target folder>
#
# For example: scripts/package.sh publish 1.4.0 linux-x64 packages
# The result is packages/tavrn-node-1.4.0-linux-x64.tar.gz. Installed Nodes update themselves with the same file, so the
# names in it must not change.

set -euo pipefail

published=$1
version=$2
system=$3
target=$4

cd "$(dirname "$0")/.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/tavrn-node" "$target"

# Everything except for what only developers need.
cp -r "$published/." "$work/tavrn-node/"
find "$work/tavrn-node" -maxdepth 1 \( -name '*.pdb' -o -name '*.dbg' -o -name '*.xml' \) -delete
cp LICENSE "$work/tavrn-node/"

case $system in
  linux-*)
    cp deploy/linux/install.sh deploy/linux/tavrn-node.service "$work/tavrn-node/"
    chmod 755 "$work/tavrn-node/install.sh"
    ;;
  win-*)
    cp deploy/windows/install.ps1 "$work/tavrn-node/"

    # The library for passwords needs this file of Microsoft's Visual C++ Redistributable, which a fresh Windows Server
    # does not have. Microsoft allows programs to bring it along in their own folder. So the Node needs no other
    # installer, and later versions bring a newer one by themselves.
    redist=$(ls -d "/c/Program Files"*"/Microsoft Visual Studio/"*/*/VC/Redist/MSVC/*/x64/Microsoft.VC*.CRT | sort | tail -n 1)
    cp "$redist/vcruntime140.dll" "$work/tavrn-node/"
    ;;
  *)
    echo "Unknown system '$system'." >&2
    exit 1
    ;;
esac

# Sorted and without the names of the builder, so that two builds can be compared.
file="$target/tavrn-node-$version-$system.tar.gz"
tar --create --gzip --file "$file" --directory "$work" \
  --sort=name --owner=0 --group=0 --numeric-owner --format=ustar tavrn-node
echo "$file"
