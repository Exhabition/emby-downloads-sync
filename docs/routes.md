# Routes

A route copies download jobs from source devices to target devices. Everything beyond the devices and the direction is under **Show advanced settings** on the Downloads Sync page.

## Direction

| Direction | Connections |
| --- | --- |
| One way | Every device under **from** copies to every device under **to**. |
| Both ways between two devices | Each of the two devices copies to the other. |
| Between all selected devices | Every selected device copies to all others. |
| Custom connections | Only the connections you list, one per line, such as `Phone > Tablet`. |

A run looks at the jobs that existed when it started. With several connections in a chain, a new download therefore moves one step per run: `Phone > Tablet` and `Tablet > TV` bring it to the TV in the second run.

## When a download already exists

**A download already exists when the target has the** decides which properties are compared:

| Choice | Compared |
| --- | --- |
| Same content | Requested items. For automatic downloads such as *Latest*: the category and library. |
| Same content and user | The above, and the Emby user. |
| Same content and name | The above, and the job name. |
| Same content, user, and download settings | Everything except the name, status, progress, and dates. This is the default. |

If the target has the same content but the comparison fails, the download is a **conflict**. The same setting also decides which source wins when two sources offer the same content with different settings:

| Choice | Target already has the content | Sources differ |
| --- | --- | --- |
| Keep the target's download | Keep it | Use a source that matches the target, otherwise the first |
| Use the first source | Keep it | Use the first |
| Use the most recently created source download | Keep it | Use the newest |
| Use the highest or lowest bitrate | Keep it | Compare bitrates; `original` counts as the highest |
| Create a download for every variant | Add the variant | Create each variant |
| Report only | Keep it | Create nothing and report a conflict |

"The first" follows the order of the devices in the route.

## When you delete a download

If you delete a copy from the target while the source still has the download, the next run creates it again. Turn off **Copy again after deleting** to keep it away. The copy returns only if you request the download again on the source after you deleted it.

This works for copies that the plugin created. In a route that goes both ways, deleting the *original* on one device brings it back from the other, because the plugin did not create it there. Delete the download from both devices instead.

## Filters

A download must pass every filter that is set.

- Name patterns match the whole name and ignore case. `Star*` matches names that start with "Star". With **Name patterns are regular expressions**, a pattern may match any part of the name. A route is skipped with a warning when one of its patterns takes longer than half a second.
- **Exclude statuses** starts with *Failed*, so failed downloads are not copied.
- Bitrate filters use the job's bitrate, or a numeric quality such as `4000000`. A job without either never passes a bitrate filter.
- Item IDs apply to the items a job requests directly. Automatic downloads have none, so they never pass **Include item IDs**.

## Settings to change on the copy

An empty value or `0` keeps the source's setting. Emby may still adjust what the route asks for: for example, it never downloads new items automatically for a single film. The plugin remembers which request produced which job, so an adjusted copy is not created twice.

Emby names every download job itself, so a route cannot change names.

## Schedule and limits

- **Minimum minutes between automatic runs** counts from the start of the last run that applied the route, whether it was started by hand or by the schedule. Previews do not count. The scheduled task runs every 15 minutes, so a shorter interval only helps if you also change the task's trigger in Emby.
- If a run cannot reach Emby or is cancelled, the interval does not restart, and the next scheduled task tries again.
- **Most downloads to create per run** protects against a route that copies more than you expected. Downloads over the limit are reported and picked up by the next run.
- **Dry run** plans the route without creating downloads. The setting with the same name on the plugin page does this for every route.
- **Continue after an error** decides whether a route attempts its remaining downloads after one fails. Other routes always continue.

When several routes want the same download on the same device, the first route creates it. Routes in dry run never take precedence over routes that create downloads.
