using System.Reflection;
using MediaBrowser.Model.Logging;

namespace EmbyDownloadsSync.Tests.Support;

public class NullLogger : DispatchProxy
{
    public static ILogger Create() => Create<ILogger, NullLogger>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
}
