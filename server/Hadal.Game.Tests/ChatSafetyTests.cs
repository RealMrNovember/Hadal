using Hadal.Game.Persistence;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Protocol;
using HADAL.Shared.Serialization;
using HADAL.Shared.Simulation;
using Hadal.Game.Social;

namespace Hadal.Game.Tests
{
    /// <summary>Chat safety: blocking and reporting players (Play user-generated content policy).</summary>
    public sealed class ChatSafetyTests
    {
        private readonly FakeClock _clock = new();
        private readonly InMemoryPlayerRepository _repository = new();
        private readonly GameWorld _world;

        public ChatSafetyTests()
        {
            _world = TestSupport.World(_clock, _repository);
        }

        private async Task<(PlayerSession Session, RecordingConnection Connection)> Connect(string identity, string name)
        {
            var connection = new RecordingConnection();
            var session = await _world.ConnectAsync(identity, connection, default, name);
            return (session, connection);
        }

        private static CommandEnvelope Command<T>(T command, CommandType type) where T : ICommand =>
            EnvelopeBuilder.WrapCommand(command, type, TestSupport.Serializer.Serialize(command));

        private static string Id() => Guid.NewGuid().ToString("N");

        private static CommandAckDto Ack(RecordingConnection connection, string commandId) =>
            connection.Messages.Where(m => m.Delta != null).Select(m => m.Delta()).Select(d => d.Ack()).Last(a => a != null && a.CommandId == commandId)!;

        private static string? Reason(RecordingConnection connection, string commandId)
        {
            var ack = Ack(connection, commandId);
            return ack.Result == CommandResultCode.Accepted ? null : ack.Reason;
        }

        private static T Latest<T>(RecordingConnection connection, string entityId) where T : class =>
            TestSupport.Serializer.Deserialize<T>(connection.Messages.Where(m => m.Delta != null).Select(m => m.Delta())
                .SelectMany(d => d.Changes).Last(c => c.EntityId == entityId).Payload);

        private static List<ChatMessageDto> Lines(RecordingConnection connection) =>
            connection.Messages.Where(m => m.Delta != null).Select(m => m.Delta()).SelectMany(d => d.Changes)
                .Where(c => c.EntityId.StartsWith(EntityIds.ChatMessage, StringComparison.Ordinal))
                .Select(c => TestSupport.Serializer.Deserialize<ChatMessageDto>(c.Payload)).ToList();

        private string Chat(PlayerSession session, string text, ChatChannel channel = ChatChannel.World, string? target = null)
        {
            _clock.Advance(TimeSpan.FromSeconds(30));
            var command = new SendChatCommand { CommandId = Id(), ClientSequence = 1, Channel = (int)channel, Text = text, TargetId = target };
            _world.HandleCommand(session, Command(command, CommandType.SendChat));
            return command.CommandId;
        }

        private string Block(PlayerSession session, string playerId, bool block = true)
        {
            var command = new BlockPlayerCommand { CommandId = Id(), ClientSequence = 1, PlayerId = playerId, Block = block };
            _world.HandleCommand(session, Command(command, CommandType.BlockPlayer));
            return command.CommandId;
        }

        private string Report(PlayerSession session, string playerId, long messageId = 0, ReportReason reason = ReportReason.Harassment)
        {
            var command = new ReportPlayerCommand { CommandId = Id(), ClientSequence = 1, PlayerId = playerId, MessageId = messageId, Reason = (int)reason };
            _world.HandleCommand(session, Command(command, CommandType.ReportPlayer));
            return command.CommandId;
        }

        [Fact]
        public async Task A_blocked_player_is_hidden_and_cannot_write_privately_or_by_mail()
        {
            var (alice, aliceConnection) = await Connect("safe-a", "Alice");
            var (bob, bobConnection) = await Connect("safe-b", "Bob");
            Chat(bob, "before the block");

            Assert.Null(Reason(aliceConnection, Block(alice, bob.PublicId)));
            var blocks = Latest<ChatBlocksDto>(aliceConnection, EntityIds.ChatBlocks);
            Assert.Equal(("Bob", bob.PublicId), (blocks.Players.Single().Name, blocks.Players.Single().PlayerId));
            // The history Alice gets back no longer has Bob's line.
            Assert.DoesNotContain(Latest<ChatHistoryDto>(aliceConnection, EntityIds.ChatHistory).Messages, m => m.SenderId == bob.PublicId);

            var seen = Lines(aliceConnection).Count;
            Assert.Null(Reason(bobConnection, Chat(bob, "after the block")));
            Assert.Equal(seen, Lines(aliceConnection).Count);
            Assert.Contains(Lines(bobConnection), l => l.Text == "after the block"); // Bob does not find out

            // Neither may open a private chat or send mail to the other.
            Assert.Equal(nameof(SocialRejectReason.Blocked), Reason(bobConnection, Chat(bob, "psst", ChatChannel.Private, alice.PublicId)));
            Assert.Equal(nameof(SocialRejectReason.Blocked), Reason(aliceConnection, Chat(alice, "psst", ChatChannel.Private, bob.PublicId)));
            var mail = new SendMailCommand { CommandId = Id(), PlayerId = alice.PublicId, Title = "hi", Body = "x" };
            _world.HandleCommand(bob, Command(mail, CommandType.SendMail));
            Assert.Equal("Blocked", Reason(bobConnection, mail.CommandId));

            // Unblocking restores everything.
            Assert.Null(Reason(aliceConnection, Block(alice, bob.PublicId, block: false)));
            Assert.Empty(Latest<ChatBlocksDto>(aliceConnection, EntityIds.ChatBlocks).Players);
            Assert.Contains(Latest<ChatHistoryDto>(aliceConnection, EntityIds.ChatHistory).Messages, m => m.Text == "after the block");
            Assert.Null(Reason(bobConnection, Chat(bob, "psst", ChatChannel.Private, alice.PublicId)));
        }

