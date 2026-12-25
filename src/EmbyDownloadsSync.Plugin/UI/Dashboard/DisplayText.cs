namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

// Emby's web client inserts list titles and option names as HTML, and users choose their own device names. Without
// this, such a name could run script in the administrator's browser.
internal static class DisplayText
{
    // Uses look-alikes instead of HTML encoding, because other fields and clients show plain text.
    public static string WithoutMarkup(string text) => text.Replace('<', '‹').Replace('>', '›').Replace('"', '”');
}
