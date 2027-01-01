#!/usr/bin/env bash
# Tests real updates of the native program: one that works, and one that is broken and has to be undone.
#
#   scripts/test-update.sh <system>
#
# For example: scripts/test-update.sh linux-x64
# It creates a key that is thrown away afterwards, and three versions that trust it. The test itself is
# tests/Tavrn.Node.Tests/Updates/RealUpdateTests.cs.

set -euo pipefail

system=$1
cd "$(dirname "$0")/.."
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

password=only-for-this-test
tool=(dotnet run --project core/tools/Tavrn.ReleaseTool --)
public_key=$(printf '%s\n%s\n' "$password" "$password" | "${tool[@]}" create-key "$work/key.json" | tail -n 1 | tr -d '\r')

publish()
{
  dotnet publish src/Tavrn.Node --output "$work/$1" "-p:Version=$1" "-p:ReleasePublicKeys=$public_key"
}

offer()
{
  scripts/package.sh "$work/$1" "$1" "$system" "$work/releases/$1"
  echo "$password" | "${tool[@]}" sign "$work/releases/$1" --program tavrn-node --version "$1" --key "$work/key.json"
}

publish 8.0.0
publish 9.0.0
offer 9.0.0

# Without the library for the database, this version starts and then fails.
cp -r "$work/9.0.0" "$work/9.1.0"
rm "$work/9.1.0/"*e_sqlite3*
offer 9.1.0

# Windows programs do not know paths like /tmp.
releases=$work/releases
program=$work/8.0.0/Tavrn.Node
if command -v cygpath > /dev/null
then
  releases=$(cygpath --windows "$releases")
  program=$(cygpath --windows "$program")
fi

TAVRN_TEST_RELEASES=$releases TAVRN_NODE_PROGRAM=$program \
  dotnet test --project tests/Tavrn.Node.Tests --configuration Release --no-build --timeout 5m \
  -- --filter-class '*.RealUpdateTests'
