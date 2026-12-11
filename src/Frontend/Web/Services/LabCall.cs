namespace OrderManagement.Web.Services;

/// <summary>One request the lab sent, with what came back.</summary>
/// <param name="Expected">The status the brief asks for, or null when several answers are right (a race).</param>
public sealed record LabCall(string Step, string Actor, string Method, string Path, string Request, int Status, int? Expected, string Headers, string Response, long ElapsedMs)
{
    public bool AsExpected => Expected is null || Expected == Status;
}
