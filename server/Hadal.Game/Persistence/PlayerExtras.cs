using System.Text.Json;
using HADAL.Shared.Enums;
using HADAL.Shared.Simulation;

namespace Hadal.Game.Persistence
{
    /// <summary>
    /// Research, building-function (docs/24) and hero (docs/25) state stored as one JSON document per player
    /// (<c>hadal.players.extras</c>), so new systems do not need a table each.
    /// </summary>
    public static class PlayerExtras
    {
        private sealed record ActiveDoc(string NodeId, int TargetLevel, DateTimeOffset EndsAt, int Seconds);

        private sealed record BuildingDoc(
            DateTimeOffset? BoostEndsAt, string? MissionId, DateTimeOffset? MissionEndsAt, int MissionSeconds, int MissionSeed,
            DateTimeOffset? OverdriveEndsAt, DateTimeOffset? OverdriveReadyAt);

        private sealed record HeroDoc(string HeroId, int Level, int Stars, int Shards, int Slot);

        private sealed partial record Doc(
            Dictionary<string, int>? Research, List<ActiveDoc>? Active, Dictionary<string, BuildingDoc>? Buildings,
            List<HeroDoc>? Heroes = null, int SincePity = 0, DateTimeOffset? FreePullAt = null, QuestDoc? Quests = null,
            List<MarchDoc>? Marches = null, int ExpeditionCleared = 0, string? Avatar = null,
            Dictionary<string, long>? Troops = null, List<TrainingDoc>? Training = null,
            Dictionary<string, long>? Wounded = null, HealDoc? Healing = null,
            double? Sonar = null, DateTimeOffset? SonarAt = null, List<int>? MonsterWins = null, VipDoc? Vip = null,
            RenameDoc? Rename = null, PvpDoc? Pvp = null);

        private sealed record PvpDoc(DateTimeOffset? ShieldUntil, List<HADAL.Shared.DTOs.PvpReportDto>? WarLog);

        private sealed record RenameDoc(int Count, DateTimeOffset? At);

        /// <summary>The day's mail allowance used (MailRules), kept beside the positional documents.</summary>
        private sealed partial record Doc
        {
            public MailDoc? Mail { get; init; }
        }

        private sealed record MailDoc(long Day, int Count, Dictionary<string, long>? Sent);

        /// <summary>The command ledger (PlayerSession.Commands): saved with the state it protects.</summary>
        private sealed partial record Doc
        {
            public List<CommandDoc>? Commands { get; init; }
        }

        private sealed record CommandDoc(string Id, int? Result, string? Reason);

        /// <summary>The first-session guide (docs/34). A document without it is an account from before the guide.</summary>
        private sealed partial record Doc
        {
            public OnboardingDoc? Onboarding { get; init; }
        }

        private sealed record OnboardingDoc(int Status, int Index, DateTimeOffset? StartedAt, int Version = 0);

        /// <summary>The survival loop (docs/35): the running emergency and the roll schedule.</summary>
        private sealed partial record Doc
        {
            public SurvivalDoc? Survival { get; init; }
        }

        private sealed record EmergencyDoc(string Id, string Kind, string BuildingId, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt,
            DateTimeOffset? RepairEndsAt, int RepairSeconds);

        private sealed record SurvivalDoc(EmergencyDoc? Emergency, DateTimeOffset? LastAt, long RollHour);

        /// <summary>Phone notifications (docs/36): the player's choices and the phones that take push.</summary>
        private sealed partial record Doc
        {
            public NotifyDoc? Notify { get; init; }
        }

        private sealed record NotifyDoc(HADAL.Shared.DTOs.NotificationPrefsDto? Prefs, List<DeviceDoc>? Devices);

        private sealed record DeviceDoc(string DeviceId, string Token, string? Platform, DateTimeOffset UpdatedAt);

