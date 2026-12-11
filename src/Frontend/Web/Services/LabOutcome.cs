namespace OrderManagement.Web.Services;

public sealed record LabOutcome(string Title, IReadOnlyList<LabCheck> Checks, IReadOnlyList<LabCall> Calls)
{
    public bool Passed => Checks.All(c => c.Ok) && Calls.All(c => c.AsExpected);
}
