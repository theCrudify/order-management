using System.Globalization;

namespace OrderManagement.Web.Services;

public static class Format
{
    // The browser build ships without culture data, so the Indonesian thousands separator is written by hand.
    public static string Money(decimal amount) => "Rp " + amount.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');

    public static string DateTime(DateTimeOffset value) => value.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Tone of the badge for an order status.</summary>
    public static string StatusTone(string status) => status switch
    {
        "Pending" => "warning",
        "Confirmed" => "info",
        "Shipped" => "info",
        "Delivered" => "success",
        "Cancelled" => "danger",
        _ => "neutral",
    };
}
