namespace OrderManagement.Api.Security;

/// <summary>Endpoint metadata naming the permission an endpoint needs; read by docs, error bodies and tests.</summary>
public sealed record RequiredPermissionMetadata(string Permission);
