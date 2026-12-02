using System;
using System.Collections.Generic;
using UnityEngine;

namespace Coin.Menu.Lan
{
    internal sealed class LobbyAuthority
    {
        private sealed class Peer
        {
            internal ILanLink Link;
            internal LobbyMember Member;
            internal double Deadline;
            internal string ExpectedProof;
            internal bool Hello;
            internal int PasswordFailures;
            internal int LastRequest;
            internal bool Closing;
        }

        private readonly List<Peer> peers = new();
        private readonly string hostTicket = Guid.NewGuid().ToString("N");
        private readonly string password;
        private readonly string salt = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        private int nextMember;
        private int revision;
        private int epoch;
        private CoinTrialAuthority trial;
        private double stopAt = double.PositiveInfinity;

        internal RoomAdvertisement Room { get; }
        internal string HostTicket => hostTicket;
        internal bool Stopped(double now) => now >= stopAt;
        internal bool Open => double.IsPositiveInfinity(stopAt);

        internal LobbyAuthority(string name, int capacity, string password, ushort port)
        {
            this.password = password;
            Room = new RoomAdvertisement
            {
                version = LanProtocol.Version, roomId = Guid.NewGuid().ToString("N"),
                name = name, capacity = capacity, locked = password.Length > 0, port = port
            };
        }

        internal void Attach(ILanLink link, double now) =>
            peers.Add(new Peer { Link = link, Deadline = now + 25 });

        internal void Poll(double now)
        {
            for (int i = peers.Count - 1; i >= 0; i--)
            {
                var peer = peers[i];
                while (!peer.Closing && peer.Link.Receive(out var message))
                    Handle(peer, message, now);
                if (!peer.Link.Closed && now < peer.Deadline)
                    continue;
                peers.RemoveAt(i);
                peer.Link.Dispose();
                if (peer.Member == null)
                    continue;
                Room.online--;
                if (trial?.Contains(peer.Member.id) == true)
                    StopTrial("有玩家已断开，双币样例结束");
                Debug.Log($"[LAN server] departed member={peer.Member.id} online={Room.online}");
                if (peer.Member.host)
                    Close(now);
                else if (Open)
                    Publish();
            }

            if (trial != null)
            {
                trial.Poll(now, SendTrial);
                if (!trial.Running)
                    StopTrial();
            }
        }

        internal void Close(double now)
        {
            if (!Open)
                return;
            stopAt = now + 0.45;
            StopTrial();
            Debug.Log("[LAN server] host closed");
            Broadcast(new Message(MessageKind.Closed, "房主已关闭服务器"));
        }

        private void Handle(Peer peer, Message message, double now)
        {
            if (!Open)
            {
                Reject(peer, "服务器已关闭", now);
                return;
            }
            if (peer.Member != null)
            {
                if (CoinTrialDiagnostics.Enabled && message.kind == MessageKind.Shoot)
                    Debug.Log($"[coins server] receive epoch={message.number} member={peer.Member.id} " +
                        $"seat={peer.Member.seat} id={message.request} tick={message.text} last={peer.LastRequest}");
                if (message.request > peer.LastRequest)
                {
                    peer.LastRequest = message.request;
                    HandleLobby(peer, message, now);
                }
                return;
            }
            if (message.kind == MessageKind.Hello && !peer.Hello)
            {
                peer.Hello = true;
                if (message.number != LanProtocol.Version ||
                    (!string.IsNullOrEmpty(message.text) && message.text != Room.roomId))
                {
                    Reject(peer, "房间已更换或协议版本不同", now);
                    return;
                }
                bool host = LanProtocol.Match(hostTicket, message.extra);
                if (host || !Room.locked)
                    Admit(peer, host, now);
                else
                    Challenge(peer);
            }
            else if (message.kind == MessageKind.Password && peer.ExpectedProof != null)
            {
                if (LanProtocol.Match(peer.ExpectedProof, message.text))
                    Admit(peer, false, now);
                else if (++peer.PasswordFailures >= 6)
                    Reject(peer, "密码错误次数过多，请重新加入", now);
                else
                    Challenge(peer);
            }
        }

        private void Challenge(Peer peer)
        {
            string nonce = Guid.NewGuid().ToString("N");
            peer.ExpectedProof = LanProtocol.Proof(password, salt, nonce);
            Send(peer, new Message(MessageKind.Challenge, nonce, peer.PasswordFailures) { extra = salt });
        }

