using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Noru.Streaming.Network;

public sealed record LocalAdapter(string Name, string Description, bool IsWireless, long SpeedMbps, IPAddress Address, IPAddress Mask, bool HasGateway);

public sealed record PingStats(int Sent, int Received, double? MinMs, double? AvgMs, double? MaxMs, double? JitterMs)
{
    public double LossPercent => Sent == 0 ? 0 : 100.0 * (Sent - Received) / Sent;
}

public sealed record FirewallRule(string Name, bool Enabled, bool Inbound, bool Allow, string Profiles);

public sealed record NetworkEnvironment(IReadOnlyList<string> PublicNetworks, IReadOnlyList<FirewallRule> SunshineRules, bool FirewallReadable);

public interface INetworkProbe
{
    IReadOnlyList<LocalAdapter> GetAdapters();
    Task<PingStats> PingAsync(IPAddress target, int count, CancellationToken ct);
    NetworkEnvironment ReadEnvironment();
}

/// <summary>Read-only network checks: adapters, ping series, network category and Sunshine firewall rules.</summary>
public sealed class WindowsNetworkProbe : INetworkProbe
{
    public IReadOnlyList<LocalAdapter> GetAdapters()
    {
        var result = new List<LocalAdapter>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var props = nic.GetIPProperties();
            var v4 = props.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address));
            if (v4 is null || v4.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal)) continue;
            var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            result.Add(new LocalAdapter(nic.Name, nic.Description, nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                nic.Speed > 0 ? nic.Speed / 1_000_000 : 0, v4.Address, v4.IPv4Mask, hasGateway));
        }
        return result.OrderByDescending(a => a.HasGateway).ThenBy(a => a.IsWireless).ToList();
    }

    public async Task<PingStats> PingAsync(IPAddress target, int count, CancellationToken ct)
    {
        using var ping = new Ping();
        var times = new List<double>();
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var reply = await ping.SendPingAsync(target, TimeSpan.FromSeconds(1), cancellationToken: ct);
                if (reply.Status == IPStatus.Success) times.Add(reply.RoundtripTime);
            }
            catch (PingException) { }
            await Task.Delay(200, ct);
        }
        return NetworkMath.Stats(count, times);
    }

    public NetworkEnvironment ReadEnvironment()
    {
        var publicNetworks = new List<string>();
        var rules = new List<FirewallRule>();
        var readable = true;
        try
        {
            // INetworkListManager: category 0 = Public, 1 = Private, 2 = Domain.
            var nlmType = Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            if (nlmType is not null)
            {
                dynamic nlm = Activator.CreateInstance(nlmType)!;
                foreach (dynamic network in nlm.GetNetworks(1 /* connected */))
                {
                    if ((int)network.GetCategory() == 0) publicNetworks.Add((string)network.GetName());
                }
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }

        try
        {
            var fwType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (fwType is null) readable = false;
            else
            {
                dynamic policy = Activator.CreateInstance(fwType)!;
                foreach (dynamic rule in policy.Rules)
                {
                    string name = rule.Name ?? string.Empty;
                    string app = rule.ApplicationName ?? string.Empty;
                    if (!name.Contains("sunshine", StringComparison.OrdinalIgnoreCase) && !app.Contains("sunshine", StringComparison.OrdinalIgnoreCase)) continue;
                    rules.Add(new FirewallRule(name, (bool)rule.Enabled, (int)rule.Direction == 1, (int)rule.Action == 1, Profiles((int)rule.Profiles)));
                }
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException)
        {
            readable = false;
        }
        return new NetworkEnvironment(publicNetworks, rules, readable);
    }

    private static string Profiles(int mask)
    {
        if ((mask & 0x7) == 0x7 || mask == int.MaxValue) return "todas";
        var parts = new List<string>();
        if ((mask & 1) != 0) parts.Add("domínio");
        if ((mask & 2) != 0) parts.Add("privada");
        if ((mask & 4) != 0) parts.Add("pública");
        return string.Join(", ", parts);
    }
}

public static class NetworkMath
{
    public static PingStats Stats(int sent, IReadOnlyList<double> times)
    {
        ArgumentNullException.ThrowIfNull(times);
        if (times.Count == 0) return new PingStats(sent, 0, null, null, null, null);
        double? jitter = null;
        if (times.Count > 1)
        {
            var diffs = new List<double>();
            for (var i = 1; i < times.Count; i++) diffs.Add(Math.Abs(times[i] - times[i - 1]));
            jitter = diffs.Average();
        }
        return new PingStats(sent, times.Count, times.Min(), times.Average(), times.Max(), jitter);
    }

    public static bool SameSubnet(IPAddress a, IPAddress b, IPAddress mask)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(mask);
        var x = a.GetAddressBytes(); var y = b.GetAddressBytes(); var m = mask.GetAddressBytes();
        if (x.Length != 4 || y.Length != 4 || m.Length != 4) return false;
        for (var i = 0; i < 4; i++) if ((x[i] & m[i]) != (y[i] & m[i])) return false;
        return true;
    }
}
