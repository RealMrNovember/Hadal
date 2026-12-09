using System.Collections.Concurrent;
using Npgsql;

namespace Hadal.Game.Social
{
    /// <summary>A player's block of another (docs/25 §safety). <see cref="BlockedName"/> is the name when blocked.</summary>
    public sealed record BlockRecord(string PlayerId, string BlockedId, string BlockedName, DateTimeOffset CreatedAt);

    /// <summary>
    /// A report of a chat line (<see cref="MessageId"/> &gt; 0, with a copy of its channel and text) or of a player, for the
    /// operators. Open while <see cref="ResolvedAt"/> is null.
    /// </summary>
    public sealed record ReportRecord(long Id, string ReporterId, string ReporterName, string PlayerId, string PlayerName, long MessageId,
        string Channel, string Text, int Reason, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt = null, string ResolvedBy = "",
        string Resolution = "");

    public interface ISafetyStore
    {
        Task<List<BlockRecord>> LoadBlocksAsync(CancellationToken cancellationToken);
        Task SaveBlockAsync(BlockRecord block, CancellationToken cancellationToken);
        Task DeleteBlockAsync(string playerId, string blockedId, CancellationToken cancellationToken);

        /// <summary>Removes every block by or of a deleted player.</summary>
        Task DeleteBlocksOfAsync(string playerId, CancellationToken cancellationToken);

        /// <summary>Stores a report unless the reporter already has an open one on the same line or player.</summary>
        Task AddReportAsync(ReportRecord report, CancellationToken cancellationToken);

        /// <summary>The newest reports, open ones only unless <paramref name="all"/>.</summary>
        Task<List<ReportRecord>> LoadReportsAsync(bool all, int limit, CancellationToken cancellationToken);

        Task<bool> ResolveReportAsync(long id, string by, string resolution, DateTimeOffset at, CancellationToken cancellationToken);
    }

    public sealed partial class InMemorySocialStore : ISafetyStore
    {
        private readonly ConcurrentDictionary<(string, string), BlockRecord> _blocks = new();
        private readonly ConcurrentDictionary<long, ReportRecord> _reports = new();
        private long _reportId;

        public Task<List<BlockRecord>> LoadBlocksAsync(CancellationToken cancellationToken) =>
            Task.FromResult(_blocks.Values.OrderBy(b => b.CreatedAt).ToList());

        public Task SaveBlockAsync(BlockRecord block, CancellationToken cancellationToken)
        {
            _blocks[(block.PlayerId, block.BlockedId)] = block;
            return Task.CompletedTask;
        }

        public Task DeleteBlockAsync(string playerId, string blockedId, CancellationToken cancellationToken)
        {
            _blocks.TryRemove((playerId, blockedId), out _);
            return Task.CompletedTask;
        }

        public Task DeleteBlocksOfAsync(string playerId, CancellationToken cancellationToken)
        {
            foreach (var key in _blocks.Keys.Where(k => k.Item1 == playerId || k.Item2 == playerId).ToList())
                _blocks.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public Task AddReportAsync(ReportRecord report, CancellationToken cancellationToken)
        {
            lock (_reports)
            {
                if (_reports.Values.Any(r => r.ResolvedAt == null && r.ReporterId == report.ReporterId && r.PlayerId == report.PlayerId
                                             && r.MessageId == report.MessageId))
                    return Task.CompletedTask;
                var id = ++_reportId;
                _reports[id] = report with { Id = id };
            }

            return Task.CompletedTask;
        }

        public Task<List<ReportRecord>> LoadReportsAsync(bool all, int limit, CancellationToken cancellationToken) =>
            Task.FromResult(_reports.Values.Where(r => all || r.ResolvedAt == null).OrderByDescending(r => r.Id).Take(limit).ToList());

        public Task<bool> ResolveReportAsync(long id, string by, string resolution, DateTimeOffset at, CancellationToken cancellationToken)
        {
            if (!_reports.TryGetValue(id, out var report) || report.ResolvedAt != null)
                return Task.FromResult(false);
            _reports[id] = report with { ResolvedAt = at, ResolvedBy = by, Resolution = resolution };
            return Task.FromResult(true);
        }
    }

