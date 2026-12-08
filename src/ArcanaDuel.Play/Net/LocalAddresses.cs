using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ArcanaDuel.Play.Net;

/// <summary>One address under which others may reach this computer.</summary>
public sealed record LocalAddress(string Address, bool IsHamachi, string Network);

public static class LocalAddresses
{
    /// <summary>This computer's IPv4 addresses, Hamachi first, then networks with a way out, then the rest.</summary>
    public static IReadOnlyList<LocalAddress> All()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                    .Select(a => (Entry: Describe(a.Address, $"{n.Name} {n.Description}", n.Name), HasExit: n.GetIPProperties().GatewayAddresses.Count > 0)))
                .OrderByDescending(a => a.Entry.IsHamachi).ThenByDescending(a => a.HasExit)
                .Select(a => a.Entry).ToArray();
        }
        catch (NetworkInformationException)
        {
            return Array.Empty<LocalAddress>();
        }
    }

    /// <summary>Hamachi gives every computer an address that starts with 25.</summary>
    internal static LocalAddress Describe(IPAddress address, string words, string network) =>
        new(address.ToString(), words.Contains("hamachi", StringComparison.OrdinalIgnoreCase) || address.GetAddressBytes()[0] == 25, network);
}
