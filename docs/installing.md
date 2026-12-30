# Installing the Tavrn Node as a service

This is the manual way while Tavrn has no release yet. A later version installs itself.

First build the native program as described in the [readme](../README.md). The result is in the folder `publish`.

The Node listens on port 8080 until you change `port` in the file `settings.json` in its data folder. It has no
HTTPS and no accounts yet, so do not open the port to the internet.

On each start, the Node shows a new setup code in its console and writes it to `setup-code.txt` in its data folder. The
setup page that will ask for it does not exist yet.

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
