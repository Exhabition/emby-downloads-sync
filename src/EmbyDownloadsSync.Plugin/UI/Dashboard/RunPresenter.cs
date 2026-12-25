using System;
using System.Collections.Generic;
using System.Linq;
using Emby.Web.GenericEdit.Elements;
using Emby.Web.GenericEdit.Elements.List;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Persistence;

namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

internal static class RunPresenter
{
    private const int MaximumActionRows = 50;
    private const int MaximumMessages = 10;

    // ItemStatus.None makes list icons invisible in the web client.
    private const ItemStatus NeutralStatus = ItemStatus.Unavailable;

    public static GenericItemList ToRows(SyncRunSummary? run, DeviceDirectory devices)
    {
        if (run == null)
            return new GenericItemList { new GenericListItem(IconNames.info, "No runs yet", "Preview a route to see what it would copy.") { Status = NeutralStatus } };

        var rows = new GenericItemList
        {
            new GenericListItem(run.Preview ? IconNames.preview : IconNames.sync, Summarize(run), $"{run.FinishedUtc.ToLocalTime():yyyy-MM-dd HH:mm} · {DescribeUnchanged(run)}")
            {
                Status = GetStatus(run),
            },
        };

        var actions = (run.Plan?.Actions ?? new List<PlanAction>()).Where(action => !action.IsSkipped()).ToList();
        rows.AddRange(actions.Take(MaximumActionRows).Select(action => ToRow(action, run.Preview, devices)));
        if (actions.Count > MaximumActionRows)
        {
            rows.Add(new GenericListItem(
                IconNames.info,
                $"{actions.Count - MaximumActionRows} more not shown",
                "GET /EmbyDownloadsSync/Runs returns the complete list.")
            { Status = NeutralStatus });
        }

        return rows;
    }

    // A label, because list rows cut off long text.
    public static LabelItem ToMessages(SyncRunSummary? run)
    {
        var messages = run?.Messages ?? new List<string>();
        var lines = messages.Take(MaximumMessages).ToList();
        if (messages.Count > MaximumMessages) lines.Add($"{messages.Count - MaximumMessages} more messages are in the server log.");
        return new LabelItem(DisplayText.WithoutMarkup(string.Join("\n", lines))) { IsVisible = lines.Count > 0 };
    }

    public static ItemStatus GetStatus(SyncRunSummary run)
    {
        if (run.Success) return ItemStatus.Succeeded;
        return run.Failed > 0 && run.Created == 0 ? ItemStatus.Failed : ItemStatus.Warning;
    }

    public static string Summarize(SyncRunSummary run)
    {
        var outcome = run.Preview
            ? $"Preview: {Downloads(run.PlannedCreates)} would be created"
            : $"Run: {Downloads(run.Created)} created";
        var details = new[]
        {
            Count(run.Failed, "failed"),
            Count(run.Preview ? 0 : run.DryRunSkipped, "held back by dry run"),
            Count(run.Conflicts, "skipped because settings differ"),
            Count(run.Limited, "over the limit"),
        }.Where(detail => detail.Length > 0);
        return string.Join(", ", new[] { outcome }.Concat(details)) + ".";
    }

    private static string DescribeUnchanged(SyncRunSummary run) =>
        run.Skipped == 0 ? "nothing skipped" : $"{run.Skipped} already present or filtered out";

    private static string Downloads(int count) => count == 0 ? "no downloads" : count == 1 ? "1 download" : $"{count} downloads";

    private static string Count(int count, string label) => count == 0 ? string.Empty : $"{count} {label}";

    private static GenericListItem ToRow(PlanAction action, bool isPreview, DeviceDirectory devices)
    {
        var connection = DisplayText.WithoutMarkup($"{devices.GetName(action.SourceDeviceId)} → {devices.GetName(action.TargetDeviceId)}");
        var name = string.IsNullOrWhiteSpace(action.Job?.Name) ? "Unnamed download" : DisplayText.WithoutMarkup(action.Job!.Name);
        if (action.Type != PlanActionType.Create)
            return new GenericListItem(IconNames.warning, name, $"{connection} · {action.Reason}") { Status = ItemStatus.Warning };
        if (action.CreatedJobId.HasValue)
            return new GenericListItem(IconNames.check_circle, name, $"{connection} · Created") { Status = ItemStatus.Succeeded };
        return new GenericListItem(IconNames.file_download, name, $"{connection} · {(isPreview ? "Would be created" : "Not created")}") { Status = NeutralStatus };
    }
}
