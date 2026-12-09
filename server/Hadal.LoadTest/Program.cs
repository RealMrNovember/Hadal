using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using HADAL.Shared.Auth;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Protocol;
using HADAL.Shared.Serialization;
using HADAL.Shared.Simulation;

namespace Hadal.LoadTest
{
    /// <summary>
    /// Load test bots: each bot is a guest account that logs in over HTTP, opens the gameplay WebSocket and plays a
    /// command mix (build, upgrade, world map, gather, sonar dive, optional chat) with think time, the way a phone does.
    /// Reports login and per-command latency percentiles, rejections, timeouts and drops. Test box only: it refuses a
    /// non-local server unless told otherwise, and can delete its accounts afterwards.
    /// </summary>
    public static class Program
    {
        public static async Task<int> Main(string[] args)
        {
            Options options;
            try
            {
                options = Options.Parse(args);
            }
            catch (ArgumentException e)
            {
                Console.Error.WriteLine(e.Message);
                Console.Error.WriteLine(Options.Usage);
                return 2;
            }

            var host = options.Url.Host;
            if (!options.AllowRemote && host is not ("localhost" or "127.0.0.1" or "::1"))
            {
                Console.Error.WriteLine($"Refusing to load {host}: bots only run against a local test gateway (pass --allow-remote for another test host).");
                return 2;
            }

            var stats = new Stats();
            using var http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 256 }) { BaseAddress = options.Url, Timeout = TimeSpan.FromSeconds(30) };
            using var stop = new CancellationTokenSource(options.Duration + options.Ramp);
            Console.WriteLine($"{options.Bots} bots against {options.Url} for {options.Duration.TotalMinutes:0.#} min (ramp {options.Ramp.TotalSeconds:0} s, think {options.ThinkSeconds} s, chat {(options.Chat ? "on" : "off")})");

            var clock = Stopwatch.StartNew();
            var bots = new List<Task>();
            var accounts = new ConcurrentBag<string>();
            for (var i = 0; i < options.Bots; i++)
            {
                var bot = new Bot(i, options, http, stats, accounts);
                bots.Add(Task.Run(() => bot.RunAsync(stop.Token)));
                var due = TimeSpan.FromTicks(options.Ramp.Ticks * (i + 1) / options.Bots) - clock.Elapsed;
                if (due > TimeSpan.Zero)
                    await Task.Delay(due);
            }

            using var progress = new Timer(_ => Console.WriteLine(stats.Line(clock.Elapsed)), null, 10_000, 10_000);
            await Task.WhenAll(bots);
            progress.Dispose();
            Console.WriteLine();
            Console.WriteLine(stats.Report(clock.Elapsed));
            if (!string.IsNullOrEmpty(options.Out))
                await File.WriteAllTextAsync(options.Out, stats.Json(options, clock.Elapsed));

