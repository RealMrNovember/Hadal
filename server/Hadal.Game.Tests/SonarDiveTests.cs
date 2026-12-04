using Hadal.Game.Persistence;
using Hadal.Game.World;
using HADAL.Shared.Catalog;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Protocol;
using HADAL.Shared.Serialization;
using HADAL.Shared.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hadal.Game.Tests
{
    /// <summary>The sonar dive (docs/43): the chart, the run on the server, rewards and saving.</summary>
    public sealed class SonarDiveTests
    {
        private static readonly GameCatalog Catalog = TestSupport.BalanceCatalog;
        private readonly FakeClock _clock = new();
        private readonly GameWorld _world;

        public SonarDiveTests()
        {
            _world = new GameWorld(Catalog, new InMemoryPlayerRepository(), _clock, TestSupport.Serializer, NullLogger<GameWorld>.Instance);
        }

        private async Task<(PlayerSession Session, RecordingConnection Connection)> Connect(string identity, int reactor)
        {
            var connection = new RecordingConnection();
            var session = await _world.ConnectAsync(identity, connection, default, identity);
            session.StateForTests.Buildings.Single(b => b.DefinitionId == BuildingProgression.ReactorId).Level = reactor;
            return (session, connection);
        }

        private int _ids;

        private CommandAckDto Send(PlayerSession session, RecordingConnection connection, string action, int chapter = 0, int node = 0, string choice = "")
        {
            var command = new DiveCommand { CommandId = "c" + ++_ids, Action = action, Chapter = chapter, Node = node, Choice = choice };
            _world.HandleCommand(session, EnvelopeBuilder.WrapCommand(command, CommandType.Dive, TestSupport.Serializer.Serialize(command)));
            return connection.Messages.Where(m => m.Delta != null).Select(m => m.Delta()).Where(d => d.Ack() != null).Last().Ack()!;
        }

        private static DiveRunDto Run(RecordingConnection connection) =>
            TestSupport.Serializer.Deserialize<DiveRunDto>(connection.Messages.Where(m => m.Delta != null).Select(m => m.Delta())
                .SelectMany(d => d.Changes).Last(c => c.EntityId == EntityIds.DiveRun).Payload);

        /// <summary>Plays a run to its end: first linked contact each time, the safe choice at encounters and wrecks.</summary>
        private DiveRunDto PlayThrough(PlayerSession session, RecordingConnection connection)
        {
            for (var guard = 0; guard < 40; guard++)
            {
                var run = Run(connection);
                if (!run.Active)
                    return run;
                var chart = SonarChart.Generate(run.Chapter, run.Seed, Catalog.Expedition.stages);
                if (run.Pending)
                {
                    var kind = chart.Node(run.Node)!.Kind;
                    Assert.Equal(CommandResultCode.Accepted,
                        Send(session, connection, DiveActions.Choose, choice: kind == SonarNodeKind.Encounter ? DiveChoices.Scan : DiveChoices.Quick).Result);
                    continue;
                }

                Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Move, node: chart.Node(run.Node)!.Next[0]).Result);
            }

            throw new InvalidOperationException("the run never ended");
        }

        [Fact]
        public void Charts_are_the_same_for_a_seed_and_always_reach_the_bottom()
        {
            for (var chapter = 0; chapter <= 10; chapter++)
            for (var seed = 1; seed <= 300; seed++)
            {
                var chart = SonarChart.Generate(chapter, seed, Catalog.Expedition.stages);
                var again = SonarChart.Generate(chapter, seed, Catalog.Expedition.stages);
                Assert.Equal(chart.All.Select(n => (n.Id, n.Kind, n.Echo, n.Species, string.Join(",", n.Next))),
                    again.All.Select(n => (n.Id, n.Kind, n.Echo, n.Species, string.Join(",", n.Next))));

                Assert.Equal(chapter == 0 ? DiveRules.DescentRows : 10, chart.Depth);
                for (var row = 1; row <= chart.Depth; row++)
                {
                    var nodes = chart.Rows[row];
                    Assert.InRange(nodes.Length, row == chart.Depth ? 1 : 2, row == chart.Depth ? 1 : 3);
                    foreach (var n in nodes)
                        Assert.Contains(chart.Rows[row - 1], above => above.Next.Contains(n.Id));
                    if (row < chart.Depth)
                        Assert.All(nodes, n => Assert.NotEmpty(n.Next));
                    Assert.True(nodes.Count(n => n.Kind == SonarNodeKind.Vent) <= 1);
                    if (row >= 2)
                        Assert.False(nodes.Any(n => n.Kind == SonarNodeKind.Vent) && chart.Rows[row - 1].Any(n => n.Kind == SonarNodeKind.Vent),
                            $"chapter {chapter} seed {seed}: vents on rows {row - 1} and {row}");
                    if (chapter > 0 && row < chart.Depth)
                        Assert.Contains(nodes, n => n.Kind is SonarNodeKind.Battle or SonarNodeKind.Elite);
                }

                Assert.All(chart.All.Where(n => n.Kind == SonarNodeKind.Encounter), n => Assert.False(string.IsNullOrEmpty(n.Species)));
                if (chapter == 0)
                    Assert.DoesNotContain(chart.All, n => n.Kind is SonarNodeKind.Battle or SonarNodeKind.Elite or SonarNodeKind.Boss);
                else
                {
                    Assert.Equal(SonarNodeKind.Boss, Assert.Single(chart.Rows[chart.Depth]).Kind);
                    Assert.Contains(chart.All, n => n.Kind == SonarNodeKind.Vent && n.Row >= chart.Depth / 2);
                }
            }
        }

        [Fact]
        public void Seeds_give_different_charts()
        {
            var shapes = Enumerable.Range(1, 50)
                .Select(seed => string.Join("|", SonarChart.Generate(3, seed).All.Select(n => $"{n.Id}{n.Kind}")))
                .Distinct().Count();
            Assert.True(shapes > 40, $"only {shapes} different charts out of 50");
        }

        [Fact]
        public void A_stronger_submarine_takes_less_damage()
        {
            Assert.True(DiveRules.ExpectedDamage(2000, 1000, SonarNodeKind.Battle) < DiveRules.ExpectedDamage(1000, 1000, SonarNodeKind.Battle));
            Assert.True(DiveRules.ExpectedDamage(1000, 1000, SonarNodeKind.Elite) > DiveRules.ExpectedDamage(1000, 1000, SonarNodeKind.Battle));
            Assert.True(DiveRules.ExpectedDamage(100_000, 1000, SonarNodeKind.Battle) >= 3);

            var rng = new SplitMix(7);
            var rounds = DiveRules.Rounds(40, 30, ref rng);
            Assert.Equal(30, rounds.Sum(r => r.hullLoss)); // cut off when the hull runs out
            Assert.True(rounds[^1].enemyLeftPercent > 0);
        }

        [Fact]
        public async Task The_descent_is_open_from_the_start_and_pays_once()
        {
            var (session, connection) = await Connect("descent-a", 1);
            var titanium = session.StateForTests.Wallet.TryGetValue(ResourceType.Titanium, out var t) ? t : 0;

            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 0).Result);
            var started = Run(connection);
            Assert.True(started.Active && started.Rewarded);
            Assert.Equal(DiveRules.HullMax, started.Hull);
            Assert.Equal(DiveRules.Pings, started.Pings);

            var end = PlayThrough(session, connection);
            Assert.Equal(DiveEnds.Arrived, end.EndReason);
            Assert.NotEmpty(end.Paid);
            Assert.True(session.StateForTests.DescentRewarded);

            Send(session, connection, DiveActions.Start, chapter: 0);
            var second = Run(connection);
            Assert.False(second.Rewarded);
            var replay = PlayThrough(session, connection);
            Assert.Empty(replay.Paid);
        }

        [Fact]
        public async Task A_strong_submarine_clears_chapter_one_and_takes_the_boss_rewards()
        {
            var (session, connection) = await Connect("dive-strong", 7);
            var state = session.StateForTests;
            state.Wallet[ResourceType.Oxygen] = 1_000_000;
            state.Troops[TroopRules.Key("armored", 5)] = 200_000;

            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 1).Result);
            Assert.Equal(1_000_000 - ExpeditionRules.Chapter(Catalog.Expedition, 1)!.oxygen, state.Wallet[ResourceType.Oxygen]);

            var end = PlayThrough(session, connection);
            Assert.Equal(DiveEnds.Boss, end.EndReason);
            Assert.True(end.FirstClear);
            Assert.Equal(Catalog.Expedition.stages, state.ExpeditionCleared);
            Assert.Contains(end.Paid, r => r.Type == "item" && r.Id.StartsWith(Capsules.Prefix + "Titanium", StringComparison.Ordinal));
            Assert.Contains(end.Paid, r => r.Id == nameof(ResourceType.Hadalite) || r.Id.Contains("Hadalite"));
        }

        [Fact]
        public async Task Chapters_stay_closed_until_reactor_and_progress_allow()
        {
            var (session, connection) = await Connect("dive-locked", 1);
            session.StateForTests.Wallet[ResourceType.Oxygen] = 1_000_000;
            Assert.Equal(nameof(DiveRejectReason.ReactorLevelTooLow), Send(session, connection, DiveActions.Start, chapter: 1).Reason);

            session.StateForTests.Buildings.Single(b => b.DefinitionId == BuildingProgression.ReactorId).Level = 50;
            Assert.Equal(nameof(DiveRejectReason.Locked), Send(session, connection, DiveActions.Start, chapter: 2).Reason);
            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 1).Result);
            Assert.Equal("DiveUnderWay", Send(session, connection, DiveActions.Start, chapter: 1).Reason);
        }

        [Fact]
        public async Task Moves_follow_the_links_pings_reveal_and_choices_come_first()
        {
            var (session, connection) = await Connect("dive-rules", 1);
            Send(session, connection, DiveActions.Start, chapter: 0);
            var run = Run(connection);
            var chart = SonarChart.Generate(0, run.Seed);

            var deep = chart.Rows[3][0].Id;
            Assert.Equal("NotLinked", Send(session, connection, DiveActions.Move, node: deep).Reason);

            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Ping, node: deep).Result);
            run = Run(connection);
            Assert.Equal(DiveRules.Pings - 1, run.Pings);
            Assert.Contains(deep, run.Revealed);
            Assert.Equal("AlreadyKnown", Send(session, connection, DiveActions.Ping, node: deep).Reason);

            // Find a first-row contact that asks for a choice, then try to move on without answering.
            var waiting = chart.Rows[1].FirstOrDefault(n => n.Kind is SonarNodeKind.Encounter or SonarNodeKind.Wreck);
            if (waiting == null)
                return;
            Send(session, connection, DiveActions.Move, node: waiting.Id);
            Assert.True(Run(connection).Pending);
            Assert.Equal("ChoiceFirst", Send(session, connection, DiveActions.Move, node: waiting.Next[0]).Reason);
            Assert.Equal("BadChoice", Send(session, connection, DiveActions.Choose, choice: "dance").Reason);
        }

        [Fact]
        public async Task A_weak_submarine_sinks_loses_half_the_cargo_and_keeps_the_oxygen_refund_early()
        {
            var (session, connection) = await Connect("dive-weak", 50);
            var state = session.StateForTests;
            state.ExpeditionCleared = 90; // chapter 10 open
            state.Wallet[ResourceType.Oxygen] = 100_000;
            state.Troops.Clear();
            var chapter = ExpeditionRules.Chapter(Catalog.Expedition, 10)!;

            Send(session, connection, DiveActions.Start, chapter: 10);
            var end = PlayThrough(session, connection);
            Assert.Equal(DiveEnds.Sunk, end.EndReason);
            Assert.False(end.Active);
            if (SonarChart.RowOf(end.Node) < DiveRules.RefundBeforeRow)
                Assert.Equal(100_000 - chapter.oxygen + ExpeditionRules.Refund(Catalog.Expedition, chapter), state.Wallet[ResourceType.Oxygen]);
            Assert.Equal(90 + SonarChart.RowOf(end.Node), state.ExpeditionCleared);
        }

        [Fact]
        public async Task Surfacing_keeps_the_whole_cargo()
        {
            var (session, connection) = await Connect("dive-surface", 1);
            Send(session, connection, DiveActions.Start, chapter: 0);
            var chart = SonarChart.Generate(0, Run(connection).Seed);
            var wreckOrEncounter = chart.Rows[1].First(n => n.Kind != SonarNodeKind.Vent);
            Send(session, connection, DiveActions.Move, node: wreckOrEncounter.Id);
            Send(session, connection, DiveActions.Choose, choice: wreckOrEncounter.Kind == SonarNodeKind.Wreck ? DiveChoices.Deep : DiveChoices.Scan);
            var cargo = Run(connection).Cargo.Single(c => c.Id == nameof(ResourceType.Titanium)).Amount;

            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Surface).Result);
            var end = Run(connection);
            Assert.Equal(DiveEnds.Surfaced, end.EndReason);
            Assert.Equal(cargo, Capsules.TryParse(Assert.Single(end.Paid).Id, out _, out var amount) ? amount : -1);
            Assert.True(session.StateForTests.DescentRewarded); // surfacing early spends the descent's one-time cargo too
        }

        [Fact]
        public async Task A_run_survives_a_save()
        {
            var (session, connection) = await Connect("dive-save", 1);
            Send(session, connection, DiveActions.Start, chapter: 0);
            var chart = SonarChart.Generate(0, Run(connection).Seed);
            Send(session, connection, DiveActions.Ping, node: chart.Rows[2][0].Id);
            Send(session, connection, DiveActions.Move, node: chart.Rows[1][0].Id);

            var restored = new PlayerState();
            PlayerExtras.Read(PlayerExtras.Write(session.StateForTests), restored);
            var a = session.StateForTests.Dive!;
            var b = restored.Dive!;
            Assert.Equal((a.Active, a.Chapter, a.Seed, a.Node, a.Hull, a.Pings, a.Pending, a.Rewarded), (b.Active, b.Chapter, b.Seed, b.Node, b.Hull, b.Pings, b.Pending, b.Rewarded));
            Assert.Equal(a.Revealed.OrderBy(i => i), b.Revealed.OrderBy(i => i));
            Assert.Equal(a.Cargo, b.Cargo);
        }

        [Fact]
        public async Task Malformed_dive_commands_are_refused_without_harm()
        {
            var (session, connection) = await Connect("dive-malformed", reactor: 6);
            Assert.Equal(nameof(DiveRejectReason.UnknownStage), Send(session, connection, DiveActions.Start, chapter: -1).Reason);
            Assert.Equal(nameof(DiveRejectReason.UnknownStage), Send(session, connection, DiveActions.Start, chapter: int.MinValue).Reason);
            Assert.Equal(nameof(DiveRejectReason.UnknownStage), Send(session, connection, DiveActions.Start, chapter: 999).Reason);
            Assert.Equal("MalformedCommand", Send(session, connection, "explode").Reason);
            Assert.Equal("MalformedCommand", Send(session, connection, "").Reason);
            Assert.Equal("NoDive", Send(session, connection, DiveActions.Move, node: 11).Reason);

            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 0).Result);
            foreach (var bad in new[] { -1, -10, -11, int.MinValue, int.MaxValue, 99, 1000 })
            {
                Assert.Equal("NotLinked", Send(session, connection, DiveActions.Move, node: bad).Reason);
                Assert.Equal("NotAhead", Send(session, connection, DiveActions.Ping, node: bad).Reason);
            }

            Assert.Equal("NoChoice", Send(session, connection, DiveActions.Choose, choice: DiveChoices.Deep).Reason);
            var run = Run(connection);
            Assert.True(run.Active);
            Assert.Equal(SonarChart.StartId, run.Node);
            Assert.Equal(DiveRules.HullMax, run.Hull);
            Assert.Equal(DiveRules.Pings, run.Pings);
        }

        [Fact]
        public async Task A_repeated_dive_command_runs_once()
        {
            var (session, connection) = await Connect("dive-repeat", reactor: 6);
            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 1).Result);
            var oxygen = session.StateForTests.Wallet[ResourceType.Oxygen];
            var run = Run(connection);
            var chart = SonarChart.Generate(run.Chapter, run.Seed, Catalog.Expedition.stages);
            var target = chart.Node(run.Node)!.Next[0];

            var command = new DiveCommand { CommandId = "same-move", Action = DiveActions.Move, Node = target };
            for (var i = 0; i < 3; i++)
                _world.HandleCommand(session, EnvelopeBuilder.WrapCommand(command, CommandType.Dive, TestSupport.Serializer.Serialize(command)));

            var state = session.StateForTests.Dive!;
            Assert.Equal(target, state.Node);
            Assert.Equal(2, state.Step); // start + one move
            Assert.Equal(oxygen, session.StateForTests.Wallet[ResourceType.Oxygen]);

            var start = new DiveCommand { CommandId = "c1", Action = DiveActions.Start, Chapter = 1 };
            _world.HandleCommand(session, EnvelopeBuilder.WrapCommand(start, CommandType.Dive, TestSupport.Serializer.Serialize(start)));
            Assert.Equal(oxygen, session.StateForTests.Wallet[ResourceType.Oxygen]);
        }

        [Fact]
        public async Task An_interrupted_dive_resumes_after_reconnecting()
        {
            var (session, connection) = await Connect("dive-resume", reactor: 6);
            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Start, chapter: 1).Result);
            var run = Run(connection);
            var chart = SonarChart.Generate(run.Chapter, run.Seed, Catalog.Expedition.stages);
            Assert.Equal(CommandResultCode.Accepted, Send(session, connection, DiveActions.Move, node: chart.Node(run.Node)!.Next[0]).Result);
            var before = Run(connection);

            await _world.DisconnectAsync(session, connection, default);
            var again = new RecordingConnection();
            var resumed = await _world.ConnectAsync("dive-resume", again, default, "dive-resume");
            var view = new DiveCommand { CommandId = "view-after", Action = DiveActions.View };
            _world.HandleCommand(resumed, EnvelopeBuilder.WrapCommand(view, CommandType.Dive, TestSupport.Serializer.Serialize(view)));
            var after = Run(again);

            Assert.True(after.Active);
            Assert.Equal((before.Chapter, before.Seed, before.Node, before.Hull, before.Pings, before.Pending, before.Step),
                (after.Chapter, after.Seed, after.Node, after.Hull, after.Pings, after.Pending, after.Step));
        }

    }
}
