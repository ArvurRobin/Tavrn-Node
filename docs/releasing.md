# Releasing the Tavrn Node

Installed Nodes only accept versions that are signed with the release key. Whoever has this key and its password can
bring any program onto every Tavrn Node. So it never lies on a machine that is connected to the internet, and never at
GitHub.

## Creating the key, only once

Do this on a computer without an internet connection, for example one started from a USB stick. It needs the
[release tool](../core/tools/Tavrn.ReleaseTool), which you can build before on another computer:

```shell
dotnet publish core/tools/Tavrn.ReleaseTool --self-contained --output release-tool
```

Copy the folder `release-tool` to the computer and run:

```shell
release-tool/Tavrn.ReleaseTool create-key tavrn-release-key.json
```

Keep the file on two USB sticks in two safe places, and the password somewhere else. Nobody can replace a lost key:
every Node would have to be updated by hand.

The tool shows the public half of the key. Everybody may know it. It belongs into `ReleasePublicKeys` in
[Tavrn.Node.csproj](../src/Tavrn.Node/Tavrn.Node.csproj). Nodes built before that cannot update themselves.

## Publishing a version

1. Create a tag like `v1.4.0` on `main` and push it. GitHub then builds the packages for Linux and Windows and puts them
   into a draft that nobody else sees.
2. Download the packages from the draft into an empty folder, and copy the folder to the computer with the key.
3. Sign them:
   ```shell
   release-tool/Tavrn.ReleaseTool sign packages --program tavrn-node --version 1.4.0 --key tavrn-release-key.json
   ```
4. Add the two new files `release.json` and `release.json.sig` to the draft, describe what is new, and publish it as the
   latest release.

Nodes find the version within a day.

## Changing the key

`ReleasePublicKeys` can hold several keys, separated by `;`. First publish a version that knows the old and the new key,
signed with the old one. Later versions can then be signed with the new one. A Node that has missed the version in
between has to be updated by hand.
