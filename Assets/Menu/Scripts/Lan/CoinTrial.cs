using System;
using System.Collections.Generic;
using UnityEngine;

namespace Coin.Menu.Lan
{
    internal sealed class CoinTrialAuthority : IDisposable
    {
        private readonly CoinWorld world = new();
        private readonly int[] members;
        private readonly CoinFrame[] history = new CoinFrame[CoinWorld.Duration + 1];
        private readonly int[] shotTicks = { 0, 0 };
        private readonly int[] shotRequests = { 0, 0 };
        private readonly List<CoinFrame> batch = new();
        private int confirmed;
        private int live;
        private double nextStep;

        internal int Epoch { get; }
        internal bool Running => confirmed < CoinWorld.Duration;

        internal CoinTrialAuthority(int epoch, int leftMember, int rightMember, double now)
        {
            Epoch = epoch;
            members = new[] { leftMember, rightMember };
            nextStep = now + CoinWorld.StepSeconds;
            history[0] = world.Capture();
            history[0].hash = history[0].CalculateHash();
            Debug.Log($"[coins server] epoch={epoch} config={CoinWorld.Configuration} seats={leftMember},{rightMember}");
        }

        internal bool Contains(int id) => id == members[0] || id == members[1];

        internal Message StartMessage(int memberId) => new(MessageKind.TrialStarted, CoinWorld.Configuration, Epoch)
        {
            frames = new[] { history[0] }, seat = Array.IndexOf(members, memberId)
        };

        internal bool Shoot(int member, int epoch, int tick, int request)
        {
            int seat = Array.IndexOf(members, member);
            if (epoch != Epoch || seat < 0 || shotTicks[seat] != 0 || tick <= confirmed ||
                tick > Math.Min(live + CoinWorld.MaxInputLead, CoinWorld.Duration))
            {
                if (CoinTrialDiagnostics.Enabled)
                    Debug.Log($"[coins server] reject epoch={epoch} seat={seat} id={request} tick={tick} " +
                        $"live={live} confirmed={confirmed}");
                return false;
            }

            shotTicks[seat] = tick;
            shotRequests[seat] = request;
            Debug.Log($"[coins server] input seat={seat} id={request} tick={tick} live={live} confirmed={confirmed}");
            if (tick <= world.Tick)
            {
                int through = world.Tick;
                world.Restore(history[tick - 1]);
                while (world.Tick < through)
                    Simulate();
                Debug.Log($"[coins server] late rollback epoch={Epoch} restore={tick - 1} replay={through - tick + 1}");
            }
            return true;
        }

        internal void Poll(double now, Action<Message> send)
        {
            for (int steps = 0; steps < 8 && Running && now >= nextStep; steps++)
            {
                nextStep += CoinWorld.StepSeconds;
                live++;
                if (world.Tick < CoinWorld.Duration)
                    Simulate();
                int seal = Math.Min(live - CoinWorld.ConfirmDelay, CoinWorld.Duration);
                if (seal <= confirmed)
                    continue;

                CoinFrame frame = history[++confirmed];
                if (CoinTrialDiagnostics.Enabled)
                    Debug.Log($"[coins server] confirm epoch={Epoch} tick={confirmed} hash={frame.hash} " +
                        $"commands={frame.leftShot},{frame.rightShot} contact={frame.contact.phase}");
                batch.Add(frame);
                if (batch.Count >= 4 || !Running)
                {
                    send(new Message(MessageKind.TrialFrames, number: Epoch) { frames = batch.ToArray() });
                    batch.Clear();
                }
                if (!Running)
                    Debug.Log($"[coins server] final epoch={Epoch} tick={confirmed} hash={frame.hash}");
            }
        }

        private void Simulate()
        {
            int tick = world.Tick + 1;
            var frame = world.Step(shotTicks[0] == tick ? shotRequests[0] : 0,
                shotTicks[1] == tick ? shotRequests[1] : 0);
            frame.hash = frame.CalculateHash();
            history[tick] = frame;
        }

        public void Dispose() => world.Dispose();
    }

    internal sealed class CoinTrialPrediction : IDisposable
    {
        private readonly CoinWorld world = new();
        private readonly CoinFrame[] predicted = new CoinFrame[CoinWorld.Duration + 1];
        private readonly int seat;
        private int pendingTick;
        private int pendingRequest;
        private bool shot;
        private bool firstDifference;
        private CoinFrame confirmed;
        private double nextStep;

        internal int Epoch { get; }
        internal bool Complete => confirmed.tick == CoinWorld.Duration;
        internal CoinFrame Current => predicted[world.Tick];
        internal bool CanShoot => seat >= 0 && !shot && world.Tick < CoinWorld.Duration - 1;

