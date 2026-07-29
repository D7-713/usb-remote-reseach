namespace UsbIpShared.Models;

public enum RelaySessionState
{
    PendingTunnel,
    TunnelReady,
    Bridging,
    Closed
}

public sealed class RelaySessionInfo
{
    public string SessionId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string NodeIp { get; set; } = string.Empty;
    public string BusId { get; set; } = string.Empty;
    public int ClientPort { get; set; }
    public RelaySessionState State { get; set; } = RelaySessionState.PendingTunnel;
}
