# Installing the Tavrn Node

There is no release yet. Until then, build a package yourself, on the system on which it should run:

```shell
dotnet publish src/Tavrn.Node --output publish
scripts/package.sh publish 0.1.0 linux-x64 packages
```

On Windows, run the second line in Git Bash, with `win-x64`.

The Node listens on port 8080 until you change `port` in the file `settings.json` in its data folder. It has no
HTTPS yet, so do not open the port to the internet.

## Setting it up

Open the address of the Node in a browser and follow the setup page. It asks for the setup code, which the Node shows in
its console and writes to `setup-code.txt` in its data folder. Each start makes a new code until the setup is done.

The setup also asks for your contact and the rules of your Node. They appear on the public page `/legal`, together with
a privacy notice. You can leave them empty, but open sign-up is possible only once the page is complete.

The setup also asks how people get an account: by invitation, only from you, or by open sign-up at `/sign-up/`. With
open sign-up, you can choose to approve each account.

After the setup, log in at `/login/` and open "Manage this Node". There you can change these choices, create
invitations and approve accounts. You can also change how many connections one IP address can hold at once, which is 50
at first.

A deleted account stays in an archive for 30 days, in which its owner can restore it by logging in, or you at the
owner's request. Accounts that nobody uses for 24 months are deleted the same way. You can change this number. People
with an email address are told 30 days before, if you have set up a mail server.

Without HTTPS, the setup and the login only work from the same machine, a home network or a VPN. If the Node runs on a
rented server, use SSH to reach it as if it ran on your own computer, then open http://localhost:8080 there:

```shell
ssh -L 8080:localhost:8080 you@your-server
```

If your VPN uses other addresses than home networks do, name them in `settings.json`, for example
`"vpnNetworks": ["100.64.0.0/10"]`. Name only networks in which you trust everyone.

A proxy in front of the Node, such as nginx, is not supported yet. The setup, the sign-up and the login refuse requests
that come through one.

## Linux

It needs a 64-bit Linux with systemd that is not older than Ubuntu 22.04 or Debian 12. Unpack the package and run its
script:

```shell
tar xzf tavrn-node-0.1.0-linux-x64.tar.gz
cd tavrn-node
sudo ./install.sh
```

It copies the program to `/opt/tavrn-node`, creates the account `tavrn-node` and starts the service, now and with every
start of the machine. The account can write only to `/var/lib/tavrn-node`. At the end, it shows the setup code. To
replace the program with another version by hand, run the script of that version.

| Task | Command |
| --- | --- |
| See whether it runs | `systemctl status tavrn-node` |
| Read the technical log | `journalctl -u tavrn-node`, or the files in `/var/lib/tavrn-node/logs` |
| Stop it | `sudo systemctl stop tavrn-node` |
| Remove the service | `sudo systemctl disable --now tavrn-node`, then delete the service file in `/etc/systemd/system` and `/opt/tavrn-node` |

After a crash the service starts again by itself. If something needs your attention first, for example a wrong value
in `settings.json`, it stays stopped and the log says why. Start it again with `sudo systemctl start tavrn-node`.

Removing the service keeps the data in `/var/lib/tavrn-node`.

## Windows

Unpack the package, for example with `tar -xzf` in a terminal. Then run its script in a PowerShell window opened as
administrator:

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

It copies the program to `C:\Program Files\Tavrn Node` and creates the service "Tavrn Node", which starts with Windows and
after a crash. The service runs under the built-in account "Local Service", which has few rights. Only that account and
administrators get access to the data in `C:\ProgramData\Tavrn\tavrn-node`. The package contains the file of Microsoft's
Visual C++ Redistributable that the Node needs.

Stop it with `sc.exe stop "Tavrn Node"` and remove it with `sc.exe delete "Tavrn Node"`. The data stays.

## Files

What people send and add to Servers is in the folder `files` in the data folder. It can become large: each Server may
store 5 GB at first. You can change that under "Manage this Node". The Node always leaves 1 GB of the disk free for
messages and everything else. Once less is free, it refuses files, and "Manage this Node" says so.

Do not change or delete anything in this folder yourself. The names of the files there say nothing about their content.

## Backups