        private void Admit(Peer peer, bool host, double now)
        {
            // Reserve the host's place before its local client completes the handshake.
            if (Room.online >= Room.capacity - (host || peers.Exists(p => p.Member?.host == true) ? 0 : 1) ||
                host && peers.Exists(p => p.Member?.host == true))
            {
                Reject(peer, "服务器已满", now);
                return;
            }

            peer.Member = new LobbyMember { id = ++nextMember, host = host };
            peer.ExpectedProof = null;
            peer.Deadline = double.PositiveInfinity;
            Room.online++;
            Debug.Log($"[LAN server] admitted member={peer.Member.id} host={host} online={Room.online}");
            Send(peer, new Message(MessageKind.Admitted, number: peer.Member.id));
            Publish();
        }

        private static void Reject(Peer peer, string explanation, double now)
        {
            Send(peer, new Message(MessageKind.Rejected, explanation));
            peer.Closing = true;
            peer.Deadline = now + 0.45;
        }

        private void HandleLobby(Peer peer, Message message, double now)
        {
            var member = peer.Member;
            if (trial != null && (message.kind == MessageKind.Claim || message.kind == MessageKind.LeaveSeat))
            {
                Send(peer, new Message(MessageKind.Notice, "双币样例结束后可换座"));
                return;
            }
            switch (message.kind)
            {
                case MessageKind.Claim:
                    if (member.seat >= 0)
                        return;
                    if (message.number < 0 || message.number >= LanProtocol.SeatCount ||
                        peers.Exists(other => other.Member?.seat == message.number))
                    {
                        Send(peer, new Message(MessageKind.Notice, "座位已被占用"));
                        return;
                    }
                    member.seat = message.number;
                    for (int color = 0; color < LanProtocol.Palette.Length; color++)
                    {
                        if (peers.Exists(other => other.Member?.color == color))
                            continue;
                        member.color = color;
                        break;
                    }
                    Publish();
                    break;
                case MessageKind.LeaveSeat:
                    if (member.seat < 0)
                        return;
                    member.seat = member.color = -1;
                    Publish();
                    break;
                case MessageKind.Color:
                    if (member.seat < 0 || message.number < 0 || message.number >= LanProtocol.Palette.Length)
                        return;
                    if (peers.Exists(other => other != peer && other.Member?.color == message.number))
                    {
                        Send(peer, new Message(MessageKind.Notice, "该颜色已被选用"));
                        return;
                    }
                    member.color = message.number;
                    Publish();
                    break;
                case MessageKind.StartTrial:
                    StartTrial(peer, now);
                    break;
                case MessageKind.Shoot:
                    if (trial == null || !int.TryParse(message.text, out int tick) ||
                        !trial.Shoot(member.id, message.number, tick, message.request))
                        Send(peer, new Message(MessageKind.ShotRejected, number: message.number)
                            { request = message.request });
                    break;
                case MessageKind.Chat:
                    string line = LanProtocol.Clean(message.text, 160);
                    if (line.Length > 0)
                        Broadcast(new Message(MessageKind.Chat, line, member.id));
                    break;
            }
        }

        private void StartTrial(Peer requester, double now)
        {
            if (!requester.Member.host || trial != null)
                return;
            Peer left = peers.Find(peer => peer.Member?.seat == 0);
            Peer right = peers.Find(peer => peer.Member?.seat == 1);
            if (left == null || right == null)
            {
                Send(requester, new Message(MessageKind.Notice, "两个座位都有人时才能开始"));
                return;
            }
            trial = new CoinTrialAuthority(++epoch, left.Member.id, right.Member.id, now);
            Send(left, trial.StartMessage(left.Member.id));
            Send(right, trial.StartMessage(right.Member.id));
        }

        private void SendTrial(Message message)
        {
            foreach (var peer in peers)
                if (peer.Member != null && trial.Contains(peer.Member.id))
                    Send(peer, message);
        }

        private void StopTrial(string reason = null)
        {
            if (trial == null)
                return;
            if (reason != null)
                SendTrial(new Message(MessageKind.TrialAborted, reason, trial.Epoch));
            trial.Dispose();
            trial = null;
        }

        internal void Dispose() => StopTrial();

        private void Publish()
        {
            var members = new List<LobbyMember>(Room.online);
            foreach (var peer in peers)
                if (peer.Member != null)
                    members.Add(peer.Member);
            members.Sort((first, second) => first.id.CompareTo(second.id));
            Broadcast(new Message(MessageKind.Lobby)
            {
                lobby = new LobbySnapshot
                {
                    room = Room.name, revision = ++revision, capacity = Room.capacity,
                    seats = LanProtocol.SeatCount, members = members.ToArray()
                }
            });
        }

        private void Broadcast(Message message)
        {
            foreach (var peer in peers)
                if (peer.Member != null)
                    Send(peer, message);
        }

        private static void Send(Peer peer, Message message)
        {
            if (!peer.Link.Send(message))
                peer.Link.Dispose();
        }
    }
}
