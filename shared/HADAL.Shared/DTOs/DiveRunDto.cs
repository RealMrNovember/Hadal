using ProtoBuf;

namespace HADAL.Shared.DTOs
{
    /// <summary>The player's sonar dive (entity <c>EntityIds.DiveRun</c>, docs/43): the run and its last step.</summary>
    [ProtoContract]
    public sealed class DiveRunDto
    {
        /// <summary>A run is under way; false after it ended (the last run's result stays readable).</summary>
        [ProtoMember(1)] public bool Active { get; set; }
        [ProtoMember(2)] public int Chapter { get; set; }

        /// <summary>The chart seed: <c>SonarChart.Generate(Chapter, Seed)</c> draws the same chart as the server.</summary>
        [ProtoMember(3)] public int Seed { get; set; }

        /// <summary>The contact the submarine is on (0 = start).</summary>
        [ProtoMember(4)] public int Node { get; set; }
        [ProtoMember(5)] public int Hull { get; set; }
        [ProtoMember(6)] public int HullMax { get; set; }
        [ProtoMember(7)] public int Pings { get; set; }

        /// <summary>Contacts identified by a ping or by passing next to them.</summary>
        [ProtoMember(8)] public int[] Revealed { get; set; } = System.Array.Empty<int>();

        /// <summary>The run waits for an encounter or wreck choice at <see cref="Node"/>.</summary>
        [ProtoMember(9)] public bool Pending { get; set; }

        /// <summary>Carried cargo, paid when the run ends.</summary>
        [ProtoMember(10)] public RewardEntryDto[] Cargo { get; set; } = System.Array.Empty<RewardEntryDto>();

        /// <summary>This run carries resource cargo (one of the day's rewarded dives, or the first descent).</summary>
        [ProtoMember(11)] public bool Rewarded { get; set; }

        /// <summary>Set when the run ended: <see cref="DiveEnds"/>.</summary>
        [ProtoMember(12)] public string EndReason { get; set; } = string.Empty;

        /// <summary>What the run paid when it ended (cargo plus a boss's first-clear rewards).</summary>
        [ProtoMember(13)] public RewardEntryDto[] Paid { get; set; } = System.Array.Empty<RewardEntryDto>();

        [ProtoMember(14)] public DiveEventDto? Event { get; set; }

        /// <summary>The player's power the fights are judged with.</summary>
        [ProtoMember(15)] public long Power { get; set; }

        /// <summary>The boss fell for the first time on this run.</summary>
        [ProtoMember(16)] public bool FirstClear { get; set; }

        /// <summary>Increases with every step, so the client can tell a new event from the same one sent again.</summary>
        [ProtoMember(17)] public int Step { get; set; }

        /// <summary>Metres the submarine is rated to (docs/07); deeper rows cost overpressure hull every step.</summary>
        [ProtoMember(18)] public int DepthRating { get; set; }

        /// <summary>Cargo hold as a share of the base haul (100 = no Submarine Dock).</summary>
        [ProtoMember(19)] public int CargoPercent { get; set; }

        /// <summary>The Submarine Dock's level the stats come from.</summary>
        [ProtoMember(20)] public int DockLevel { get; set; }

        /// <summary>The submarine's refit (<c>SubmarineRefit</c> as an int; 0 = none).</summary>
        [ProtoMember(21)] public int Refit { get; set; }

        /// <summary>Zone finds aboard (items): paid when the run ends, lost if it sinks.</summary>
        [ProtoMember(22)] public RewardEntryDto[] Finds { get; set; } = System.Array.Empty<RewardEntryDto>();
    }

    /// <summary>What happened at the last contact.</summary>
    [ProtoContract]
    public sealed class DiveEventDto
    {
        /// <summary><c>SonarNodeKind</c> as an int; 0 for a ping or surfacing.</summary>
        [ProtoMember(1)] public int Kind { get; set; }
        [ProtoMember(2)] public int Node { get; set; }
        [ProtoMember(3)] public int HullBefore { get; set; }
        [ProtoMember(4)] public int HullAfter { get; set; }

        /// <summary>Hull lost to pressure on the way down to this contact (included in the hull change).</summary>
        [ProtoMember(5)] public int Pressure { get; set; }

        [ProtoMember(6)] public long EnemyPower { get; set; }
        [ProtoMember(7)] public DiveRoundDto[] Rounds { get; set; } = System.Array.Empty<DiveRoundDto>();

        /// <summary>Cargo found here.</summary>
        [ProtoMember(8)] public RewardEntryDto[] Found { get; set; } = System.Array.Empty<RewardEntryDto>();

        /// <summary>Encounter species id.</summary>
        [ProtoMember(9)] public string Species { get; set; } = string.Empty;

        /// <summary>The choice made, or <see cref="DiveOutcomes"/> for what it led to.</summary>
        [ProtoMember(10)] public string Outcome { get; set; } = string.Empty;
    }

    [ProtoContract]
    public sealed class DiveRoundDto
    {
        [ProtoMember(1)] public int HullLoss { get; set; }

        /// <summary>The enemy's remaining share after the round, 0–100.</summary>
        [ProtoMember(2)] public int EnemyLeft { get; set; }
    }

    public static class DiveEnds
    {
        public const string Surfaced = "surfaced";
        public const string Boss = "boss";
        public const string Sunk = "sunk";
        public const string Arrived = "arrived";
    }

    public static class DiveOutcomes
    {
        public const string Won = "won";
        public const string Sunk = "sunk";
        public const string Repaired = "repaired";
        public const string Startled = "startled";
        public const string Waiting = "waiting";
        public const string Pinged = "pinged";
    }
}