        /// <summary>The sonar dive (docs/43): the run under way or the last one, and the descent's one-time pay.</summary>
        private sealed partial record Doc
        {
            public DiveDoc? Dive { get; init; }
            public bool DescentRewarded { get; init; }
            public int SubmarineRefit { get; init; }
        }

        private sealed record DiveDoc(bool Active, int Chapter, int Seed, int Node, int Hull, int Pings, List<int>? Revealed, bool Pending,
            Dictionary<string, long>? Cargo, bool Rewarded, string? EndReason, int Step, int HullMax = 0, int DepthRating = 0, int CargoPercent = 0,
            Dictionary<string, int>? Finds = null);

        private static string Serialize(PlayerState state, Doc doc) => JsonSerializer.Serialize(doc with
        {
            Dive = state.Dive is { } d
                ? new DiveDoc(d.Active, d.Chapter, d.Seed, d.Node, d.Hull, d.Pings, d.Revealed.ToList(), d.Pending,
                    d.Cargo.ToDictionary(p => p.Key.ToString(), p => p.Value), d.Rewarded, d.EndReason, d.Step, d.HullMax, d.DepthRating, d.CargoPercent,
                    d.Finds.Count == 0 ? null : new Dictionary<string, int>(d.Finds))
                : null,
            DescentRewarded = state.DescentRewarded,
            SubmarineRefit = (int)state.SubmarineRefit,
            Mail = new MailDoc(state.MailDay, state.MailsSent, state.MailSent.ToDictionary(p => p.Key.ToString(), p => p.Value)),
            Commands = state.RecentCommands.Count == 0 ? null
                : state.RecentCommands.Select(c => new CommandDoc(c.Id, c.Result is { } r ? (int)r : null, c.Reason)).ToList(),
            Onboarding = state.OnboardingStatus == HADAL.Shared.Simulation.OnboardingStatus.Unknown ? null
                : new OnboardingDoc((int)state.OnboardingStatus, state.OnboardingIndex, state.OnboardingStartedAt, state.OnboardingVersion),
            Survival = state.Emergency == null && state.LastEmergencyAt == null && state.EmergencyRollHour == 0 ? null
                : new SurvivalDoc(state.Emergency is { } e
                        ? new EmergencyDoc(e.Id, e.Kind, e.BuildingId, e.StartedAt, e.ExpiresAt, e.RepairEndsAt, e.RepairSeconds)
                        : null,
                    state.LastEmergencyAt, state.EmergencyRollHour),
            Notify = state.NotifyPrefs == null && state.PushDevices.Count == 0 ? null
                : new NotifyDoc(state.NotifyPrefs?.Copy(),
                    state.PushDevices.Select(d => new DeviceDoc(d.DeviceId, d.Token, d.Platform, d.UpdatedAt)).ToList())
        });

        private sealed record VipDoc(long Points, int Streak, long LoginDay, long ChestDay);

        private sealed record HealDoc(Dictionary<string, long>? Troops, DateTimeOffset StartedAt, DateTimeOffset EndsAt, Dictionary<string, long>? Cost);

        private sealed record TrainingDoc(string BuildingId, string Type, int Tier, int Count, DateTimeOffset StartedAt, DateTimeOffset EndsAt,
            Dictionary<string, long>? Cost);

        private sealed record MarchDoc(
            string Id, string NodeId, string NodeType, int NodeLevel, int X, int Y, DateTimeOffset StartedAt, DateTimeOffset ArrivesAt,
            DateTimeOffset GatheredAt, DateTimeOffset HomeAt, long Reserved, Dictionary<string, double>? Rates, Dictionary<string, long>? Cargo,
            string? HeroId = null, int Crew = 0, int FromX = 0, int FromY = 0,
            List<string>? HeroIds = null, List<long>? HeroTroops = null, Dictionary<string, long>? Troops = null,
            string? Kind = null, BattleDoc? Battle = null, PvpInfo? Pvp = null, Dictionary<string, long>? WoundedAboard = null);

