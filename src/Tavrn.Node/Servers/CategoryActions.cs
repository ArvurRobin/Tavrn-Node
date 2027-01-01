using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>What members do with the categories that channels are sorted into.</summary>
internal static class CategoryActions
{
    private const int MostCategories = 50;

    public static Reply Create(ServerContext context, CreateCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        string name = ChannelActions.TidyName(request.Name);
        int count = ChannelStore.ListCategories(context.Connection, context.Server).Count;
        ServerContext.Require(count < MostCategories, ErrorCode.TooMany);

        long category = RandomId.Create();
        ChannelStore.AddCategory(context.Connection, context.Server, category, name, position: count);
        context.Log(LoggedAction.CategoryCreated, subject: name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply { CreatedId = (ulong)category };
    }

    public static Reply Change(ServerContext context, ChangeCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsEdit);
        List<Category> categories = ChannelStore.ListCategories(context.Connection, context.Server);
        ServerContext.Require(categories.Exists(one => one.CategoryId == request.CategoryId), ErrorCode.NotFound);
        string name = ChannelActions.TidyName(request.Name);

        List<long> order = categories.ConvertAll(one => (long)one.CategoryId);
        ChannelActions.Move(order, (long)request.CategoryId, request.Position);
        ChannelStore.RenameCategory(context.Connection, context.Server, (long)request.CategoryId, name);
        ChannelStore.SetCategoryOrder(context.Connection, context.Server, order);
        context.Log(LoggedAction.CategoryChanged, subject: name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }

    public static Reply Delete(ServerContext context, DeleteCategoryRequest request)
    {
        context.Require(Permission.Channels, PermissionLevels.ChannelsCreate);
        List<Category> categories = ChannelStore.ListCategories(context.Connection, context.Server);
        Category? category = categories.Find(one => one.CategoryId == request.CategoryId);
        ServerContext.Require(category is not null, ErrorCode.NotFound);

        // The channels go to the end of those without a category, in the order that they had.
        List<long> order =
        [
            .. ChannelStore.ListIdsInCategory(context.Connection, context.Server, category: 0),
            .. ChannelStore.ListIdsInCategory(context.Connection, context.Server, request.CategoryId),
        ];
        ChannelStore.RemoveCategory(context.Connection, context.Server, (long)request.CategoryId);
        ChannelStore.SetOrder(context.Connection, context.Server, order);
        categories.Remove(category!);
        ChannelStore.SetCategoryOrder(
            context.Connection,
            context.Server,
            categories.ConvertAll(one => (long)one.CategoryId));
        context.Log(LoggedAction.CategoryDeleted, subject: category!.Name);
        context.Announce(Events.EventKind.AccessChanged);
        return new Reply();
    }
}
