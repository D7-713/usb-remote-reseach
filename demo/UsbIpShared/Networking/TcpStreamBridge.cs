namespace UsbIpShared.Networking;

public static class TcpStreamBridge
{
    public static async Task BridgeAsync(Stream a, Stream b, CancellationToken cancellationToken = default)
    {
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = linkedCts.Token;

        var aToB = CopyIgnoreCancelAsync(a, b, token);
        var bToA = CopyIgnoreCancelAsync(b, a, token);

        var completed = await Task.WhenAny(aToB, bToA);
        linkedCts.Cancel();

        try
        {
            await Task.WhenAll(aToB, bToA);
        }
        catch (OperationCanceledException)
        {
            // expected when one direction closes
        }

        static async Task CopyIgnoreCancelAsync(Stream source, Stream destination, CancellationToken ct)
        {
            try
            {
                await source.CopyToAsync(destination, 81920, ct);
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                try
                {
                    destination.Close();
                }
                catch
                {
                    // ignore
                }
            }
        }

        _ = completed;
    }
}