Every night at 3 o'clock, the Node saves itself with all its Servers into one encrypted file, and tests whether that
file works. The files that people have sent are encrypted one by one into the folder `tavrn-node-files` beside it. All
backups share this folder, so each file is only copied once. It keeps the newest backup of each of the last 7 days, and one for each of the 4 weeks before. All of that
can be changed under "Manage this Node", where you can also start a backup.

The backups are in the folder `backups` in the data folder. There, they help against mistakes, but not against a broken
disk. So choose a folder on another disk, or copy **the whole folder** to another machine regularly. Besides the backups,
it contains the folder `tavrn-node-files` and the file `tavrn-node.tavrn-deletions`. This list remembers what people have deleted since, so that it does not come back with an
old backup. The files are encrypted, so the other machine cannot read them.

On Linux, first allow the service to write into another folder. Run `sudo systemctl edit tavrn-node` and enter the
following, then restart the service. The folder must belong to the account `tavrn-node`.

```ini
[Service]
ReadWritePaths=/mnt/backups
```

On Windows, give the account "Local Service" the right to change the folder.

**Keep the recovery file and its password in a safe place.** You got it during the setup, and can create a new one under
"Manage this Node". On another machine, nothing else can open the backups.

## Restoring a backup

Stop the service and run the command as the account of the service. On the same machine, that is all:

```shell
sudo systemctl stop tavrn-node
sudo -u tavrn-node /opt/tavrn-node/Tavrn.Node restore /var/lib/tavrn-node/backups/tavrn-node-20270115T020000Z.tavrn-backup
sudo systemctl start tavrn-node
```

On another machine, install the Node there, stop it, and copy the backup, the folder `tavrn-node-files`, the list of
deletions and the recovery file to it. The first three must be in the same folder, and the account `tavrn-node` must be
able to read all of them. Then add the recovery file:

```shell
sudo -u tavrn-node /opt/tavrn-node/Tavrn.Node restore <backup> --recovery-file <recovery file>
```

On Windows, run the command in a terminal opened as administrator, beginning with
`"C:\Program Files\Tavrn Node\Tavrn.Node.exe" restore`.

Everything is as it was at the time of the backup, except for what people have deleted since. Everybody has to log in
again. What was there before is kept in a folder whose name begins with `replaced-`, until you delete it.

## Moving to another machine

Unlike a backup, this takes along everything up to the last moment, and nobody has to log in again:

1. Install the Node on the new machine and stop it there.
2. Stop the Node on the old machine, and write it into one file. Choose a password for it:
   ```shell
   sudo systemctl stop tavrn-node
   sudo -u tavrn-node /opt/tavrn-node/Tavrn.Node move /var/lib/tavrn-node/node.transfer
   ```
3. Copy the file to the new machine, run `Tavrn.Node restore node.transfer` there the same way, and start the service.

The old Node does not start any more, because two copies of the same Node would confuse every app. Once the new one
works, delete the file and the old data folder. The file contains the keys of the Node, so nobody else may get it.

## Updates

Once a day, the Node looks for a new version at GitHub, which sees the IP address of the Node then. It tells you under
"Manage this Node" and by email, and you start the installation with one click. You can also let the Node install new
versions by itself at a chosen hour, or switch the whole thing off there. To look at another address, change
`updateAddress` in `settings.json`. With an empty address, the Node never looks.

The Node only installs versions that are signed with the key of Tavrn. Before, it makes a backup. Then it starts the new
version and lets nobody in until that works. If it does not, the Node returns to the old version with the old data by
itself, and tells you.

## Locked out

If a Node Admin has lost the password, the phone and all backup codes, another Node Admin can reset the login under
"Manage this Node". If there is no other, run this on the machine of the Node, which can keep running. On Linux:

```shell
sudo -u tavrn-node /opt/tavrn-node/Tavrn.Node reset-node-admin
```

On Windows, in a terminal opened as administrator:

```bat
"C:\Program Files\Tavrn Node\Tavrn.Node.exe" reset-node-admin
```

It ends the old login at once, logs out all devices and shows a link for choosing a new password and authenticator. The
link works once, within an hour. If there are several Node Admins, add the username at the end. If your Node uses
another data folder, add `--data-folder` and its path.

The link begins with `http://localhost`, so open it on the machine itself, or from your own computer through SSH as
described under "Setting it up".
