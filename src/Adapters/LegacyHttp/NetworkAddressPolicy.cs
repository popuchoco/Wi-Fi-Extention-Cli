using System.Net;
using System.Net.Sockets;

internal static class NetworkAddressPolicy
{
    internal static bool IsAllowedPrivateIpv4(IPAddress? address)
    {
        if (address is null ||
            address.AddressFamily != AddressFamily.InterNetwork ||
            IPAddress.IsLoopback(address))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 ||
               (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
               (bytes[0] == 192 && bytes[1] == 168);
    }
}
