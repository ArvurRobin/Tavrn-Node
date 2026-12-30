# Tavrn-Server

Tavrn is a self-hosted, decentralized, open-source chat platform. The Tavrn Server hosts one community: its accounts,
channels, messages and voice chat. It works on its own and can optionally join a Network through a
[Network Coordinator](https://github.com/ArvurRobin/Tavrn-Network-Coordinator).

**Status:** early. The program frame exists: settings, database, technical log, service and a web server with a
placeholder page. There are no chat features yet.

## Build

You need:

- [Git](https://git-scm.com)
- The [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- For the native build, a C compiler: on Ubuntu and Debian the packages `clang` and `zlib1g-dev`, on Windows the
  workload "Desktop development with C++" of Visual Studio

Get the code together with [Tavrn-Core](https://github.com/ArvurRobin/Tavrn-Core), which lies in the folder `core`:

```shell
git clone --recurse-submodules https://github.com/ArvurRobin/Tavrn-Server.git
cd Tavrn-Server
```

Start the program while developing. It keeps its settings, database and logs in the folder you name, and stops with
Ctrl+C:

```shell
dotnet run --project src/Tavrn.Server -- --data-folder data
```

Then open http://localhost:8080 in a browser. The port can be changed in `settings.json` in the data folder, and
http://localhost:8080/health tells whether the Server is healthy.

Without `--data-folder`, the Server uses `/var/lib/tavrn-server` on Linux and `C:\ProgramData\Tavrn\tavrn-server` on
Windows.

Run the tests:

```shell
dotnet test
```

Build the native program into the folder `publish`:

```shell
dotnet publish src/Tavrn.Server --output publish
```

To run the Server as a system service, see [Installing the Tavrn Server as a service](docs/installing.md).

If the folder `core` is empty, run `git submodule update --init`.

## Rules for the code

The build stops when code breaks a rule on formatting, naming or forbidden calls. This command repairs the formatting:

```shell
dotnet format
```

The rules come from Tavrn-Core. `.editorconfig` is a copy of `core/.editorconfig` and must stay the same.

## Licence

Tavrn is free software under the [AGPL-3.0](LICENSE). Whoever offers a modified version to others, also as a hosted
service, must publish their changes.

An [extra permission for the App Store](LICENSE-EXCEPTION.md) is planned. It is still a draft, and contributions from
others can only be accepted once it is final.

## Security

Please report security holes [privately](SECURITY.md).
