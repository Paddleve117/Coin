using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

namespace Coin.Menu.Lan
{
    internal interface ILanLink : IDisposable
    {
        bool Connected { get; }
        bool Closed { get; }
        void Poll();
        bool Send(Message message);
        bool Receive(out Message message);
    }

    internal sealed class JoinAdapters
    {
        private readonly Dictionary<string, Func<string, ILanLink>> adapters = new(StringComparer.Ordinal);

        internal void Register(string key, Func<string, ILanLink> open) => adapters.Add(key, open);
        internal ILanLink Open(JoinTarget target) => adapters[target.Adapter](target.Route);
    }

    internal sealed class LanTransport : IDisposable
    {
        private NetworkDriver driver;
        private readonly NetworkPipeline reliable;
        private readonly bool listening;
        private readonly Dictionary<NetworkConnection, Link> links = new();
        private readonly Queue<ILanLink> accepted = new();

        private LanTransport(bool listening)
        {
            this.listening = listening;
            var settings = new NetworkSettings(Allocator.Temp);
            settings.WithNetworkConfigParameters(connectTimeoutMS: 400, maxConnectAttempts: 10,
                disconnectTimeoutMS: 4500, heartbeatTimeoutMS: 800, sendQueueCapacity: 256,
                receiveQueueCapacity: 256);
            settings.WithFragmentationStageParameters(payloadCapacity: LanProtocol.MaxMessageBytes);
            settings.WithReliableStageParameters(windowSize: 64);
            bool impair = CoinTrialDiagnostics.SimulateLink && !listening;
            settings.WithSimulatorStageParameters(maxPacketCount: impair ? 96 : 1, maxPacketSize: 1472,
                packetDelayMs: impair ? 55 : 0, packetJitterMs: impair ? 13 : 0,
                packetDropInterval: impair ? 9 : 0, randomSeed: 583);
            driver = NetworkDriver.Create(new UDPNetworkInterface(), settings);
            settings.Dispose();
            reliable = driver.CreatePipeline(typeof(FragmentationPipelineStage),
                typeof(ReliableSequencedPipelineStage), typeof(SimulatorPipelineStage));
            if (impair)
                Debug.Log("[LAN transport] Unity Transport simulator 55ms ±13ms; drop every 9th packet; seed 583");
        }

        internal static LanTransport Listen(ushort port)
        {
            var transport = new LanTransport(true);
            if (transport.driver.Bind(NetworkEndpoint.AnyIpv4.WithPort(port)) == 0 &&
                transport.driver.Listen() == 0)
                return transport;
            transport.Dispose();
            throw new InvalidOperationException("无法启动会话端口");
        }

        internal static ILanLink Connect(string route)
        {
            if (!JoinTarget.TryParseIpv4(route, out var address, out var port))
                throw new ArgumentException("请输入有效的 IPv4:端口");
            var transport = new LanTransport(false);
            var connection = transport.driver.Connect(NetworkEndpoint.Parse(address.ToString(), port));
            if (connection.IsCreated)
            {
                var link = new Link(transport, connection, false);
                transport.links.Add(connection, link);
                return link;
            }
            transport.Dispose();
            throw new InvalidOperationException("无法创建连接");
        }

        internal bool Accept(out ILanLink link) => accepted.TryDequeue(out link);

        internal void Poll()
        {
            if (!driver.IsCreated)
                return;

            driver.ScheduleUpdate().Complete();
            if (listening)
            {
                NetworkConnection incomingConnection;
                while ((incomingConnection = driver.Accept()).IsCreated)
                {
                    if (links.Count >= 40)
                    {
                        driver.Disconnect(incomingConnection);
                        continue;
                    }
                    var link = new Link(this, incomingConnection, true);
                    links.Add(incomingConnection, link);
                    accepted.Enqueue(link);
                }
            }

            NetworkEvent.Type type;
            while ((type = driver.PopEvent(out var connection, out var reader)) != NetworkEvent.Type.Empty)
            {
                if (!links.TryGetValue(connection, out var link))
                    continue;
                switch (type)
                {
                    case NetworkEvent.Type.Connect:
                        link.Connected = true;
                        break;
                    case NetworkEvent.Type.Data:
                        link.Read(ref reader);
                        break;
                    case NetworkEvent.Type.Disconnect:
                        link.Closed = true;
                        break;
                }
            }
            foreach (var link in links.Values)
                link.Flush();
            driver.ScheduleFlushSend().Complete();
        }

        public void Dispose()
        {
            if (!driver.IsCreated)
                return;
            foreach (var connection in links.Keys)
                driver.Disconnect(connection);
            driver.ScheduleFlushSend().Complete();
            driver.Dispose();
            links.Clear();
            accepted.Clear();
        }

        private sealed class Link : ILanLink
        {
            private readonly LanTransport owner;
            private readonly NetworkConnection connection;
            private readonly Queue<Message> incoming = new();
            private readonly Queue<byte[]> outgoing = new();

            public bool Connected { get; set; }
            public bool Closed { get; set; }

            internal Link(LanTransport owner, NetworkConnection connection, bool connected)
            {
                this.owner = owner;
                this.connection = connection;
                Connected = connected;
            }

            public void Poll() => owner.Poll();
            public bool Receive(out Message message) => incoming.TryDequeue(out message);

            public bool Send(Message message)
            {
                if (!Connected || Closed || outgoing.Count >= 128)
                    return false;
                byte[] bytes = LanProtocol.Utf8.GetBytes(JsonUtility.ToJson(message));
                if (bytes.Length > LanProtocol.MaxMessageBytes)
                    return false;
                outgoing.Enqueue(bytes);
                return true;
            }

            internal void Read(ref DataStreamReader reader)
            {
                if (Closed || reader.Length <= 0 || reader.Length > LanProtocol.MaxMessageBytes || incoming.Count >= 128)
                {
                    Closed = true;
                    return;
                }
                try
                {
                    var bytes = new byte[reader.Length];
                    for (int i = 0; i < bytes.Length; i++)
                        bytes[i] = reader.ReadByte();
                    var message = JsonUtility.FromJson<Message>(LanProtocol.Utf8.GetString(bytes));
                    if (message != null)
                        incoming.Enqueue(message);
                }
                catch (ArgumentException)
                {
                    Closed = true;
                }
            }

            internal void Flush()
            {
                while (!Closed && outgoing.TryPeek(out byte[] bytes))
                {
                    if (owner.driver.BeginSend(owner.reliable, connection, out var writer, bytes.Length) != 0)
                        break;
                    foreach (byte value in bytes)
                        writer.WriteByte(value);
                    if (owner.driver.EndSend(writer) < 0)
                        break;
                    outgoing.Dequeue();
                }
            }

            public void Dispose()
            {
                if (!owner.listening)
                {
                    owner.Dispose();
                    Closed = true;
                    return;
                }
                owner.links.Remove(connection);
                owner.driver.Disconnect(connection);
                Closed = true;
            }
        }
    }
}
