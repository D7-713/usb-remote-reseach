namespace UsbIpShared.Models;

public class CheckoutRequest
{
    public string ClientIp { get; set; } = string.Empty;
    public string? VendorId { get; set; }
    public string? ProductId { get; set; }
    public string? DescriptionContains { get; set; }
}
