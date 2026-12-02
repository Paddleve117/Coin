using System;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Coin.Menu.Lan
{
    internal static class LanProtocol
    {
        internal const int Version = 1;
        internal const int DiscoveryPort = 38383;
        internal const ushort SessionPort = 38384;
        internal const int SeatCount = 2;
        internal const int MaxMessageBytes = 4096;
        internal const string Transport = "lan";
        internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        internal static readonly Color32[] Palette =
        {
            new(189, 75, 50, 255), new(43, 109, 150, 255), new(68, 117, 80, 255),
            new(160, 113, 29, 255), new(123, 80, 157, 255), new(38, 126, 122, 255)
        };

        internal static string Clean(string value, int limit)
        {
            if (string.IsNullOrEmpty(value))
                return "";
            var text = new StringBuilder(Math.Min(value.Length, limit));
            for (int i = 0; i < value.Length && text.Length < limit; i++)
            {
                char character = value[i];
                if (char.IsHighSurrogate(character) && text.Length + 1 < limit &&
                    i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    text.Append(character);
                    text.Append(value[++i]);
                }
                else if (!char.IsSurrogate(character) && !char.IsControl(character))
                    text.Append(character);
            }
            return text.ToString().Trim();
        }

        internal static string Proof(string password, string salt, string nonce)
        {
            using var derive = new Rfc2898DeriveBytes(password, Convert.FromBase64String(salt),
                100_000, HashAlgorithmName.SHA256);
            using var hmac = new HMACSHA256(derive.GetBytes(32));
            return Convert.ToBase64String(hmac.ComputeHash(Utf8.GetBytes(nonce)));
        }

        internal static bool Match(string expected, string candidate)
        {
            if (candidate == null || expected.Length != candidate.Length)
                return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++)
                difference |= expected[i] ^ candidate[i];
            return difference == 0;
        }
    }

    internal enum MessageKind
    {
        Hello = 1, Challenge, Password, Admitted, Lobby, Closed, Rejected,
        Claim, LeaveSeat, Color, Chat, Notice, StartTrial, Shoot, TrialStarted, TrialFrames, ShotRejected, TrialAborted
    }

    [Serializable]
    internal sealed class RoomAdvertisement
    {
        public int version;
        public string roomId;
        public string name;
        public int port;
        public int online;
        public int capacity;
        public bool locked;
    }

    [Serializable]
    internal sealed class LobbyMember
    {
        public int id;
        public int seat = -1;
        public int color = -1;
        public bool host;
    }

    [Serializable]
    internal sealed class LobbySnapshot
    {
        public string room;
        public int revision;
        public int capacity;
        public int seats;
        public LobbyMember[] members;
    }

    [Serializable]
    internal sealed class Message
    {
        public MessageKind kind;
        public int number;
        public int request;
        public string text;
        public string extra;
        public LobbySnapshot lobby;
        public int seat;
        public CoinFrame[] frames;

        internal Message(MessageKind kind, string text = null, int number = 0)
        {
            this.kind = kind;
            this.text = text;
            this.number = number;
        }
    }

    internal readonly struct JoinTarget
    {
        internal readonly string Adapter;
        internal readonly string Route;
        internal readonly string RoomId;

        internal JoinTarget(string adapter, string route, string roomId = null)
        {
            Adapter = adapter;
            Route = route;
            RoomId = roomId;
        }

        internal static bool TryParseIpv4(string value, out IPAddress address, out ushort port)
        {
            address = null;
            port = 0;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            string[] parts = value.Trim().Split(':');
            if (parts.Length != 2 || !ushort.TryParse(parts[1], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out port) || port == 0)
                return false;
            string[] octets = parts[0].Split('.');
            if (octets.Length != 4)
                return false;
            var bytes = new byte[4];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!byte.TryParse(octets[i], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out bytes[i]))
                    return false;
            }
            if (bytes[0] == 0 || bytes[0] >= 224)
                return false;
            address = new IPAddress(bytes);
            return true;
        }
    }
}