        private sealed record BattleDoc(bool Won, int Rounds, Dictionary<string, long>? Lost, Dictionary<string, long>? EnemyStart,
            Dictionary<string, long>? EnemyLost, Dictionary<string, int>? Rewards, bool FirstWin, bool Reported);

        private sealed record QuestDoc(
            int ChapterIndex, Dictionary<string, long>? Counters, Dictionary<string, long>? Daily, int DailyDay,
            List<string>? ClaimedDaily, int DailyPoints, List<int>? ClaimedChests, Dictionary<string, int>? Items, Dictionary<string, int>? HeroCards);

        public static string Write(PlayerState state)
        {
            var buildings = new Dictionary<string, BuildingDoc>();
            foreach (var b in state.Buildings)
            {
                if (b.BoostEndsAt == null && b.MissionEndsAt == null && b.OverdriveEndsAt == null && b.OverdriveReadyAt == null)
                    continue;
                buildings[b.BuildingId] = new BuildingDoc(b.BoostEndsAt, b.MissionId, b.MissionEndsAt, b.MissionSeconds, b.MissionSeed,
                    b.OverdriveEndsAt, b.OverdriveReadyAt);
            }

            return Serialize(state, new Doc(
                new Dictionary<string, int>(state.ResearchLevels),
                state.ActiveResearch.Select(a => new ActiveDoc(a.NodeId, a.TargetLevel, a.EndsAt, a.Seconds)).ToList(),
                buildings,
                state.Heroes.Select(h => new HeroDoc(h.HeroId, h.Level, h.Stars, h.Shards, h.Slot)).ToList(),
                state.SincePity,
                state.FreePullAt,
                new QuestDoc(state.ChapterIndex, new Dictionary<string, long>(state.QuestCounters), new Dictionary<string, long>(state.DailyCounters),
                    state.DailyDay, state.ClaimedDaily.ToList(), state.DailyPoints, state.ClaimedChests.ToList(),
                    new Dictionary<string, int>(state.Items), new Dictionary<string, int>(state.HeroCards)),
                state.Marches.Select(m => new MarchDoc(m.Id, m.NodeId, m.NodeType, m.NodeLevel, m.X, m.Y, m.StartedAt, m.ArrivesAt,
                    m.GatheredAt, m.HomeAt, m.Reserved,
                    m.Rates.ToDictionary(p => p.Key.ToString(), p => p.Value), m.Cargo.ToDictionary(p => p.Key.ToString(), p => p.Value),
                    m.HeroId, m.Crew, m.FromX, m.FromY, m.HeroIds.ToList(), m.HeroTroops.ToList(), new Dictionary<string, long>(m.Troops),
                    m.Kind, m.Battle == null ? null : new BattleDoc(m.Battle.Won, m.Battle.Rounds, m.Battle.Lost, m.Battle.EnemyStart, m.Battle.EnemyLost,
                        m.Battle.Rewards, m.Battle.FirstWin, m.Battle.Reported),
                    m.Pvp, m.WoundedAboard.Count == 0 ? null : new Dictionary<string, long>(m.WoundedAboard))).ToList(),
                state.ExpeditionCleared,
                state.AvatarId,
                new Dictionary<string, long>(state.Troops),
                state.Training.Select(t => new TrainingDoc(t.BuildingId, t.Type, t.Tier, t.Count, t.StartedAt, t.EndsAt,
                    t.Cost.ToDictionary(p => p.Key.ToString(), p => p.Value))).ToList(),
                new Dictionary<string, long>(state.Wounded),
                state.Healing == null ? null : new HealDoc(new Dictionary<string, long>(state.Healing.Troops), state.Healing.StartedAt, state.Healing.EndsAt,
                    state.Healing.Cost.ToDictionary(p => p.Key.ToString(), p => p.Value)),
                state.SonarStored, state.SonarAt, state.MonsterWins.ToList(),
                new VipDoc(state.VipPoints, state.VipStreak, state.VipLoginDay, state.VipChestDay),
                new RenameDoc(state.RenameCount, state.RenamedAt),
                new PvpDoc(state.ShieldUntil, state.WarLog.Count == 0 ? null : state.WarLog.ToList())));
        }