        internal CoinTrialPrediction(Message start, double now)
        {
            Epoch = start.number;
            seat = start.seat;
            confirmed = start.frames[0];
            world.Restore(confirmed);
            predicted[0] = world.Capture();
            nextStep = now + CoinWorld.StepSeconds;
            Debug.Log($"[coins client] epoch={Epoch} config={CoinWorld.Configuration} seat={seat}");
        }

        internal bool Shoot(Func<int, int, int> send)
        {
            if (!CanShoot)
                return false;

            int tick = world.Tick + 1;
            int request = send(Epoch, tick);
            if (request == 0)
                return false;
            shot = true;
            pendingTick = tick;
            pendingRequest = request;
            Simulate();
            nextStep += CoinWorld.StepSeconds;
            Debug.Log($"[coins client] predicted input seat={seat} id={request} tick={tick} immediately; " +
                $"velocity={(seat == 0 ? Current.left.velocity : Current.right.velocity)}");
            return true;
        }

        internal void Poll(double now)
        {
            int upper = Math.Min(CoinWorld.Duration, confirmed.tick + CoinWorld.ConfirmDelay + 16);
            for (int steps = 0; steps < 8 && world.Tick < upper && now >= nextStep; steps++)
            {
                nextStep += CoinWorld.StepSeconds;
                Simulate();
            }
        }

        internal void Confirm(CoinFrame frame)
        {
            if (frame.tick != confirmed.tick + 1 || frame.tick > CoinWorld.Duration ||
                frame.CalculateHash() != frame.hash)
                throw new InvalidOperationException("The authority snapshot did not pass verification");
            while (world.Tick < frame.tick)
                Simulate();
            CoinFrame candidate = predicted[frame.tick];
            string predictedHash = candidate.CalculateHash();
            if (CoinTrialDiagnostics.Enabled)
                Debug.Log($"[coins client] confirm epoch={Epoch} tick={frame.tick} predicted={predictedHash} server={frame.hash} " +
                    $"commands={candidate.leftShot},{candidate.rightShot}/{frame.leftShot},{frame.rightShot} " +
                    $"contact={candidate.contact.phase}/{frame.contact.phase}");

            if (!firstDifference && predictedHash != frame.hash)
            {
                firstDifference = true;
                Debug.Log($"[coins client] FIRST_DIVERGENCE epoch={Epoch} tick={frame.tick} " +
                    $"predicted={JsonUtility.ToJson(candidate)} authority={JsonUtility.ToJson(frame)}");
            }

            // Confirmed input is present exactly once in the authority baseline.
            if (pendingRequest != 0 &&
                ((seat == 0 ? frame.leftShot : frame.rightShot) == pendingRequest || pendingTick <= frame.tick))
            {
                pendingRequest = pendingTick = 0;
                shot = (seat == 0 ? frame.leftShot : frame.rightShot) != 0;
            }
            confirmed = frame;
            if (predictedHash != frame.hash)
                Reconcile(frame);
            if (Complete)
                Debug.Log($"[coins client] final epoch={Epoch} tick={frame.tick} corrected={Current.CalculateHash()} server={frame.hash}");
        }

        internal void Reject(int request)
        {
            if (request != pendingRequest)
                return;
            pendingRequest = pendingTick = 0;
            shot = false;
            Reconcile(confirmed);
        }

        private void Reconcile(CoinFrame frame)
        {
            int target = world.Tick;
            world.Restore(frame);
            var restored = world.Capture();
            predicted[frame.tick] = restored;
            while (world.Tick < target)
                Simulate();
            if (CoinTrialDiagnostics.Enabled || frame.tick == CoinWorld.Duration)
                Debug.Log($"[coins client] reconcile epoch={Epoch} tick={frame.tick} replay={target - frame.tick} " +
                    $"pending={pendingRequest} restored={restored.CalculateHash()} server={frame.hash}");
        }

        private void Simulate()
        {
            int input = world.Tick + 1 == pendingTick ? pendingRequest : 0;
            var frame = world.Step(seat == 0 ? input : 0, seat == 1 ? input : 0);
            predicted[frame.tick] = frame;
        }

        public void Dispose() => world.Dispose();
    }

    internal static class CoinTrialDiagnostics
    {
        internal static readonly bool LobbyUi =
            Array.IndexOf(Environment.GetCommandLineArgs(), "-coinLanTrace") >= 0;
        internal static readonly bool Enabled =
            Array.IndexOf(Environment.GetCommandLineArgs(), "-coinTrialTrace") >= 0;
        internal static readonly bool SimulateLink =
            Array.IndexOf(Environment.GetCommandLineArgs(), "-coinTrialImpair") >= 0;
    }
}
