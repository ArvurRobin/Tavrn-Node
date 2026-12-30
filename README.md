# Tavrn-Server

Tavrn is a self-hosted, decentralized, open-source chat platform. The Tavrn Server hosts one community: its accounts,
channels, messages and voice chat. It works on its own and can optionally join a Network through a
[Network Coordinator](https://github.com/ArvurRobin/Tavrn-Network-Coordinator).

**Status:** just started. The program builds and starts, but has no features yet.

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

Start the program while developing:

```shell
dotnet run --project src/Tavrn.Server
```

Build the native program into the folder `publish`:

```shell
dotnet publish src/Tavrn.Server --output publish
```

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
