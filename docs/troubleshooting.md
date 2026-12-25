# Troubleshooting

**Latest result** on the Downloads Sync page lists warnings, conflicts, and failed downloads of the last run. Emby's server log has the full error under the name *Emby Downloads Sync*.

## A device is not in the list

Emby lists a device once an app that supports downloads has signed in on it. Sign in again on the device, then select **Refresh**. A device marked *not available* is used by a saved route, but Emby no longer offers it for downloads.

## Nothing is created

Check these in order:

1. The status at the top of the page mentions **Dry run**: turn it off in the plugin settings.
2. The route says *paused* or *dry run*: change that in the route.
3. **Latest result** counts the downloads as already present or filtered out: preview the route with a looser [matching rule or filter](routes.md).
4. The scheduled task **Synchronize download jobs** has not run yet, or is disabled in Emby.

## "Emby rejected the API key"

The key was deleted, or was not copied completely. Create a new key under **Advanced > API Keys** and save it in the plugin settings.

## The same conflict is reported on every run

The target has the content with other settings, and the plugin does not replace it. Delete the target's download if you want the source's version, choose a less strict matching rule, or let the route create variants.

## After updating from version 0.4.1 or older

**Replace the API key.** In those versions, every user who could sign in to Emby could also open the plugin's settings page and read the administrator key. Update the plugin first, then create a new key under **Advanced > API Keys**, save it in the plugin settings, and delete the old key.

**Remove unexpected "Latest" downloads.** Older versions copied an ordinary film or episode as an automatic *Latest* download for all libraries, which can fill a device. Newer versions copy it correctly but do not remove the old jobs:

1. Pause routes that copy *from* an affected device. Otherwise they spread these jobs further.
2. In Emby, open **Devices > Downloads** and delete the *Latest* downloads you did not request.
3. Preview the routes, then activate them again.

Older versions could also add a duplicate on every run when a route created variants. Delete the extra downloads in the same place.

## Settings or routes are empty after a restart

If a data file cannot be read, the plugin renames it to `<name>.corrupt-<time>`, logs an error, and starts with defaults. Dry run is on in that state, so no downloads are created. The settings are in `plugins/configurations/EmbyDownloadsSync.json`; routes and history are in `plugins/EmbyDownloadsSync/` in Emby's data directory. To restore a file, stop Emby, repair the renamed copy, and give it its original name.
