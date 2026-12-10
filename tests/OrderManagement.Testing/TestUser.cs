namespace OrderManagement.Testing;

public sealed record TestUser(Guid Id, string Email, string FullName, Guid? RoleId)
{
    public override string ToString() => FullName;
}
