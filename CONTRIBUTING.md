# Contributing

You need the .NET SDK from [global.json](global.json). The integration test also needs Docker or Podman, `curl`, and `jq`.

## Build and test

```bash
dotnet restore EmbyDownloadsSync.sln
dotnet format EmbyDownloadsSync.sln --no-restore
dotnet build EmbyDownloadsSync.sln --configuration Release --no-restore
dotnet test EmbyDownloadsSync.sln --configuration Release --no-build
./scripts/smoke-deploy.sh        # loads the merged DLL on its own
./scripts/emby-local.sh test     # copies downloads on a temporary Emby server
./scripts/emby-local.sh down
```

To try the plugin in a browser, run `./scripts/emby-local.sh up` and open <http://localhost:18097>. The server keeps its state in `tests/EmbyDownloadsSync.EmbyIntegration/.state/config`. Run the script without arguments for its options.

`./scripts/package.sh` puts the release files in `dist/`.

## Rules

- Keep route and matching logic in Core, without Emby types.
- Test changes to identity, conflicts, overrides, or limits at their boundaries, and include a second run that creates nothing.
- If a change depends on how Emby responds, extend `verify.sh`. Unit tests with a fake gateway cannot show that an assumption about Emby is wrong.
- Never log API keys, write to Emby's database, or delete download jobs that the plugin did not create.

Use [Conventional Commits](https://www.conventionalcommits.org) such as `feat:` and `fix:`. Release Please derives versions and the changelog from them, so do not edit `CHANGELOG.md`.
