using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using UnityEngine;

namespace Coin.Menu.Lan
{
    internal sealed class DiscoveredRoom
    {
        internal RoomAdvertisement Room;
        internal JoinTarget Target;
        internal double Seen;
        internal int Ping;
    }

    internal sealed class LanDiscovery : IDisposable
    {
        private const string QueryPrefix = "Coin LAN 1 ";
        private readonly Socket socket;
        private readonly byte[] buffer = new byte[1024];
        private readonly Dictionary<string, double> queries = new();
        private double nextQuery;

        internal LanDiscovery(bool responder)
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.EnableBroadcast = true;
                socket.Blocking = false;
                socket.Bind(new IPEndPoint(IPAddress.Any, responder ? LanProtocol.DiscoveryPort : 0));
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        internal void Browse(double now, Action<DiscoveredRoom> show)
        {
            if (now >= nextQuery)
                Query(now);

            while (Read(out var sender, out string data))
            {
                if (sender.Port != LanProtocol.DiscoveryPort)
                    continue;
                int separator = data.IndexOf('\n');
                if (separator != 32 || !queries.TryGetValue(data.Substring(0, separator), out double started))
                    continue;
                try
                {
                    var room = JsonUtility.FromJson<RoomAdvertisement>(data.Substring(separator + 1));
                    if (room == null || room.version != LanProtocol.Version || !Guid.TryParseExact(room.roomId, "N", out _) ||
                        room.port <= 0 || room.port > ushort.MaxValue || room.capacity < 2 || room.capacity > 16 ||
                        room.online < 1 || room.online > room.capacity || string.IsNullOrWhiteSpace(room.name))
                        continue;
                    room.name = LanProtocol.Clean(room.name, 40);
                    show(new DiscoveredRoom
                    {
                        Room = room, Seen = now, Ping = (int)((now - started) * 1000),
                        Target = new JoinTarget(LanProtocol.Transport, $"{sender.Address}:{room.port}", room.roomId)
                    });
                }
                catch (ArgumentException)
                {
                    // A malformed announcement cannot change the directory.
                }
            }
        }

        internal void Query(double now)
        {
            if (queries.Count >= 4)
                queries.Clear();
            string nonce = Guid.NewGuid().ToString("N");
            queries.Add(nonce, now);
            nextQuery = now + 1;
            string query = QueryPrefix + nonce;
            Send(query, new IPEndPoint(IPAddress.Broadcast, LanProtocol.DiscoveryPort));
            // Directed broadcasts reach the actual LAN even when a VPN owns the default route.
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;
                    foreach (var local in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (local.Address.AddressFamily != AddressFamily.InterNetwork || local.IPv4Mask == null)
                            continue;
                        byte[] address = local.Address.GetAddressBytes();
                        byte[] mask = local.IPv4Mask.GetAddressBytes();
                        if (mask[3] >= 254)
                            continue;
                        for (int i = 0; i < address.Length; i++)
                            address[i] |= (byte)~mask[i];
                        Send(query, new IPEndPoint(new IPAddress(address), LanProtocol.DiscoveryPort));
                    }
                }
            }
            catch (Exception error) when (error is NetworkInformationException || error is NotImplementedException)
            {
                // Limited broadcast still works on hosts with a single LAN interface.
            }
        }

        internal void Respond(RoomAdvertisement room)
        {
            while (Read(out var sender, out string data))
            {
                if (room.online > 0 && data.Length == QueryPrefix.Length + 32 &&
                    data.StartsWith(QueryPrefix, StringComparison.Ordinal) &&
                    Guid.TryParseExact(data.Substring(QueryPrefix.Length), "N", out _))
                    Send(data.Substring(QueryPrefix.Length) + "\n" + JsonUtility.ToJson(room), sender);
            }
        }

        private bool Read(out IPEndPoint sender, out string data)
        {
            sender = null;
            data = "";
            for (int attempt = 0; attempt < 16 && socket.Poll(0, SelectMode.SelectRead); attempt++)
            {
                EndPoint source = new IPEndPoint(IPAddress.Any, 0);
                try
                {
                    int count = socket.ReceiveFrom(buffer, ref source);
                    if (count >= buffer.Length)
                        continue;
                    data = LanProtocol.Utf8.GetString(buffer, 0, count);
                    sender = (IPEndPoint)source;
                    return true;
                }
                catch (ArgumentException) { }
                catch (SocketException) { break; }
            }
            return false;
        }

        private void Send(string data, IPEndPoint target)
        {
            try { socket.SendTo(LanProtocol.Utf8.GetBytes(data), target); }
            catch (SocketException) { }
        }

        public void Dispose() => socket.Dispose();
    }
}
