namespace OrderManagement.SharedKernel;

/// <summary>Who performed an action. <see cref="UserId"/> is null only for system actions.</summary>
public sealed record ActorRef(Guid? UserId, string Name)
{
    public static ActorRef System { get; } = new(null, "system");
}
