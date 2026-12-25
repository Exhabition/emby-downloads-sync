using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Querying;

namespace EmbyDownloadsSync.Plugin.Services;

// Sync jobs refer to users by their numeric ID.
internal sealed class UserDescriptor
{
    public UserDescriptor(long id, string name)
    {
        Id = id;
        Name = name;
    }

    public long Id { get; }

    public string Name { get; }
}

internal interface IUserCatalog
{
    IList<UserDescriptor> GetUsers();
}

internal sealed class EmbyUserCatalog : IUserCatalog
{
    private readonly IUserManager userManager;

    public EmbyUserCatalog(IUserManager userManager) => this.userManager = userManager;

    public IList<UserDescriptor> GetUsers() =>
        userManager.GetUserList(new UserQuery()).Select(user => new UserDescriptor(user.InternalId, user.Name)).ToList();
}
