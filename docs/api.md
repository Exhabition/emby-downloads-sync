# API

All endpoints require an administrator. Send an API key or an administrator's access token in the `X-Emby-Token` header. Paths are relative to the server address, optionally with the `/emby` prefix.

| Request | Result |
| --- | --- |
| `GET /EmbyDownloadsSync/Devices` | Devices that can receive downloads. |
| `GET /EmbyDownloadsSync/Routes` | All routes. |
| `POST /EmbyDownloadsSync/Routes` | Creates a route, or replaces the route with the same `Id`. Returns the stored route. |
| `DELETE /EmbyDownloadsSync/Routes/{RouteId}` | Deletes a route. Downloads it created are kept. |
| `POST /EmbyDownloadsSync/Preview` | Plans without creating downloads. |
| `POST /EmbyDownloadsSync/Runs` | Creates the missing downloads and returns the run. |
| `GET /EmbyDownloadsSync/Runs` | Recent runs, newest first, without skipped downloads. Consecutive runs with nothing to do are combined. |

`Preview` and `Runs` accept `{"RouteId": "..."}` to select one route, even a paused one. With `{}` they use every active route. Both wait for the result, and `Runs` still creates nothing while a dry run applies.

## Create and run a route

```bash
server=http://localhost:8096
header="X-Emby-Token: $EMBY_API_KEY"

curl --header "$header" "$server/EmbyDownloadsSync/Devices"

curl --header "$header" --json '{
  "Route": {
    "Id": "phone-to-tablet",
    "Name": "Phone to tablet",
    "SourceDeviceIds": ["<phone id>"],
    "TargetDeviceIds": ["<tablet id>"],
    "Filter": { "IncludeNamePattern": "Star*" }
  }
}' "$server/EmbyDownloadsSync/Routes"

curl --header "$header" --json '{"RouteId": "phone-to-tablet"}' "$server/EmbyDownloadsSync/Preview"
```

Omitted route properties get their default value, also when you replace an existing route. To change one property, send back the complete route from `GET /EmbyDownloadsSync/Routes`. Property names and allowed values are defined in [SyncRoute.cs](../src/EmbyDownloadsSync.Core/Domain/SyncRoute.cs), and [Routes](routes.md) explains what they do.

## Results

A run contains totals, warnings in `Messages`, and a `Plan` with one action per download. `Success` is false when a download failed or a route had a warning. Conflicts and reached limits do not count as failures.

| Status | Meaning |
| --- | --- |
| 400 | The route is invalid. The response body says why. |
| 401 | The key or token is missing or invalid. |
| 404 | The route does not exist. |
| 500 | The run could not start or finish, for example because another run is active. The body has the reason. |
