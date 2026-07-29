namespace UsbIpShared.Hub;

public static class UsbIpHubMethods
{
    public const string RegisterNode = nameof(RegisterNode);
    public const string NodeHeartbeat = nameof(NodeHeartbeat);
    public const string BindCompleted = nameof(BindCompleted);
    public const string BindDevice = nameof(BindDevice);
    public const string UnbindDevice = nameof(UnbindDevice);
    public const string OpenRelaySession = nameof(OpenRelaySession);
    public const string CloseRelaySession = nameof(CloseRelaySession);
}
