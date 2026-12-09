using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Protocol;
using HADAL.Shared.Simulation;
using Microsoft.Extensions.Logging;

namespace Hadal.Game.Social
{
    /// <summary>
    /// Chat safety (Play user-generated content policy): a player blocks another, so the blocked player's lines are hidden
    /// from them in every channel and the two can no longer write to each other (private chat, mail, mention pushes), and
    /// reports a line or a player to the operators, who read the reports in the admin panel. Blocks live in memory and are
    /// written through to <c>hadal.chat_blocks</c>; reports go straight to <c>hadal.chat_reports</c> with a copy of the line.
    /// </summary>
    public sealed partial class SocialHub
    {
        /// <summary>Most players one player may block.</summary>
        public const int MaxBlocks = 200;

        /// <summary>Most reports one player may file in a day.</summary>
        public const int MaxReportsPerDay = 20;

        private readonly Dictionary<string, Dictionary<string, BlockRecord>> _blocks = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<DateTimeOffset>> _reportTimes = new(StringComparer.Ordinal);
        private readonly HashSet<(string Reporter, string Player, long Message)> _reported = new();

        private async Task LoadBlocksAsync(CancellationToken cancellationToken)
        {
            var stored = await _store.LoadBlocksAsync(cancellationToken);
            lock (_gate)
            {
                foreach (var block in stored)
                    BlocksOf(block.PlayerId)[block.BlockedId] = block;
            }

            _logger.LogInformation("Social hub: {Blocks} chat blocks.", stored.Count);
        }

        private Dictionary<string, BlockRecord> BlocksOf(string playerId)
        {
            if (!_blocks.TryGetValue(playerId, out var map))
                _blocks[playerId] = map = new Dictionary<string, BlockRecord>(StringComparer.Ordinal);
            return map;
        }

        /// <summary>Whether <paramref name="playerId"/> has blocked <paramref name="otherId"/>.</summary>
        private bool Blocks(string playerId, string otherId) =>
            otherId.Length > 0 && _blocks.TryGetValue(playerId, out var map) && map.ContainsKey(otherId);

        private bool EitherBlocks(string a, string b) => Blocks(a, b) || Blocks(b, a);

        /// <summary>Whether either of two players has blocked the other (mail between them is refused).</summary>
        public bool IsBlockedBetween(string a, string b)
        {
            lock (_gate)
                return EitherBlocks(a, b);
        }

        private void ForgetBlocks(string playerId)
        {
            _blocks.Remove(playerId);
            foreach (var map in _blocks.Values)
                map.Remove(playerId);
            _reportTimes.Remove(playerId);
            Write(ct => _store.DeleteBlocksOfAsync(playerId, ct));
        }

        private SocialRejectReason SetBlock(PlayerSession session, BlockPlayerCommand command, DateTimeOffset now)
        {
            var target = command.PlayerId ?? string.Empty;
            if (target.Length == 0 || target == session.PublicId)
                return SocialRejectReason.UnknownPlayer;

            var map = BlocksOf(session.PublicId);
            if (command.Block)
            {
                if (map.ContainsKey(target))
                    return SocialRejectReason.None;
                var name = NameOf(target);
                if (name.Length == 0)
                    return SocialRejectReason.UnknownPlayer;
                if (map.Count >= MaxBlocks)
                    return SocialRejectReason.TooManyBlocks;
                var record = new BlockRecord(session.PublicId, target, name, now);
                map[target] = record;
                Write(ct => _store.SaveBlockAsync(record, ct));
            }
            else
            {
                if (!map.Remove(target))
                    return SocialRejectReason.None;
                Write(ct => _store.DeleteBlockAsync(session.PublicId, target, ct));
            }

            session.Push(new List<EntityChangeDto> { BlocksChange(session.PublicId), HistoryChange(session.PublicId) }, now);
            return SocialRejectReason.None;
        }

