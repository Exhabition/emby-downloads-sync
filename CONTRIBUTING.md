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

## Releases

Release Please keeps a release PR open with the next version and changelog. Merging it publishes the release:

1. In the release PR, select **Approve workflows to run** and wait for CI. GitHub holds back workflows on PRs that a workflow opened.
2. Merge the PR. Release Please creates the tag and a draft release.
3. The `Release Please` workflow builds and tests the tag, attaches the files and their build provenance, and publishes the draft.

If step 3 fails for a temporary reason, re-run the failed jobs. If the code is at fault, delete the draft release, keep the tag, and merge a fix. The next release PR then contains the fix as a new version.

Until version 1.0.0, a breaking change raises the minor version.

## Rules

- Keep route and matching logic in Core, without Emby types.
- Test changes to identity, conflicts, overrides, or limits at their boundaries, and include a second run that creates nothing.
- If a change depends on how Emby responds, extend `verify.sh`. Unit tests with a fake gateway cannot show that an assumption about Emby is wrong.
- Never log API keys, write to Emby's database, or delete download jobs that the plugin did not create.

## Commits

Write every commit as a [Conventional Commit](https://www.conventionalcommits.org) such as `feat: ...` or `fix: ...`. PRs are merged by rebasing, so each commit reaches `main` unchanged, and Release Please derives the version and the changelog from them. Do not edit `CHANGELOG.md`.

Fold corrections into the commit they belong to before merging, or they get their own changelog entry. `./scripts/check-commits.sh origin/main` runs the same check as CI.
