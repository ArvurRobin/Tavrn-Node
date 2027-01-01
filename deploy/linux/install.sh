#!/bin/sh
# Installs the Tavrn Node as a service, or replaces an installed one with this version. Run it as root in the unpacked
# package:
#
#   sudo ./install.sh
#
# The data in /var/lib/tavrn-node stays as it is. Everything that this script does is also described in
# docs/installing.md.

set -eu

service=tavrn-node
program_folder=/opt/tavrn-node
data_folder=/var/lib/tavrn-node
unit=/etc/systemd/system/$service.service

fail()
{
  echo "$1" >&2
  exit 1
}

[ "$(id -u)" -eq 0 ] || fail "Run this as root: sudo ./install.sh"
[ -d /run/systemd/system ] || fail "This script needs systemd. Without it, start ./Tavrn.Node yourself."

package=$(cd "$(dirname "$0")" && pwd)
[ -f "$package/Tavrn.Node" ] || fail "Tavrn.Node is missing. Unpack the whole package first."
[ "$package" != "$program_folder" ] || fail "Unpack the package into another folder than $program_folder."
"$package/Tavrn.Node" --help > /dev/null 2>&1 || [ $? -eq 2 ] \
  || fail "This package does not run on this machine. Is it the right one for the processor?"

if ! id "$service" > /dev/null 2>&1
then
  useradd --system --no-create-home --home-dir "$data_folder" --shell /usr/sbin/nologin "$service"
fi

# Copied completely before the old version stops, so that a full disk breaks nothing. The Node may not change its own
# files here. Updates go into its data folder.
rm -rf "$program_folder.new"
mkdir "$program_folder.new"
cp -r "$package/." "$program_folder.new/"
chown -R root:root "$program_folder.new"
chmod -R u=rwX,go=rX "$program_folder.new"

if systemctl is-active --quiet "$service"
then
  echo "Stopping the running Node ..."
  systemctl stop "$service"
fi

rm -rf "$program_folder"
mv "$program_folder.new" "$program_folder"
install -m 644 "$program_folder/tavrn-node.service" "$unit"
systemctl daemon-reload
systemctl enable --quiet "$service"
systemctl restart "$service" || fail "The Node does not start. 'journalctl -u $service' says why."

port=$(sed -n 's/.*"port"[^0-9]*\([0-9]*\).*/\1/p' "$data_folder/settings.json")
echo "The Tavrn Node runs. Open it in a browser: http://localhost:${port:-8080}"
if [ -f "$data_folder/setup-code.txt" ]
then
  echo "Your setup code: $(cat "$data_folder/setup-code.txt")"
fi
