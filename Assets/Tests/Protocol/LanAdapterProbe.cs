#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Coin.Menu.Lan
{
    public static class LanAdapterProbe
    {
        public static void Verify()
        {
            const string invite = "test-invite";
            const string route = "friend-presence/room-42";
            var authority = new LobbyAuthority("Adapter probe", 4, "coin583", LanProtocol.SessionPort);
            var registry = new JoinAdapters();
            var attempts = new List<MemoryLink>();
            registry.Register(invite, destination =>
            {
                Check(destination == route, "The transport did not receive the opaque invitation route");
                var client = new MemoryLink();
                var server = new MemoryLink { Other = client };
                client.Other = server;
                attempts.Add(client);
                authority.Attach(server, 0);
                return client;
            });

            using var host = new LobbyClient(registry);
            using var guest = new LobbyClient(registry);
            using var pending = new LobbyClient(registry);
            var target = new JoinTarget(invite, route);
            Check(host.Begin(target, 0, authority.HostTicket), "Host could not start its own session");
            Pump(authority, host);
            Check(host.State == JoinState.Admitted && authority.Room.online == 1, "Host did not join");

            Check(guest.Begin(target, 0), "Invitation could not join");
            Check(!guest.Begin(target, 0), "A second click opened another attempt");
            Pump(authority, guest);
            Check(guest.State == JoinState.Password && guest.Snapshot == null, "Server did not gate the invitation");
            Check(!guest.Request(MessageKind.Chat, text: "Before admission"), "Chat was allowed before admission");
            guest.Submit("wrong", 0);
            Pump(authority, guest);
            Check(guest.State == JoinState.Password && guest.PrematureLobbyMessages == 0,
                "Incorrect password bypassed admission");
            guest.Submit("coin583", 0);
            Pump(authority, guest);
            Check(guest.State == JoinState.Admitted && guest.Snapshot.members.Length == 2 &&
                guest.PrematureLobbyMessages == 0, "Retry did not reach the common lobby");

            pending.Begin(target, 0);
            Pump(authority, pending);
            pending.Submit("coin583", 0);
            authority.Poll(0);
            var abandoned = attempts[2];
            Check(abandoned.Waiting == 2 && authority.Room.online == 3,
                "The server did not enqueue admission and lobby while the client was still waiting");
            pending.Cancel("Probe cancellation");
            pending.Poll(0);
            Check(pending.State == JoinState.Idle && pending.Snapshot == null && abandoned.Waiting == 2,
                "A queued admission from an abandoned attempt reached the client");
            authority.Poll(0);
            Check(authority.Room.online == 2, "Cancellation did not free capacity");

            var chat = new List<Message>();
            guest.Received += message => { if (message.kind == MessageKind.Chat) chat.Add(message); };
            var duplicated = new Message(MessageKind.Chat, "<b>plain text</b>") { request = 100 };
            attempts[1].Send(duplicated);
            attempts[1].Send(duplicated);
            Pump(authority, guest);
            Check(chat.Count == 1 && chat[0].text == "<b>plain text</b>", "Repeated request changed chat twice");
            authority.Close(0);
            guest.Poll(0);
            Check(guest.State == JoinState.Idle && guest.Snapshot == null, "Close did not clear the shared session");
            Debug.Log("[LAN probe] PASS invitation, duplicate click, wrong password, retry, zero lobby before admission, " +
                "cancel vs queued success, capacity release, repeated request, and host close");
        }

        private static void Pump(LobbyAuthority authority, LobbyClient client)
        {
            client.Poll(0);
            authority.Poll(0);
            client.Poll(0);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private sealed class MemoryLink : ILanLink
        {
            private readonly Queue<Message> incoming = new();
            internal MemoryLink Other;
            internal int Waiting => incoming.Count;
            public bool Connected => !Closed;
            public bool Closed { get; private set; }

            public bool Send(Message message)
            {
                if (Closed)
                    return false;
                Other.incoming.Enqueue(JsonUtility.FromJson<Message>(JsonUtility.ToJson(message)));
                return true;
            }

            public bool Receive(out Message message) => incoming.TryDequeue(out message);
            public void Poll() { }

            public void Dispose()
            {
                Closed = true;
                Other.Closed = true;
            }
        }
    }
}
#endif