    public sealed partial class PostgresSocialStore : ISafetyStore
    {
        private const string SafetySchema = @"

CREATE TABLE IF NOT EXISTS hadal.chat_blocks (
    player_id    text        NOT NULL,
    blocked_id   text        NOT NULL,
    blocked_name text        NOT NULL DEFAULT '',
    created_at   timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (player_id, blocked_id)
);
CREATE INDEX IF NOT EXISTS chat_blocks_blocked ON hadal.chat_blocks (blocked_id);

CREATE TABLE IF NOT EXISTS hadal.chat_reports (
    report_id     bigserial   PRIMARY KEY,
    reporter_id   text        NOT NULL,
    reporter_name text        NOT NULL DEFAULT '',
    player_id     text        NOT NULL,
    player_name   text        NOT NULL DEFAULT '',
    message_id    bigint      NOT NULL DEFAULT 0,
    channel       text        NOT NULL DEFAULT '',
    body          text        NOT NULL DEFAULT '',
    reason        integer     NOT NULL,
    created_at    timestamptz NOT NULL,
    resolved_at   timestamptz,
    resolved_by   text        NOT NULL DEFAULT '',
    resolution    text        NOT NULL DEFAULT ''
);
CREATE UNIQUE INDEX IF NOT EXISTS chat_reports_open_once ON hadal.chat_reports (reporter_id, player_id, message_id) WHERE resolved_at IS NULL;
CREATE INDEX IF NOT EXISTS chat_reports_newest ON hadal.chat_reports (report_id DESC);";

        public async Task<List<BlockRecord>> LoadBlocksAsync(CancellationToken cancellationToken)
        {
            var list = new List<BlockRecord>();
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT player_id, blocked_id, blocked_name, created_at FROM hadal.chat_blocks ORDER BY created_at", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                list.Add(new BlockRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateTimeOffset>(3)));
            return list;
        }

        public Task SaveBlockAsync(BlockRecord b, CancellationToken cancellationToken) => ExecuteAsync(@"
INSERT INTO hadal.chat_blocks (player_id, blocked_id, blocked_name, created_at) VALUES (@p, @b, @n, @at)
ON CONFLICT (player_id, blocked_id) DO UPDATE SET blocked_name = EXCLUDED.blocked_name", cancellationToken,
            ("p", b.PlayerId), ("b", b.BlockedId), ("n", b.BlockedName), ("at", b.CreatedAt));

        public Task DeleteBlockAsync(string playerId, string blockedId, CancellationToken cancellationToken) =>
            ExecuteAsync("DELETE FROM hadal.chat_blocks WHERE player_id = @p AND blocked_id = @b", cancellationToken, ("p", playerId), ("b", blockedId));

        public Task DeleteBlocksOfAsync(string playerId, CancellationToken cancellationToken) =>
            ExecuteAsync("DELETE FROM hadal.chat_blocks WHERE player_id = @p OR blocked_id = @p", cancellationToken, ("p", playerId));

        public Task AddReportAsync(ReportRecord r, CancellationToken cancellationToken) => ExecuteAsync(@"
INSERT INTO hadal.chat_reports (reporter_id, reporter_name, player_id, player_name, message_id, channel, body, reason, created_at)
VALUES (@rid, @rname, @pid, @pname, @mid, @ch, @body, @reason, @at)
ON CONFLICT (reporter_id, player_id, message_id) WHERE resolved_at IS NULL DO NOTHING", cancellationToken,
            ("rid", r.ReporterId), ("rname", r.ReporterName), ("pid", r.PlayerId), ("pname", r.PlayerName), ("mid", r.MessageId),
            ("ch", r.Channel), ("body", r.Text), ("reason", r.Reason), ("at", r.CreatedAt));

        public async Task<List<ReportRecord>> LoadReportsAsync(bool all, int limit, CancellationToken cancellationToken)
        {
            var list = new List<ReportRecord>();
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(@"
SELECT report_id, reporter_id, reporter_name, player_id, player_name, message_id, channel, body, reason, created_at, resolved_at, resolved_by, resolution
FROM hadal.chat_reports WHERE @all OR resolved_at IS NULL ORDER BY report_id DESC LIMIT @n", connection);
            command.Parameters.AddWithValue("all", all);
            command.Parameters.AddWithValue("n", limit);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                list.Add(new ReportRecord(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                    reader.GetInt64(5), reader.GetString(6), reader.GetString(7), reader.GetInt32(8), reader.GetFieldValue<DateTimeOffset>(9),
                    reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10), reader.GetString(11), reader.GetString(12)));
            return list;
        }

        public async Task<bool> ResolveReportAsync(long id, string by, string resolution, DateTimeOffset at, CancellationToken cancellationToken)
        {
            await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                "UPDATE hadal.chat_reports SET resolved_at = @at, resolved_by = @by, resolution = @res WHERE report_id = @id AND resolved_at IS NULL", connection);
            command.Parameters.AddWithValue("at", at);
            command.Parameters.AddWithValue("by", by);
            command.Parameters.AddWithValue("res", resolution);
            command.Parameters.AddWithValue("id", id);
            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        }
    }
}
