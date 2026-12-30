# Installing the Tavrn Server as a service

This is the manual way while Tavrn has no release yet. A later version installs itself.

First build the native program as described in the [readme](../README.md). The result is in the folder `publish`.

The Server listens on port 8080 until you change `port` in the file `settings.json` in its data folder. It has no
HTTPS and no accounts yet, so do not open the port to the internet.

## Linux

The service runs under its own account, which can write only to `/var/lib/tavrn-server`.

```shell
sudo useradd --system --no-create-home --shell /usr/sbin/nologin tavrn-server
sudo mkdir -p /opt/tavrn-server
sudo cp -r publish/. /opt/tavrn-server/
sudo cp deploy/linux/tavrn-server.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now tavrn-server
```

| Task | Command |
| --- | --- |
| See whether it runs | `systemctl status tavrn-server` |
| Read the technical log | `journalctl -u tavrn-server`, or the files in `/var/lib/tavrn-server/logs` |
| Stop it | `sudo systemctl stop tavrn-server` |
| Remove the service | `sudo systemctl disable --now tavrn-server`, then delete the service file and `/opt/tavrn-server` |

After a crash the service starts again by itself. If something needs your attention first, for example a wrong value
in `settings.json`, it stays stopped and the log says why. Start it again with `sudo systemctl start tavrn-server`.

Removing the service keeps the data in `/var/lib/tavrn-server`.

## Windows

> **Not tested yet.** These steps follow Microsoft's documentation, but nobody has run them with the Tavrn Server so
> far.

Run these commands in a terminal opened as administrator, from the folder that contains `publish`. The service runs
under the built-in account "Local Service", which has few rights. Only that account and administrators get access
to the data folder.

```bat
xcopy /e /i publish "C:\Program Files\Tavrn Server"
mkdir "C:\ProgramData\Tavrn\tavrn-server"
icacls "C:\ProgramData\Tavrn\tavrn-server" /inheritance:r /grant "NT AUTHORITY\LocalService:(OI)(CI)F" /grant "BUILTIN\Administrators:(OI)(CI)F"
sc.exe create "Tavrn Server" binPath= "\"C:\Program Files\Tavrn Server\Tavrn.Server.exe\"" start= auto obj= "NT AUTHORITY\LocalService"
sc.exe start "Tavrn Server"
```

Stop it with `sc.exe stop "Tavrn Server"` and remove it with `sc.exe delete "Tavrn Server"`. The data stays in
`C:\ProgramData\Tavrn\tavrn-server`.
