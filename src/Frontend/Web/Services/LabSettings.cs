namespace OrderManagement.Web.Services;

/// <summary>The numbers a lab run works with.</summary>
/// <param name="Stock">Stock of the product each case creates for itself.</param>
/// <param name="Quantity">Units per order.</param>
/// <param name="Parallel">How many requests the race cases send at the same moment.</param>
public sealed record LabSettings(int Stock, int Quantity, int Parallel);