        private SocialRejectReason Report(PlayerSession session, ReportPlayerCommand command, DateTimeOffset now)
        {
            var target = command.PlayerId ?? string.Empty;
            if (target.Length == 0 || target == session.PublicId)
                return SocialRejectReason.UnknownPlayer;
            var targetName = NameOf(target);
            if (targetName.Length == 0)
                return SocialRejectReason.UnknownPlayer;

            var channel = string.Empty;
            var text = string.Empty;
            if (command.MessageId > 0)
            {
                var line = _channels.Values.SelectMany(l => l).FirstOrDefault(l => l.Id == command.MessageId);
                if (line == null || line.IsSystem || line.SenderId != target || !CanRead(session.PublicId, line.Channel))
                    return SocialRejectReason.UnknownMessage;
                channel = line.Channel;
                text = line.Text;
                targetName = line.SenderName.Length > 0 ? line.SenderName : targetName;
            }

            var key = (session.PublicId, target, Math.Max(0, command.MessageId));
            if (_reported.Contains(key))
                return SocialRejectReason.AlreadyReported;
            if (!_reportTimes.TryGetValue(session.PublicId, out var times))
                _reportTimes[session.PublicId] = times = new List<DateTimeOffset>();
            times.RemoveAll(t => now - t >= TimeSpan.FromDays(1));
            if (times.Count >= MaxReportsPerDay)
                return SocialRejectReason.TooManyReports;

            times.Add(now);
            _reported.Add(key);
            var reason = Enum.IsDefined(typeof(ReportReason), command.Reason) ? command.Reason : (int)ReportReason.Other;
            var report = new ReportRecord(0, session.PublicId, session.DisplayName, target, targetName, key.Item3, channel, text, reason, now);
            Write(ct => _store.AddReportAsync(report, ct));
            _logger.LogInformation("Chat report: {Reporter} reported {Player} (message {Message}, reason {Reason}).",
                session.PublicId, target, key.Item3, (ReportReason)reason);
            return SocialRejectReason.None;
        }

        /// <summary>Whether a player sees a channel: their kingdom's world chat, their alliance, or a private chat of theirs.</summary>
        private bool CanRead(string playerId, string channel)
        {
            if (IsWorldChannel(channel))
                return channel == WorldChannelOf(playerId);
            if (channel.StartsWith(PrivatePrefix, StringComparison.Ordinal))
            {
                var (a, b) = PrivatePair(channel);
                return a == playerId || b == playerId;
            }

            var alliance = AllianceOf(playerId);
            return alliance != null && channel == AllianceChannel(alliance.Record.Id);
        }

        private EntityChangeDto BlocksChange(string playerId)
        {
            var players = _blocks.TryGetValue(playerId, out var map)
                ? map.Values.OrderBy(b => b.CreatedAt).Select(b => new BlockedPlayerDto
                {
                    PlayerId = b.BlockedId,
                    Name = NameOf(b.BlockedId) is { Length: > 0 } name ? name : b.BlockedName
                }).ToArray()
                : Array.Empty<BlockedPlayerDto>();
            return new EntityChangeDto
            {
                EntityId = EntityIds.ChatBlocks,
                Kind = EntityChangeKind.Update,
                Payload = _serializer.Serialize(new ChatBlocksDto { Players = players })
            };
        }

        // --- Moderation (Overseer) ----------------------------------------------------------------

        /// <summary>The newest reports for the admin panel, open ones only unless <paramref name="all"/>.</summary>
        public Task<List<ReportRecord>> ReportsAsync(bool all, int limit, CancellationToken cancellationToken) =>
            _store.LoadReportsAsync(all, Math.Clamp(limit, 1, 500), cancellationToken);

        /// <summary>Closes a report; the reporter may report the same line or player again afterwards.</summary>
        public async Task<bool> ResolveReportAsync(long id, string by, string resolution, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var open = (await _store.LoadReportsAsync(false, 500, cancellationToken)).FirstOrDefault(r => r.Id == id);
            if (!await _store.ResolveReportAsync(id, by, resolution, now, cancellationToken))
                return false;
            if (open != null)
            {
                lock (_gate)
                    _reported.Remove((open.ReporterId, open.PlayerId, open.MessageId));
            }

            return true;
        }
    }
}
