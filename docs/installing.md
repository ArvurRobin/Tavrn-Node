# Installing the Tavrn Node as a service

This is the manual way while Tavrn has no release yet. A later version installs itself.

First build the native program as described in the [readme](../README.md). The result is in the folder `publish`.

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

The service runs under its own account, which can write only to `/var/lib/tavrn-node`.

```shell
sudo useradd --system --no-create-home --shell /usr/sbin/nologin tavrn-node
sudo mkdir -p /opt/tavrn-node
sudo cp -r publish/. /opt/tavrn-node/
sudo cp deploy/linux/tavrn-node.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now tavrn-node
```

| Task | Command |
| --- | --- |
| See whether it runs | `systemctl status tavrn-node` |
| Read the technical log | `journalctl -u tavrn-node`, or the files in `/var/lib/tavrn-node/logs` |
| Stop it | `sudo systemctl stop tavrn-node` |
| Remove the service | `sudo systemctl disable --now tavrn-node`, then delete the service file and `/opt/tavrn-node` |

After a crash the service starts again by itself. If something needs your attention first, for example a wrong value
in `settings.json`, it stays stopped and the log says why. Start it again with `sudo systemctl start tavrn-node`.

Removing the service keeps the data in `/var/lib/tavrn-node`.

## Windows

> **Not tested yet.** These steps follow Microsoft's documentation, but nobody has run them with the Tavrn Node so
> far.

The Node needs the
[Visual C++ Redistributable](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) (x64) by Microsoft.
Most machines already have it, a fresh Windows Server may not.

Run these commands in a terminal opened as administrator, from the folder that contains `publish`. The service runs
under the built-in account "Local Service", which has few rights. Only that account and administrators get access
to the data folder.

```bat
xcopy /e /i publish "C:\Program Files\Tavrn Node"
mkdir "C:\ProgramData\Tavrn\tavrn-node"
icacls "C:\ProgramData\Tavrn\tavrn-node" /inheritance:r /grant "NT AUTHORITY\LocalService:(OI)(CI)F" /grant "BUILTIN\Administrators:(OI)(CI)F"
sc.exe create "Tavrn Node" binPath= "\"C:\Program Files\Tavrn Node\Tavrn.Node.exe\"" start= auto obj= "NT AUTHORITY\LocalService"
sc.exe start "Tavrn Node"
```

Stop it with `sc.exe stop "Tavrn Node"` and remove it with `sc.exe delete "Tavrn Node"`. The data stays in
`C:\ProgramData\Tavrn\tavrn-node`.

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
