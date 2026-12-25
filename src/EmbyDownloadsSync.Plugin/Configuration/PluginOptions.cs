using System.ComponentModel;
using Emby.Web.GenericEdit;
using Emby.Web.GenericEdit.Validation;
using MediaBrowser.Model.Attributes;

namespace EmbyDownloadsSync.Plugin.Configuration;

public sealed class PluginOptions : EditableOptionsBase
{
    public override string EditorTitle => "Downloads Sync settings";

    public override string EditorDescription => "Connect the plugin to Emby and choose when it may create downloads. Manage routes under Downloads Sync in the main menu.";

    [DisplayName("Emby administrator API key")]
    [Description("Create a key under Advanced > API Keys. The plugin only sends it to this Emby server and never logs it.")]
    [IsPassword]
    public string ApiKey { get; set; } = string.Empty;

    [DisplayName("Run routes automatically")]
    [Description("Runs active routes from the Synchronize download jobs scheduled task.")]
    public bool Enabled { get; set; } = true;

    [DisplayName("Dry run")]
    [Description("Plan and report downloads without creating them. Turn this off when the previews look right.")]
    public bool DryRun { get; set; } = true;

    [IsAdvanced]
    [DisplayName("Default creation limit for new routes")]
    [Description("The most downloads a new route may create in one run, from 0 to 10,000.")]
    [MinValue(0)]
    [MaxValue(10_000)]
    public int DefaultMaximumCreates { get; set; } = 100;

    [IsAdvanced]
    [DisplayName("Runs to keep in history")]
    [Description("From 1 to 500.")]
    [MinValue(1)]
    [MaxValue(500)]
    public int RetainedRunCount { get; set; } = 50;

    [IsAdvanced]
    [DisplayName("Request timeout in seconds")]
    [Description("How long to wait for Emby to answer one request, from 5 to 300 seconds.")]
    [MinValue(5)]
    [MaxValue(300)]
    public int HttpTimeoutSeconds { get; set; } = 30;

    protected override void Validate(ValidationContext context)
    {
        if (DefaultMaximumCreates < 0 || DefaultMaximumCreates > 10_000)
            context.AddValidationError(nameof(DefaultMaximumCreates), "The default creation limit must be between 0 and 10,000.");
        if (RetainedRunCount < 1 || RetainedRunCount > 500)
            context.AddValidationError(nameof(RetainedRunCount), "The number of runs to keep must be between 1 and 500.");
        if (HttpTimeoutSeconds < 5 || HttpTimeoutSeconds > 300)
            context.AddValidationError(nameof(HttpTimeoutSeconds), "The request timeout must be between 5 and 300 seconds.");
    }
}
