using HADAL.Shared.Enums;

namespace Hadal.Game
{
    /// <summary>A sonar dive (docs/43): where the submarine is, its hull and pings, what it carries.</summary>
    public sealed class DiveRun
    {
        public bool Active { get; set; }
        public int Chapter { get; set; }
        public int Seed { get; set; }

        /// <summary>The contact the submarine is on (<c>SonarChart.NodeId</c>; 0 = start).</summary>
        public int Node { get; set; }

        public int Hull { get; set; }
        public int Pings { get; set; }

        /// <summary>The submarine at the start of the run (Submarine Dock level then; docs/07).</summary>
        public int HullMax { get; set; } = HADAL.Shared.Simulation.DiveRules.HullMax;
        public int DepthRating { get; set; } = int.MaxValue;
        public int CargoPercent { get; set; } = 100;
        public HashSet<int> Revealed { get; } = new();

        /// <summary>Waiting for the encounter or wreck choice at <see cref="Node"/>.</summary>
        public bool Pending { get; set; }

        public Dictionary<ResourceType, long> Cargo { get; } = new();

        /// <summary>Zone finds carried (item id → count): paid when the run ends, lost if it sinks.</summary>
        public Dictionary<string, int> Finds { get; } = new(StringComparer.Ordinal);
        public bool Rewarded { get; set; }
        public string EndReason { get; set; } = string.Empty;
        public int Step { get; set; }
    }
}
