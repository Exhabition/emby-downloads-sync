# Architecture

## Components

`EmbyDownloadsSync.Core` decides what to copy. It contains the domain model and the planner, and has no reference to Emby, so its rules can be tested without a server.

`EmbyDownloadsSync.Plugin` connects Core to Emby:

| Part | Responsibility |
| --- | --- |
| `Services/SynchronizationService` | Selects routes, runs the planner, creates jobs, and records the result. Allows one run at a time. |
| `Services/SyncJobGateway` | Reads and creates download jobs over HTTP. |
| `Services/DeviceCatalog`, `UserCatalog` | Read devices and users through the plugin SDK. |
| `Persistence`, `Configuration` | Store routes, run history, and settings as JSON files. |
| `UI`, `Api`, `Tasks` | The dashboard, the HTTP API, and the scheduled task. All three call `SynchronizationService`. |

The release build merges both assemblies into one DLL, because Emby loads plugins from single files.

## Planning a run

1. Read the devices and all download jobs once. This snapshot does not change during the run, so a job created over one connection cannot trigger another. Routes that form a cycle stay predictable.
2. Take the routes in order, with dry-run routes last. A job planned by a dry run is never created and must not displace the same job in another route.
3. Validate the route and expand its direction into connections. Connections to unknown devices are skipped with a warning.
4. Filter the source jobs and apply the route's overrides.
5. Group sources that offer the same content and pick one according to the conflict policy.
6. Compare the result with the target's jobs, with jobs from earlier runs, and with what earlier routes already planned.
7. Apply the creation limit to what is left.

Every decision becomes a `PlanAction` with a reason. A preview stops here. Otherwise the service creates the planned jobs one at a time.

Target jobs are indexed by identity, so planning time grows with the number of jobs, not with its square.

## Identity

`JobIdentity` turns a job into a key for comparison. Content is the sorted set of requested item IDs, or the category and parent for automatic downloads. The stricter match modes add the user, the name, or all download settings. The name is not part of the exact identity because Emby assigns it.

## What the plugin relies on in Emby

The plugin SDK has no access to download jobs. The gateway therefore calls `/Sync/Jobs` on the address the server reports for itself, with the administrator key from the settings. The following behavior was observed on Emby 4.9.5.0, and [verify.sh](../tests/EmbyDownloadsSync.EmbyIntegration/verify.sh) covers the parts that a basic copy depends on:

- Emby omits `Category` for jobs that request specific items. If a request contains both, Emby drops the items.
- A request for several items creates one job per item, and the response only contains the first.
- Emby adjusts some settings without an error and accepts unknown target devices and exact duplicates.
- A request that selects nothing is answered with 204 and creates no job.
- Plugin services must return `Task<object>`. Emby answers 204 for other asynchronous result types.
- Emby shows plugin pages to every signed-in user, unless the page controller implements `IPluginPageSecurity`.
- The web client sends the item ID of a list button as `ItemId` and the complete form as `Data`. It ignores `IsAdvanced`, and inserts list titles and option names as HTML.

## Safety

- The plugin only creates jobs. Reconciliation mode `ManagedExact` is reserved for removing jobs the plugin created itself, and currently behaves like `CreateOnly`.
- The plugin records the ID and requested settings of every job it creates. This prevents duplicates when Emby stored the job with other settings. Records of deleted jobs are dropped, except for routes that must not create them again.
- Reads are retried after a temporary failure. Creating a job is attempted once, because a request that timed out may have succeeded.
- Pages and API endpoints are limited to administrators. The settings page contains the administrator key, so this also protects the server.
- Users choose their own device names, so the dashboard removes markup from every name it shows.
- The key is sent without following redirects or using a proxy, and is not logged.
- Files are replaced atomically. An unreadable file is set aside, not overwritten.