        private static Dictionary<ResourceType, T> Resources<T>(Dictionary<string, T>? map)
        {
            var result = new Dictionary<ResourceType, T>();
            foreach (var pair in map ?? new Dictionary<string, T>())
                if (Enum.TryParse(pair.Key, out ResourceType resource))
                    result[resource] = pair.Value;
            return result;
        }

        /// <summary>Applies a stored document to a freshly loaded player (after its buildings).</summary>
        public static void Read(string? json, PlayerState state)
        {
            if (string.IsNullOrWhiteSpace(json))
                return;

            Doc? doc;
            try
            {
                doc = JsonSerializer.Deserialize<Doc>(json);
            }
            catch (JsonException)
            {
                return; // a damaged document must not lock the player out
            }

            if (doc == null)
                return;

            foreach (var pair in doc.Research ?? new Dictionary<string, int>())
                state.ResearchLevels[pair.Key] = pair.Value;
            foreach (var a in doc.Active ?? new List<ActiveDoc>())
                state.ActiveResearch.Add(new ActiveResearch { NodeId = a.NodeId, TargetLevel = a.TargetLevel, EndsAt = a.EndsAt, Seconds = a.Seconds });

            foreach (var h in doc.Heroes ?? new List<HeroDoc>())
                state.Heroes.Add(new OwnedHeroState { HeroId = h.HeroId, Level = h.Level, Stars = h.Stars, Shards = h.Shards, Slot = h.Slot });
            state.SincePity = doc.SincePity;
            state.FreePullAt = doc.FreePullAt;

            if (doc.Quests is { } q)
            {
                state.ChapterIndex = q.ChapterIndex;
                foreach (var pair in q.Counters ?? new Dictionary<string, long>())
                    state.QuestCounters[pair.Key] = pair.Value;
                foreach (var pair in q.Daily ?? new Dictionary<string, long>())
                    state.DailyCounters[pair.Key] = pair.Value;
                state.DailyDay = q.DailyDay;
                state.ClaimedDaily.UnionWith(q.ClaimedDaily ?? new List<string>());
                state.DailyPoints = q.DailyPoints;
                state.ClaimedChests.UnionWith(q.ClaimedChests ?? new List<int>());
                foreach (var pair in q.Items ?? new Dictionary<string, int>())
                    state.Items[pair.Key] = pair.Value;
                foreach (var pair in q.HeroCards ?? new Dictionary<string, int>())
                    state.HeroCards[pair.Key] = pair.Value;
            }

            foreach (var m in doc.Marches ?? new List<MarchDoc>())
            {
                state.Marches.Add(new MarchState
                {
                    Id = m.Id, NodeId = m.NodeId, NodeType = m.NodeType, NodeLevel = m.NodeLevel, X = m.X, Y = m.Y,
                    StartedAt = m.StartedAt, ArrivesAt = m.ArrivesAt, GatheredAt = m.GatheredAt, HomeAt = m.HomeAt, Reserved = m.Reserved,
                    Rates = Resources(m.Rates), Cargo = Resources(m.Cargo),
                    HeroId = m.HeroId ?? string.Empty, Crew = m.Crew, FromX = m.FromX, FromY = m.FromY,
                    HeroIds = m.HeroIds ?? new List<string>(), HeroTroops = m.HeroTroops ?? new List<long>(),
                    Troops = new Dictionary<string, long>(m.Troops ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                    Kind = m.Kind ?? "gather",
                    Pvp = m.Pvp,
                    WoundedAboard = new Dictionary<string, long>(m.WoundedAboard ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                    Battle = m.Battle == null ? null : new BattleState
                    {
                        Won = m.Battle.Won, Rounds = m.Battle.Rounds, FirstWin = m.Battle.FirstWin, Reported = m.Battle.Reported,
                        Lost = new Dictionary<string, long>(m.Battle.Lost ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                        EnemyStart = new Dictionary<string, long>(m.Battle.EnemyStart ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                        EnemyLost = new Dictionary<string, long>(m.Battle.EnemyLost ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                        Rewards = new Dictionary<string, int>(m.Battle.Rewards ?? new Dictionary<string, int>(), StringComparer.Ordinal)
                    }
                });
            }

            state.ExpeditionCleared = doc.ExpeditionCleared;
            state.DescentRewarded = doc.DescentRewarded;
            state.SubmarineRefit = DiveRules.IsRefit(doc.SubmarineRefit) ? (SubmarineRefit)doc.SubmarineRefit : SubmarineRefit.None;
            if (doc.Dive is { } dive)
            {
                state.Dive = new DiveRun
                {
                    Active = dive.Active, Chapter = dive.Chapter, Seed = dive.Seed, Node = dive.Node, Hull = dive.Hull, Pings = dive.Pings,
                    Pending = dive.Pending, Rewarded = dive.Rewarded, EndReason = dive.EndReason ?? string.Empty, Step = dive.Step,
                    // Runs saved before the submarine stats existed keep the old fixed submarine.
                    HullMax = dive.HullMax > 0 ? dive.HullMax : DiveRules.HullMax,
                    DepthRating = dive.DepthRating > 0 ? dive.DepthRating : int.MaxValue,
                    CargoPercent = dive.CargoPercent > 0 ? dive.CargoPercent : 100
                };
                state.Dive.Revealed.UnionWith(dive.Revealed ?? new List<int>());
                foreach (var pair in dive.Cargo ?? new Dictionary<string, long>())
                    if (Enum.TryParse<ResourceType>(pair.Key, out var resource))
                        state.Dive.Cargo[resource] = pair.Value;
                foreach (var pair in dive.Finds ?? new Dictionary<string, int>())
                    if (pair.Value > 0)
                        state.Dive.Finds[pair.Key] = pair.Value;
            }
            state.AvatarId = doc.Avatar ?? string.Empty;
            foreach (var pair in doc.Troops ?? new Dictionary<string, long>())
                state.Troops[pair.Key] = pair.Value;
            if (doc.Sonar is { } sonar)
            {
                state.SonarStored = sonar;
                state.SonarAt = doc.SonarAt ?? DateTimeOffset.UtcNow;
            }

            state.MonsterWins.UnionWith(doc.MonsterWins ?? new List<int>());
            if (doc.Vip is { } vip)
            {
                state.VipPoints = vip.Points;
                state.VipStreak = vip.Streak;
                state.VipLoginDay = vip.LoginDay;
                state.VipChestDay = vip.ChestDay;
            }

            if (doc.Pvp is { } pvp)
            {
                state.ShieldUntil = pvp.ShieldUntil;
                state.WarLog.AddRange(pvp.WarLog ?? new List<HADAL.Shared.DTOs.PvpReportDto>());
            }

            if (doc.Mail is { } mail)
            {
                state.MailDay = mail.Day;
                state.MailsSent = mail.Count;
                state.MailSent.Clear();
                foreach (var pair in mail.Sent ?? new Dictionary<string, long>())
                {
                    if (Enum.TryParse<ResourceType>(pair.Key, out var type))
                        state.MailSent[type] = pair.Value;
                }
            }

            state.RecentCommands.Clear();
            foreach (var c in doc.Commands ?? new List<CommandDoc>())
            {
                if (!string.IsNullOrEmpty(c.Id))
                    state.RecentCommands.Add(new CommandRecord
                    {
                        Id = c.Id, Result = c.Result is { } r ? (HADAL.Shared.Enums.CommandResultCode)r : null, Reason = c.Reason ?? string.Empty
                    });
            }

            if (doc.Rename is { } rename)
            {
                state.RenameCount = rename.Count;
                state.RenamedAt = rename.At;
            }
            foreach (var pair in doc.Wounded ?? new Dictionary<string, long>())
                state.Wounded[pair.Key] = pair.Value;
            if (doc.Healing is { } heal)
            {
                state.Healing = new HealState
                {
                    Troops = new Dictionary<string, long>(heal.Troops ?? new Dictionary<string, long>(), StringComparer.Ordinal),
                    StartedAt = heal.StartedAt, EndsAt = heal.EndsAt,
                    Cost = (heal.Cost ?? new Dictionary<string, long>()).Where(p => Enum.TryParse<ResourceType>(p.Key, out _))
                        .ToDictionary(p => Enum.Parse<ResourceType>(p.Key), p => p.Value)
                };
            }

            foreach (var t in doc.Training ?? new List<TrainingDoc>())
            {
                state.Training.Add(new TrainingState
                {
                    BuildingId = t.BuildingId, Type = t.Type, Tier = t.Tier, Count = t.Count, StartedAt = t.StartedAt, EndsAt = t.EndsAt,
                    Cost = (t.Cost ?? new Dictionary<string, long>())
                        .Where(p => Enum.TryParse<ResourceType>(p.Key, out _))
                        .ToDictionary(p => Enum.Parse<ResourceType>(p.Key), p => p.Value)
                });
            }

            if (doc.Onboarding is { } onboarding && Enum.IsDefined(typeof(HADAL.Shared.Simulation.OnboardingStatus), onboarding.Status))
            {
                state.OnboardingStatus = (HADAL.Shared.Simulation.OnboardingStatus)onboarding.Status;
                state.OnboardingIndex = Math.Max(0, onboarding.Index);
                state.OnboardingStartedAt = onboarding.StartedAt;
                state.OnboardingVersion = onboarding.Version;
            }

            if (doc.Survival is { } survival)
            {
                state.LastEmergencyAt = survival.LastAt;
                state.EmergencyRollHour = survival.RollHour;
                state.Emergency = survival.Emergency is { } e && !string.IsNullOrEmpty(e.Id)
                    ? new EmergencyState
                    {
                        Id = e.Id, Kind = e.Kind ?? string.Empty, BuildingId = e.BuildingId ?? string.Empty, StartedAt = e.StartedAt,
                        ExpiresAt = e.ExpiresAt, RepairEndsAt = e.RepairEndsAt, RepairSeconds = e.RepairSeconds
                    }
                    : null;
            }

            if (doc.Notify is { } notify)
            {
                state.NotifyPrefs = notify.Prefs == null ? null : HADAL.Shared.Simulation.NotificationRules.Sanitize(notify.Prefs);
                state.PushDevices.Clear();
                foreach (var d in notify.Devices ?? new List<DeviceDoc>())
                {
                    if (!string.IsNullOrEmpty(d.Token))
                        state.PushDevices.Add(new PushDevice { DeviceId = d.DeviceId ?? string.Empty, Token = d.Token, Platform = d.Platform ?? string.Empty, UpdatedAt = d.UpdatedAt });
                }
            }

            foreach (var b in state.Buildings)
            {
                if (doc.Buildings == null || !doc.Buildings.TryGetValue(b.BuildingId, out var d))
                    continue;
                b.BoostEndsAt = d.BoostEndsAt;
                b.MissionId = d.MissionId ?? string.Empty;
                b.MissionEndsAt = d.MissionEndsAt;
                b.MissionSeconds = d.MissionSeconds;
                b.MissionSeed = d.MissionSeed;
                b.OverdriveEndsAt = d.OverdriveEndsAt;
                b.OverdriveReadyAt = d.OverdriveReadyAt;
            }
        }
    }
}
