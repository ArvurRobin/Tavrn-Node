#!/usr/bin/env bash
# Installs a package as a real service on this Linux machine, uses it and removes it again. Only for machines that are
# thrown away afterwards, such as those of GitHub.
#
#   scripts/test-install.sh <package>

set -euo pipefail

package=$1
program=/opt/tavrn-node/Tavrn.Node
data=/var/lib/tavrn-node
work=$(mktemp -d)

check()
{
  curl --silent --show-error --fail --noproxy '*' --retry 20 --retry-delay 1 --retry-all-errors \
    http://localhost:8080/health
  echo
}

refuse()
{
  echo "$1" >&2
  exit 1
}

tar --extract --gzip --file "$package" --directory "$work"
sudo "$work/tavrn-node/install.sh"
check

echo "The Node runs under its own account, and only that account can read its data."
[ "$(ps -o user= -C Tavrn.Node | sort -u)" = tavrn-node ]
[ "$(sudo stat -c %a "$data")" = 700 ]

echo "After a crash, systemd starts it again."
sudo systemctl kill --signal=KILL --kill-whom=all tavrn-node
sleep 7
check

echo "Installing it a second time keeps the data."
before=$(sudo sha256sum "$data/node.key")
sudo "$work/tavrn-node/install.sh"
check
[ "$(sudo sha256sum "$data/node.key")" = "$before" ]

echo "It moves into one file and back."
sudo systemctl stop tavrn-node
move=$data/node.transfer
printf 'only-for-this-test\nonly-for-this-test\n' | sudo -u tavrn-node "$program" move "$move"
if sudo -u tavrn-node "$program"
then
  refuse "After the move, the Node must not start here."
fi

echo only-for-this-test | sudo -u tavrn-node "$program" restore "$move"
sudo systemctl start tavrn-node
check
[ "$(sudo sha256sum "$data/node.key")" = "$before" ]

echo "It stops cleanly."
sudo systemctl stop tavrn-node
[ "$(systemctl show --property=Result --value tavrn-node)" = success ]
if pgrep -x Tavrn.Node
then
  refuse "A process of the Node is still there."
fi

sudo journalctl --unit tavrn-node --no-pager | tail -n 30
