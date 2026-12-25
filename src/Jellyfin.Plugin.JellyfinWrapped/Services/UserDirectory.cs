using System.Collections;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

public sealed record KnownUser(Guid Id, string Name);

/// <summary>The users of this server.</summary>
public sealed class UserDirectory
{
    private readonly IUserManager _users;

    public UserDirectory(IUserManager users)
    {
        _users = users;
    }

    public IReadOnlyList<KnownUser> All()
    {
        // Jellyfin releases differ: some have a Users property, others a GetUsers method.
        var type = typeof(IUserManager);
        var list = type.GetMethod("GetUsers", Type.EmptyTypes) is { } method
            ? method.Invoke(_users, null)
            : type.GetProperty("Users")!.GetValue(_users);
        return ((IEnumerable)list!).Cast<object>()
            .Select(u => new KnownUser(
                (Guid)u.GetType().GetProperty("Id")!.GetValue(u)!,
                (string)u.GetType().GetProperty("Username")!.GetValue(u)!))
            .ToList();
    }
}
