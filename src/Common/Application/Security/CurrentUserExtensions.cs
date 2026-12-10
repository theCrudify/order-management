using OrderManagement.SharedKernel;

namespace OrderManagement.Common.Application.Security;

public static class CurrentUserExtensions
{
    public static ActorRef ToActor(this ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new ActorRef(user.Id, user.Name);
    }
}
