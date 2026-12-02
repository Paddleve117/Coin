using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.Menu.Lan
{
    internal sealed class LanServer : MonoBehaviour
    {
        private LanTransport transport;
        private LanDiscovery discovery;
        private LobbyAuthority authority;
        private Action<Scene> finished;

        internal string HostTicket => authority.HostTicket;

        internal void StartRoom(string name, int capacity, string password, ushort port, Action<Scene> finished)
        {
            this.finished = finished;
            transport = LanTransport.Listen(port);
            try { discovery = new LanDiscovery(true); }
            catch
            {
                transport.Dispose();
                transport = null;
                throw;
            }
            authority = new LobbyAuthority(name, capacity, password ?? "", port);
            Debug.Log($"[LAN server] listening discovery={LanProtocol.DiscoveryPort} udp={port} locked={authority.Room.locked}");
        }

        internal void CloseRoom() => authority?.Close(Time.unscaledTimeAsDouble);

        private void Update()
        {
            if (authority == null)
                return;
            double now = Time.unscaledTimeAsDouble;
            transport.Poll();
            while (transport.Accept(out var link))
                authority.Attach(link, now);
            authority.Poll(now);
            if (authority.Open)
                discovery.Respond(authority.Room);
            if (authority.Stopped(now))
            {
                authority = null;
                finished(gameObject.scene);
            }
        }

        private void OnApplicationQuit()
        {
            CloseRoom();
            transport?.Poll();
        }

        private void OnDestroy()
        {
            authority?.Dispose();
            discovery?.Dispose();
            transport?.Dispose();
        }
    }
}