            if (options.Cleanup)
            {
                var deleted = 0;
                foreach (var token in accounts)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, AuthRoutes.AccountDelete)
                    {
                        Content = JsonContent.Create(new DeleteAccountRequest { confirm = "DELETE" }, options: Bot.Json)
                    };
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    var response = await http.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                        deleted++;
                    else if (response.StatusCode == HttpStatusCode.TooManyRequests)
                        Console.Error.WriteLine("cleanup rate-limited: raise Auth__AccountRequestsPerMinute on the test gateway");
                }

                Console.WriteLine($"cleanup: deleted {deleted}/{accounts.Count} bot accounts");
            }

            return stats.Failed(options) ? 1 : 0;
        }
    }

    public sealed class Options
    {
        public const string Usage =
            "usage: Hadal.LoadTest --url http://127.0.0.1:19001 [--bots 100] [--minutes 5] [--ramp 60] [--think 6] [--chat] [--cleanup] [--out result.json] [--allow-remote]";

        public Uri Url { get; private set; } = new("http://127.0.0.1:19001");
        public int Bots { get; private set; } = 100;
        public TimeSpan Duration { get; private set; } = TimeSpan.FromMinutes(5);
        public TimeSpan Ramp { get; private set; } = TimeSpan.FromSeconds(60);
        public double ThinkSeconds { get; private set; } = 6;
        public bool Chat { get; private set; }
        public bool Cleanup { get; private set; }
        public bool AllowRemote { get; private set; }
        public string Out { get; private set; } = string.Empty;

        public static Options Parse(string[] args)
        {
            var o = new Options();
            for (var i = 0; i < args.Length; i++)
            {
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
                switch (args[i])
                {
                    case "--url": o.Url = new Uri(Next()); break;
                    case "--bots": o.Bots = Math.Clamp(int.Parse(Next()), 1, 5000); break;
                    case "--minutes": o.Duration = TimeSpan.FromMinutes(double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture)); break;
                    case "--ramp": o.Ramp = TimeSpan.FromSeconds(double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture)); break;
                    case "--think": o.ThinkSeconds = Math.Max(0.2, double.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture)); break;
                    case "--chat": o.Chat = true; break;
                    case "--cleanup": o.Cleanup = true; break;
                    case "--allow-remote": o.AllowRemote = true; break;
                    case "--out": o.Out = Next(); break;
                    default: throw new ArgumentException("unknown option " + args[i]);
                }
            }

            return o;
        }
    }

    /// <summary>One simulated player.</summary>
    public sealed class Bot
    {
        internal static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
        private static readonly ProtobufNetNetworkSerializer Serializer = new();
        private static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(10);

        private readonly int _index;
        private readonly Options _options;
        private readonly HttpClient _http;
        private readonly Stats _stats;
        private readonly ConcurrentBag<string> _accounts;
        private readonly Random _random;
        private readonly ConcurrentDictionary<string, TaskCompletionSource<CommandAckDto>> _pending = new();
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private ClientWebSocket? _socket;
        private ulong _sequence;
        private string _building = string.Empty;
        private string _node = string.Empty;
        private volatile bool _snapshot;

        public Bot(int index, Options options, HttpClient http, Stats stats, ConcurrentBag<string> accounts)
        {
            _index = index;
            _options = options;
            _http = http;
            _stats = stats;
            _accounts = accounts;
            _random = new Random(index * 7919 + 17);
        }

        public async Task RunAsync(CancellationToken stop)
        {
            try
            {
                var token = await LoginAsync(stop);
                if (token == null)
                    return;
                _accounts.Add(token);
                if (!await ConnectAsync(token, stop))
                    return;
                await PlayAsync(stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
            }
            catch (Exception e)
            {
                _stats.Error("bot:" + e.GetType().Name);
            }
            finally
            {
                if (_socket is { State: WebSocketState.Open })
                {
                    try
                    {
                        using var close = new CancellationTokenSource(3000);
                        await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", close.Token);
                    }
                    catch
                    {
                        // the server may already be gone
                    }
                }

                _socket?.Dispose();
            }
        }

        private async Task<string?> LoginAsync(CancellationToken stop)
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var watch = Stopwatch.StartNew();
                var response = await _http.PostAsJsonAsync(AuthRoutes.Guest,
                    new GuestLoginRequest { deviceId = $"loadtest-{_index}", clientVersion = "loadtest" }, Json, stop);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    _stats.Error("guest:429");
                    await Task.Delay(TimeSpan.FromSeconds(5 * (attempt + 1)), stop);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    _stats.Error("guest:" + (int)response.StatusCode);
                    return null;
                }

                var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(Json, stop);
                _stats.Record("http:guest", watch.Elapsed);
                return auth?.accessToken;
            }

            return null;
        }

        private async Task<bool> ConnectAsync(string token, CancellationToken stop)
        {
            var watch = Stopwatch.StartNew();
            _socket = new ClientWebSocket();
            var ws = new UriBuilder(_options.Url) { Scheme = _options.Url.Scheme == "https" ? "wss" : "ws", Path = "gateway" }.Uri;
            await _socket.ConnectAsync(ws, stop);
            // Like the game, the handshake carries the game language, so even the first event list comes in one language.
            var auth = new ClientAuthCommand
            {
                CommandId = "auth", ClientSchemaVersion = SchemaVersion.Current, ClientVersion = "loadtest", AccessToken = token, Language = "en"
            };
            await SendAsync(EnvelopeBuilder.WrapCommand(auth, CommandType.ClientAuth, Serializer.Serialize(auth)), stop);

            var ack = await ReceiveAsync(stop);
            if (ack?.HandshakeAck is not { Accepted: true })
            {
                _stats.Error("handshake:" + (ack?.HandshakeAck?.Reason ?? "none"));
                return false;
            }

            _ = Task.Run(() => ReceiveLoopAsync(stop), CancellationToken.None);
            while (!_snapshot && watch.Elapsed < AckTimeout)
                await Task.Delay(20, stop);
            if (!_snapshot)
            {
                _stats.Error("snapshot:timeout");
                return false;
            }

            _stats.Record("ws:login", watch.Elapsed);
            _stats.Online(+1);
            return true;
        }

        private async Task PlayAsync(CancellationToken stop)
        {
            try
            {
                // Notification choices without a language: the handshake's must hold (KNOWN_ISSUES #19 measured this).
                await CommandAsync("prefs", CommandType.SetNotificationPrefs, new SetNotificationPrefsCommand
                {
                    Prefs = new NotificationPrefsDto { UtcOffsetMinutes = 180 }
                }, stop);

                // Every new base starts the same way: an Oxygen Plant, finished (the first construction is free).
                var placed = await CommandAsync("place", CommandType.PlaceBuilding, new PlaceBuildingCommand
                {
                    BuildingDefinitionId = "oxygen_plant", RingIndex = 1, SectorIndex = 0
                }, stop);
                if (placed != null && _building.Length > 0)
                    await CommandAsync("finish", CommandType.FinishConstruction, new FinishConstructionCommand { BuildingEntityId = _building }, stop);
                await CommandAsync("world", CommandType.ViewWorld, new ViewWorldCommand { X = -1, Y = -1 }, stop);

                while (!stop.IsCancellationRequested && _socket is { State: WebSocketState.Open })
                {
                    var think = _options.ThinkSeconds * (0.5 + _random.NextDouble());
                    await Task.Delay(TimeSpan.FromSeconds(think), stop);
                    var roll = _random.Next(100);
                    if (roll < 25)
                        await CommandAsync("world", CommandType.ViewWorld, new ViewWorldCommand { X = -1, Y = -1 }, stop);
                    else if (roll < 40)
                        await CommandAsync("dive:view", CommandType.Dive, new DiveCommand { Action = DiveActions.View }, stop);
                    else if (roll < 60)
                        await DiveAsync(stop);
                    else if (roll < 75 && _node.Length > 0)
                        await CommandAsync("gather", CommandType.MarchGather, new MarchGatherCommand { NodeId = _node }, stop);
                    else if (roll < 90 && _building.Length > 0)
                        await CommandAsync("upgrade", CommandType.UpgradeBuilding, new UpgradeBuildingCommand { BuildingEntityId = _building }, stop);
                    else if (_options.Chat)
                        await CommandAsync("chat", CommandType.SendChat, new SendChatCommand { Channel = (int)ChatChannel.World, Text = $"bot {_index} {_sequence}" }, stop);
                    else
                        await CommandAsync("dive:view", CommandType.Dive, new DiveCommand { Action = DiveActions.View }, stop);
                }
            }
            finally
            {
                _stats.Online(-1);
            }
        }

        /// <summary>The free sonar descent: start, go down a row, choose, surface.</summary>
        private async Task DiveAsync(CancellationToken stop)
        {
            var start = await CommandAsync("dive:start", CommandType.Dive, new DiveCommand { Action = DiveActions.Start, Chapter = 0 }, stop);
            if (start?.Result != CommandResultCode.Accepted)
            {
                await CommandAsync("dive:surface", CommandType.Dive, new DiveCommand { Action = DiveActions.Surface }, stop);
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(_options.ThinkSeconds * 0.3), stop);
            await CommandAsync("dive:surface", CommandType.Dive, new DiveCommand { Action = DiveActions.Surface }, stop);
        }

        private async Task<CommandAckDto?> CommandAsync<T>(string name, CommandType type, T command, CancellationToken stop) where T : ICommand
        {
            var id = $"lt{_index}-{++_sequence}";
            // Every command type has settable CommandId / ClientSequence; the shared interface only reads them.
            typeof(T).GetProperty(nameof(ICommand.CommandId))!.SetValue(command, id);
            typeof(T).GetProperty(nameof(ICommand.ClientSequence))!.SetValue(command, _sequence);
            var waiter = new TaskCompletionSource<CommandAckDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = waiter;
            var watch = Stopwatch.StartNew();
            try
            {
                await SendAsync(EnvelopeBuilder.WrapCommand(command, type, Serializer.Serialize(command)), stop);
                var done = await Task.WhenAny(waiter.Task, Task.Delay(AckTimeout, stop));
                if (done != waiter.Task)
                {
                    _stats.Error(name + ":timeout");
                    return null;
                }

                var ack = waiter.Task.Result;
                _stats.Record(name, watch.Elapsed);
                if (ack.Result != CommandResultCode.Accepted)
                    _stats.Rejected(name, ack.Reason);
                return ack;
            }
            catch (WebSocketException)
            {
                _stats.Error(name + ":socket");
                return null;
            }
            finally
            {
                _pending.TryRemove(id, out _);
            }
        }

        private async Task ReceiveLoopAsync(CancellationToken stop)
        {
            try
            {
                while (_socket is { State: WebSocketState.Open } && !stop.IsCancellationRequested)
                {
                    var message = await ReceiveAsync(stop);
                    if (message == null)
                        break;
                    if (message.Snapshot != null)
                    {
                        _snapshot = true;
                        continue;
                    }

                    if (message.Delta == null)
                        continue;
                    var delta = Serializer.Deserialize<StateDelta>(message.Delta.Payload);
                    foreach (var change in delta.Changes)
                    {
                        _stats.EntityBytes(change.EntityId, change.Payload.Length);
                        if (change.EntityId.StartsWith(EntityIds.Command, StringComparison.Ordinal))
                        {
                            var ack = Serializer.Deserialize<CommandAckDto>(change.Payload);
                            if (_pending.TryGetValue(ack.CommandId, out var waiter))
                                waiter.TrySetResult(ack);
                        }
                        else if (change.EntityId.StartsWith(EntityIds.Building, StringComparison.Ordinal) && change.Kind == EntityChangeKind.Create
                                 && _building.Length == 0)
                        {
                            _building = Serializer.Deserialize<BuildingStateDto>(change.Payload).EntityId;
                        }
                        else if (change.EntityId == EntityIds.WorldView)
                        {
                            var view = Serializer.Deserialize<WorldViewDto>(change.Payload);
                            var near = view.Nodes.Where(n => n.Remaining > 0)
                                .OrderBy(n => Math.Abs(n.X - view.MyX) + Math.Abs(n.Y - view.MyY)).FirstOrDefault();
                            _node = near?.Id ?? string.Empty;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                if (!stop.IsCancellationRequested)
                    _stats.Error("recv:" + e.GetType().Name);
            }

            if (!stop.IsCancellationRequested)
                _stats.Error("dropped");
        }

        private async Task SendAsync(CommandEnvelope envelope, CancellationToken stop)
        {
            var bytes = Serializer.Serialize(envelope);
            await _sendLock.WaitAsync(stop);
            try
            {
                await _socket!.SendAsync(bytes, WebSocketMessageType.Binary, true, stop);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        private async Task<ServerMessage?> ReceiveAsync(CancellationToken stop)
        {
            var buffer = new byte[64 * 1024];
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await _socket!.ReceiveAsync(buffer, stop);
                if (result.MessageType == WebSocketMessageType.Close)
                    return null;
                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            _stats.Bytes(message.Length);
            return Serializer.Deserialize<ServerMessage>(message.ToArray());
        }
    }

    /// <summary>Latency samples per operation, plus rejections and errors; thread-safe.</summary>
    public sealed class Stats
    {
        private readonly ConcurrentDictionary<string, List<double>> _samples = new();
        private readonly ConcurrentDictionary<string, int> _rejected = new();
        private readonly ConcurrentDictionary<string, int> _errors = new();
        private long _bytes;
        private int _online;
        private int _peak;

        public void Record(string name, TimeSpan elapsed)
        {
            var list = _samples.GetOrAdd(name, _ => new List<double>());
            lock (list)
                list.Add(elapsed.TotalMilliseconds);
        }

        public void Rejected(string name, string reason) => _rejected.AddOrUpdate($"{name}:{reason}", 1, (_, n) => n + 1);
        public void Error(string what) => _errors.AddOrUpdate(what, 1, (_, n) => n + 1);
        public void Bytes(long count) => Interlocked.Add(ref _bytes, count);

        private readonly ConcurrentDictionary<string, long[]> _entities = new();

        /// <summary>Payload bytes and count per entity kind (the id up to its first ':'), to see what dominates traffic.</summary>
        public void EntityBytes(string entityId, int bytes)
        {
            var colon = entityId.IndexOf(':');
            var cell = _entities.GetOrAdd(colon < 0 ? entityId : entityId[..colon], _ => new long[2]);
            Interlocked.Add(ref cell[0], bytes);
            Interlocked.Increment(ref cell[1]);
        }

        public void Online(int change)
        {
            var now = Interlocked.Add(ref _online, change);
            int peak;
            while (now > (peak = Volatile.Read(ref _peak)) && Interlocked.CompareExchange(ref _peak, now, peak) != peak)
            {
            }
        }

        private int Commands => _samples.Where(p => !p.Key.Contains(':') || p.Key.StartsWith("dive:")).Sum(p => Count(p.Value));
        private static int Count(List<double> list) { lock (list) return list.Count; }

        public string Line(TimeSpan elapsed) =>
            $"[{elapsed:mm\\:ss}] online {Volatile.Read(ref _online)} · commands {Commands} · errors {_errors.Values.Sum()} · received {Interlocked.Read(ref _bytes) / 1024 / 1024} MB";

        private static double Percentile(List<double> sorted, double p) =>
            sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

        private IEnumerable<(string Name, int Count, double P50, double P95, double P99, double Max)> Rows() =>
            _samples.OrderBy(p => p.Key).Select(p =>
            {
                List<double> sorted;
                lock (p.Value)
                    sorted = p.Value.OrderBy(v => v).ToList();
                return (p.Key, sorted.Count, Percentile(sorted, 0.5), Percentile(sorted, 0.95), Percentile(sorted, 0.99), sorted.Count == 0 ? 0 : sorted[^1]);
            });

        public string Report(TimeSpan elapsed)
        {
            var lines = new List<string>
            {
                $"peak online {_peak} · commands {Commands} in {elapsed.TotalSeconds:0} s ({Commands / Math.Max(1, elapsed.TotalSeconds):0.0}/s) · received {Interlocked.Read(ref _bytes) / 1024.0 / 1024:0.0} MB",
                $"{"operation",-14}{"count",8}{"p50 ms",10}{"p95 ms",10}{"p99 ms",10}{"max ms",10}"
            };
            lines.AddRange(Rows().Select(r => $"{r.Name,-14}{r.Count,8}{r.P50,10:0.0}{r.P95,10:0.0}{r.P99,10:0.0}{r.Max,10:0.0}"));
            if (!_rejected.IsEmpty)
                lines.Add("rejected (game rules, expected for fresh bases): " + string.Join(", ", _rejected.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")));
            lines.Add("traffic by entity: " + string.Join(", ", _entities.OrderByDescending(p => p.Value[0]).Take(8)
                .Select(p => $"{p.Key} {p.Value[0] / 1024.0 / 1024:0.0} MB/{p.Value[1]}")));
            lines.Add(_errors.IsEmpty ? "errors: none" : "errors: " + string.Join(", ", _errors.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}")));
            return string.Join(Environment.NewLine, lines);
        }

        public string Json(Options options, TimeSpan elapsed) => JsonSerializer.Serialize(new
        {
            bots = options.Bots,
            minutes = options.Duration.TotalMinutes,
            think = options.ThinkSeconds,
            peakOnline = _peak,
            seconds = elapsed.TotalSeconds,
            commands = Commands,
            receivedMb = Interlocked.Read(ref _bytes) / 1024.0 / 1024,
            operations = Rows().Select(r => new { name = r.Name, count = r.Count, p50 = r.P50, p95 = r.P95, p99 = r.P99, max = r.Max }),
            rejected = _rejected,
            traffic = _entities.ToDictionary(p => p.Key, p => new { bytes = p.Value[0], count = p.Value[1] }),
            errors = _errors
        }, new JsonSerializerOptions { WriteIndented = true });

        /// <summary>A run fails when bots could not stay connected or commands went unanswered.</summary>
        public bool Failed(Options options) =>
            _peak < options.Bots * 0.95 || _errors.Where(p => p.Key.EndsWith(":timeout") || p.Key == "dropped").Sum(p => p.Value) > Commands / 100;
    }
}
