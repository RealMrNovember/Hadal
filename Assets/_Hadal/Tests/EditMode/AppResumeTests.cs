using System;
using System.Collections.Generic;
using HADAL.Shared.Commands;
using HADAL.Shared.Enums;
using Hadal.Core.Events;
using Hadal.Core.Network;
using Hadal.Data.Config;
using NUnit.Framework;
using UnityEngine;
using NetworkSerializationLayer = Hadal.Core.Network.NetworkSerializationLayer;

namespace Hadal.Tests.EditMode
{
    /// <summary>
    /// ROADMAP §1 mobile: coming back from the background. A short trip changes nothing; a long one rebuilds the socket so
    /// the handshake brings a fresh snapshot (and drops what was queued for the dead one); a very long one also asks the
    /// manifest again, so a release or maintenance that happened meanwhile is seen.
    /// </summary>
    public sealed class AppResumeTests
    {
        private FakeSocket _socket;
        private FakeReconciliation _reconciliation;
        private FakePatch _patch;
        private FakeBus _bus;
        private GameConfigSO _config;
        private NetworkStateReceiver _receiver;

        [SetUp]
        public void SetUp()
        {
            _socket = new FakeSocket();
            _reconciliation = new FakeReconciliation();
            _patch = new FakePatch();
            _bus = new FakeBus();
            _config = ScriptableObject.CreateInstance<GameConfigSO>();
            _receiver = new NetworkStateReceiver(_socket, new NetworkSerializationLayer(), _reconciliation,
                new FakeDispatcher(), new FakeSession(), _bus, _config, new FakeAuth(), _patch);
            _receiver.StartListening();
        }

        [TearDown]
        public void TearDown()
        {
            _receiver.Dispose();
            UnityEngine.Object.DestroyImmediate(_config);
        }

        [TestCase(0, ResumeAction.None)]
        [TestCase(19.9, ResumeAction.None)]
        [TestCase(20, ResumeAction.Reconnect)]
        [TestCase(29 * 60, ResumeAction.Reconnect)]
        [TestCase(30 * 60, ResumeAction.RecheckAndReconnect)]
        [TestCase(3 * 24 * 3600, ResumeAction.RecheckAndReconnect)]
        public void Policy_by_time_away(double seconds, ResumeAction expected) =>
            Assert.AreEqual(expected, AppResumePolicy.Decide(seconds));

        [Test]
        public void A_short_trip_away_keeps_the_socket()
        {
            _receiver.Resume(5);

            Assert.AreEqual(0, _socket.Disconnects);
            Assert.AreEqual(0, _socket.Connects);
            Assert.AreEqual(0, _reconciliation.Resets);
        }

        [Test]
        public void A_long_trip_away_rebuilds_the_socket_and_drops_stale_frames()
        {
            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds); // first connect: the manifest is read once
            var checks = _patch.Checks;
            _socket.Disconnects = _socket.Connects = _reconciliation.Resets = 0;

            _receiver.Resume(90);

            Assert.AreEqual(1, _socket.Disconnects, "the half-open socket is closed");
            Assert.AreEqual(1, _socket.Connects, "and a new one opened at once");
            Assert.AreEqual(1, _reconciliation.Resets, "frames and pending commands of the old socket are dropped");
            Assert.AreEqual(checks, _patch.Checks, "a few minutes away does not re-read the manifest");
            Assert.Contains(typeof(NetworkReconnectingEvent), _bus.Published);
        }

        [Test]
        public void A_very_long_trip_away_checks_for_updates_again()
        {
            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds);
            var checks = _patch.Checks;

            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds + 1);

            Assert.AreEqual(checks + 1, _patch.Checks);
            Assert.AreEqual(2, _socket.Connects);
        }

        [Test]
        public void An_update_required_while_away_stops_the_reconnect()
        {
            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds);
            _patch.Verdict = PatchVerdict.UpdateRequired;
            _socket.Connects = 0;

            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds);

            Assert.AreEqual(0, _socket.Connects);
            Assert.Contains(typeof(ClientUpdateRequiredEvent), _bus.Published);

            _receiver.Resume(AppResumePolicy.RecheckAfterSeconds);
            Assert.AreEqual(0, _socket.Connects, "a blocked client stays blocked");
        }

        private sealed class FakeSocket : IWebSocketClient
        {
            public int Connects;
            public int Disconnects;
            private bool _open;
            public bool IsConnected => _open;
            public WebSocketConnectionState ConnectionState => _open ? WebSocketConnectionState.Open : WebSocketConnectionState.Closed;
            public event Action OnConnected { add { } remove { } }
            public event Action OnDisconnected { add { } remove { } }
            public event Action<byte[]> OnMessageReceived { add { } remove { } }
            public void Connect(string url) { Connects++; _open = true; }
            public void Send(byte[] data) { }
            public void Disconnect() { Disconnects++; _open = false; }
            public void DispatchMessageQueue() { }
        }

        private sealed class FakeSession : IGatewaySessionState
        {
            public bool IsHandshakeComplete => false;
            public event Action HandshakeCompleted { add { } remove { } }
            public void CompleteHandshake() { }
            public void Reset() { }
        }

        private sealed class FakeReconciliation : ICommandReconciliationSystem
        {
            public int Resets;
            public void EnqueueInbound(NetworkInboundPacket packet) { }
            public void RegisterPendingCommand(string commandId, ulong clientSequence, CommandType commandType) { }
            public void ProcessQueue() { }
            public void ResetForReconnect() => Resets++;
        }

        private sealed class FakeDispatcher : ICommandDispatcher
        {
            public void Dispatch<T>(T command) where T : ICommand { }
            public void DispatchHandshake<T>(T command) where T : ICommand { }
            public void FlushBuffer() { }
        }

        private sealed class FakeAuth : IAuthService
        {
            public string AccountId => "test";
            public System.Threading.Tasks.Task<string> GetAccessTokenAsync() => System.Threading.Tasks.Task.FromResult("token");
            public void InvalidateAccessToken() { }
        }

        private sealed class FakePatch : IPatchService
        {
            public int Checks;
            public PatchVerdict Verdict = PatchVerdict.Ok;

            public System.Threading.Tasks.Task<(PatchVerdict Verdict, HADAL.Shared.Auth.VersionManifest Manifest)> CheckAsync()
            {
                Checks++;
                return System.Threading.Tasks.Task.FromResult((Verdict, new HADAL.Shared.Auth.VersionManifest
                {
                    minClientVersion = "0.0.1", latestClientVersion = "0.0.1"
                }));
            }

            public System.Threading.Tasks.Task SyncCatalogAsync(HADAL.Shared.Auth.VersionManifest manifest) =>
                System.Threading.Tasks.Task.CompletedTask;
        }

        private sealed class FakeBus : ILocalEventBus
        {
            public List<Type> Published { get; } = new();
            public void Subscribe<T>(Action<T> handler) { }
            public void Unsubscribe<T>(Action<T> handler) { }
            public void Publish<T>(T payload) => Published.Add(typeof(T));
        }
    }
}