        [Fact]
        public async Task Blocks_survive_a_reconnect_and_cannot_target_yourself_or_nobody()
        {
            var (alice, aliceConnection) = await Connect("safe-c", "Alice");
            var (bob, _) = await Connect("safe-d", "Bob");
            Assert.Equal(nameof(SocialRejectReason.UnknownPlayer), Reason(aliceConnection, Block(alice, alice.PublicId)));
            Assert.Equal(nameof(SocialRejectReason.UnknownPlayer), Reason(aliceConnection, Block(alice, "nobody")));
            Block(alice, bob.PublicId);

            var (_, again) = await Connect("safe-c", "Alice");
            Assert.Equal(bob.PublicId, Latest<ChatBlocksDto>(again, EntityIds.ChatBlocks).Players.Single().PlayerId);
        }

        [Fact]
        public async Task Reports_store_a_copy_of_the_line_once_and_operators_resolve_them()
        {
            var (alice, aliceConnection) = await Connect("safe-e", "Alice");
            var (bob, bobConnection) = await Connect("safe-f", "Bob");
            Chat(bob, "rude words");
            var line = Lines(aliceConnection).Last(l => l.SenderId == bob.PublicId);

            Assert.Null(Reason(aliceConnection, Report(alice, bob.PublicId, line.Id)));
            Assert.Equal(nameof(SocialRejectReason.AlreadyReported), Reason(aliceConnection, Report(alice, bob.PublicId, line.Id)));
            // Own lines, lines of someone else and unknown players are refused; a whole player may be reported too.
            var mine = Lines(bobConnection).Last(l => l.SenderId == bob.PublicId).Id;
            Assert.Equal(nameof(SocialRejectReason.UnknownPlayer), Reason(bobConnection, Report(bob, bob.PublicId, mine)));
            Assert.Equal(nameof(SocialRejectReason.UnknownMessage), Reason(aliceConnection, Report(alice, bob.PublicId, 12345)));
            Assert.Equal(nameof(SocialRejectReason.UnknownPlayer), Reason(aliceConnection, Report(alice, "nobody")));
            Assert.Null(Reason(aliceConnection, Report(alice, bob.PublicId, reason: ReportReason.Spam)));

            await Task.Delay(200); // the write queue
            var reports = await _world.Social.ReportsAsync(false, 50, default);
            Assert.Equal(2, reports.Count);
            var lineReport = reports.Single(r => r.MessageId == line.Id);
            Assert.Equal(("rude words", "Bob", "Alice", (int)ReportReason.Harassment), (lineReport.Text, lineReport.PlayerName, lineReport.ReporterName, lineReport.Reason));

            Assert.True(await _world.Social.ResolveReportAsync(lineReport.Id, "gm", "warned", _clock.UtcNow, default));
            Assert.False(await _world.Social.ResolveReportAsync(lineReport.Id, "gm", "again", _clock.UtcNow, default));
            Assert.Single(await _world.Social.ReportsAsync(false, 50, default));
            Assert.Equal(2, (await _world.Social.ReportsAsync(true, 50, default)).Count);
        }

        [Fact]
        public async Task Reports_are_limited_per_day()
        {
            var (alice, aliceConnection) = await Connect("safe-g", "Alice");
            var others = new List<PlayerSession>();
            for (var i = 0; i <= SocialHub.MaxReportsPerDay; i++)
                others.Add((await Connect("safe-h" + i, "Diver" + i)).Session);
            for (var i = 0; i < SocialHub.MaxReportsPerDay; i++)
                Assert.Null(Reason(aliceConnection, Report(alice, others[i].PublicId)));
            Assert.Equal(nameof(SocialRejectReason.TooManyReports), Reason(aliceConnection, Report(alice, others[^1].PublicId)));
            _clock.Advance(TimeSpan.FromDays(1));
            Assert.Null(Reason(aliceConnection, Report(alice, others[^1].PublicId)));
        }
    }
}
