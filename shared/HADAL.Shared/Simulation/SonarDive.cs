using System;
using System.Collections.Generic;
using System.Linq;
using HADAL.Shared.Catalog;

namespace HADAL.Shared.Simulation
{
    /// <summary>What a contact on the sonar chart turns out to be (docs/43).</summary>
    public enum SonarNodeKind
    {
        Battle = 1,
        Elite = 2,
        Encounter = 3,
        Wreck = 4,
        Vent = 5,
        Boss = 6
    }

    /// <summary>One contact on the chart. <see cref="Id"/> is row × 10 + index; the start above row 1 is 0.</summary>
    public sealed class SonarNode
    {
        public int Row;
        public int Index;
        public SonarNodeKind Kind;

        /// <summary>Echo size shown before the contact is identified: 1 small, 2 medium, 3 large.</summary>
        public int Echo;

        /// <summary>Species id for an encounter (docs/rehber 08 §5.6); empty otherwise.</summary>
        public string Species = string.Empty;

        /// <summary>Ids of the linked contacts in the next row.</summary>
        public int[] Next = Array.Empty<int>();

        /// <summary>A zone hazard on this contact (docs/07): a current, or an ambush on a fight.</summary>
        public SonarHazard Hazard;

        /// <summary>Dark water: the contact is not seen from the row above; only a ping or arriving shows what it is.</summary>
        public bool Dark;

        public int Id => SonarChart.NodeId(Row, Index);
    }

    /// <summary>
    /// A chapter's sonar chart: rows of contacts from the top of the depth band to the boss, drawn from the chapter and a
    /// seed with <see cref="SplitMix"/> so the server and every client draw the same chart.
    /// </summary>
    public sealed class SonarChart
    {
        public const int StartId = 0;

        /// <summary>Species of the descent (chapter 0, docs/rehber 08 §5.2) and of each chapter (§5.6).</summary>
        private static readonly string[][] Species =
        {
            new[] { "barreleye", "giant_siphonophore", "frilled_shark", "giant_squid", "vampire_squid", "anglerfish", "giant_isopod", "tube_worm", "yeti_crab" },
            new[] { "bigfin_squid", "dumbo_octopus", "supergiant_amphipod" },
            new[] { "dumbo_octopus", "galathea_cusk_eel", "kermadec_snailfish" },
            new[] { "kermadec_snailfish", "mariana_snailfish", "deep_prawn" },
            new[] { "supergiant_amphipod", "deep_prawn", "japan_trench_snailfish" },
            new[] { "mariana_snailfish", "japan_trench_snailfish", "hadal_amphipod" },
            new[] { "supergiant_amphipod", "hadal_sea_cucumbers" },
            new[] { "hadal_amphipod", "hadal_sea_cucumbers", "xenophyophore" },
            new[] { "hadal_amphipod", "hadal_sea_cucumbers", "xenophyophore" },
            new[] { "hadal_amphipod", "hadal_sea_cucumbers", "xenophyophore" },
            new[] { "hadal_amphipod", "hadal_sea_cucumbers", "xenophyophore" }
        };

        public int Chapter { get; private set; }
        public int Seed { get; private set; }

        /// <summary>Rows 1..<see cref="Depth"/>; index 0 holds the start.</summary>
        public SonarNode[][] Rows { get; private set; } = Array.Empty<SonarNode[]>();

        public int Depth => Rows.Length - 1;

        public static int NodeId(int row, int index) => row * 10 + index;

        public static int RowOf(int id) => id / 10;

        public SonarNode? Node(int id)
        {
            // Ids come from commands: a negative id would otherwise give row 0 and a negative index.
            if (id < 0)
                return null;
            var row = RowOf(id);
            var index = id % 10;
            return row >= 0 && row < Rows.Length && index < Rows[row].Length ? Rows[row][index] : null;
        }

        public IEnumerable<SonarNode> All => Rows.SelectMany(r => r);

        /// <summary>Rows in a chapter: 5 for the descent, one per stage for the campaign chapters (boss last).</summary>
        public static int RowsFor(int chapter, int stages) => chapter <= 0 ? DiveRules.DescentRows : stages;

        public static SonarChart Generate(int chapter, int seed, int stages = 10)
        {
            var rng = new SplitMix(unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL ^ (ulong)(chapter + 1) * 0xBF58476D1CE4E5B9UL));
            var depth = RowsFor(chapter, stages);
            var rows = new SonarNode[depth + 1][];
            rows[0] = new[] { new SonarNode { Row = 0, Index = 0, Kind = SonarNodeKind.Vent, Echo = 1 } };

            var pool = Species[Math.Max(0, Math.Min(chapter, Species.Length - 1))];
            var ventPlaced = false;
            var ventAbove = false;
            for (var row = 1; row <= depth; row++)
            {
                var last = row == depth;
                var width = last ? 1 : 2 + rng.Next(2);
                var nodes = new SonarNode[width];
                for (var i = 0; i < width; i++)
                {
                    var kind = last
                        ? chapter <= 0 ? SonarNodeKind.Wreck : SonarNodeKind.Boss
                        : PickKind(chapter, row, depth, ref rng);
                    nodes[i] = new SonarNode { Row = row, Index = i, Kind = kind };
                }

                if (!last)
                    Balance(chapter, row, depth, nodes, ref rng, ref ventPlaced, ventAbove);
                ventAbove = nodes.Any(n => n.Kind == SonarNodeKind.Vent);

                foreach (var n in nodes)
                {
                    n.Echo = EchoOf(n.Kind, ref rng);
                    if (n.Kind == SonarNodeKind.Encounter)
                        n.Species = pool[rng.Next(pool.Length)];
                }

                rows[row] = nodes;
            }

            for (var row = 0; row < depth; row++)
                Link(rows[row], rows[row + 1], ref rng);

            AddHazards(chapter, seed, rows);
            return new SonarChart { Chapter = chapter, Seed = seed, Rows = rows };
        }

        private static SonarNodeKind PickKind(int chapter, int row, int depth, ref SplitMix rng)
        {
            if (chapter <= 0)
            {
                var d = rng.Next(100);
                return d < 50 ? SonarNodeKind.Encounter : d < 80 ? SonarNodeKind.Wreck : SonarNodeKind.Vent;
            }

            if (row == 1)
                return rng.Next(100) < 75 ? SonarNodeKind.Battle : SonarNodeKind.Encounter;

            var roll = rng.Next(100);
            var elite = row >= 4 ? 12 : 0;
            if (roll < 48 - elite)
                return SonarNodeKind.Battle;
            if (roll < 48)
                return SonarNodeKind.Elite;
            if (roll < 66)
                return SonarNodeKind.Encounter;
            if (roll < 86)
                return SonarNodeKind.Wreck;
            return SonarNodeKind.Vent;
        }

        /// <summary>
        /// Keeps a chapter readable: every campaign row has a fight, at most one vent a row, never vents on two rows in a
        /// row (a vent chain repaired the hull twice for free in the 2026-12-05 playtest), and one vent somewhere in the
        /// lower half so the boss is always reachable with a repaired hull.
        /// </summary>
        private static void Balance(int chapter, int row, int depth, SonarNode[] nodes, ref SplitMix rng, ref bool ventPlaced, bool ventAbove)
        {
            var vents = nodes.Where(n => n.Kind == SonarNodeKind.Vent).Skip(ventAbove ? 0 : 1).ToList();
            foreach (var n in vents)
                n.Kind = chapter <= 0 ? SonarNodeKind.Encounter : ventAbove ? SonarNodeKind.Wreck : SonarNodeKind.Battle;
            if (chapter > 0 && !nodes.Any(n => n.Kind is SonarNodeKind.Battle or SonarNodeKind.Elite))
            {
                var others = nodes.Where(n => n.Kind != SonarNodeKind.Vent).ToArray();
                others[rng.Next(others.Length)].Kind = SonarNodeKind.Battle;
            }

            if (nodes.Any(n => n.Kind == SonarNodeKind.Vent))
                ventPlaced |= row >= depth / 2;

            // Rows have at least two contacts, so the vent can take a non-fight contact, or the last one when the
            // row is all fights (the forced fight above keeps the first).
            if (!ventPlaced && row == depth - 1)
            {
                var spare = nodes.LastOrDefault(n => n.Kind is not (SonarNodeKind.Battle or SonarNodeKind.Elite)) ?? nodes[nodes.Length - 1];
                spare.Kind = SonarNodeKind.Vent;
                ventPlaced = true;
                if (chapter > 0 && !nodes.Any(n => n.Kind is SonarNodeKind.Battle or SonarNodeKind.Elite))
                    nodes[0].Kind = SonarNodeKind.Battle;
            }
        }

        /// <summary>
        /// Zone hazards (docs/07), drawn from their own stream so a chart's shape does not change with them: currents from
        /// chapter 2, ambushes from chapter 4, dark-water rows from chapter 6, more of each the deeper the chapter.
        /// </summary>
        private static void AddHazards(int chapter, int seed, SonarNode[][] rows)
        {
            if (chapter < DiveRules.CurrentsFromChapter)
                return;
            var rng = new SplitMix(unchecked((ulong)(uint)seed * 0xD6E8FEB86659FD93UL ^ (ulong)(chapter + 7) * 0x94D049BB133111EBUL));
            var depth = rows.Length - 1;
            for (var row = 1; row < depth; row++)
            {
                var dark = chapter >= DiveRules.DarkFromChapter && row >= 3 && rng.Next(100) < 15 + 3 * chapter;
                foreach (var node in rows[row])
                {
                    node.Dark = dark;
                    if (node.Kind == SonarNodeKind.Battle && chapter >= DiveRules.AmbushFromChapter && rng.Next(100) < 10 + 3 * chapter)
                        node.Hazard = SonarHazard.Ambush;
                    else if (node.Kind is SonarNodeKind.Encounter or SonarNodeKind.Wreck or SonarNodeKind.Vent && rng.Next(100) < 10 + 2 * chapter)
                        node.Hazard = SonarHazard.Current;
                }
            }
        }

        private static int EchoOf(SonarNodeKind kind, ref SplitMix rng) => kind switch
        {
            SonarNodeKind.Boss or SonarNodeKind.Elite => 3,
            SonarNodeKind.Battle or SonarNodeKind.Wreck => 2,
            SonarNodeKind.Encounter => 1 + rng.Next(2),
            _ => 1
        };

        /// <summary>Each contact links to the nearest one or two below it; no contact below is left unreachable.</summary>
        private static void Link(SonarNode[] above, SonarNode[] below, ref SplitMix rng)
        {
            var links = above.Select(_ => new SortedSet<int>()).ToArray();
            for (var i = 0; i < above.Length; i++)
            {
                var centre = above.Length == 1 ? (below.Length - 1) / 2.0 : i * (below.Length - 1) / (double)(above.Length - 1);
                var near = (int)Math.Round(centre, MidpointRounding.AwayFromZero);
                links[i].Add(near);
                var side = near + (rng.Next(2) == 0 ? -1 : 1);
                if (above.Length == 1 || (side >= 0 && side < below.Length && rng.Next(100) < 60))
                {
                    if (above.Length == 1)
                        for (var j = 0; j < below.Length; j++)
                            links[i].Add(j);
                    else
                        links[i].Add(side);
                }
            }

            for (var j = 0; j < below.Length; j++)
            {
                if (links.Any(l => l.Contains(j)))
                    continue;
                var nearest = Enumerable.Range(0, above.Length)
                    .OrderBy(i => Math.Abs((above.Length == 1 ? 0 : i * (below.Length - 1) / (double)(above.Length - 1)) - j))
                    .First();
                links[nearest].Add(j);
            }

            for (var i = 0; i < above.Length; i++)
                above[i].Next = links[i].Select(j => below[j].Id).ToArray();
        }
    }

    /// <summary>The dive's numbers (docs/43). Shared so the client can explain what a choice will cost.</summary>
    public static class DiveRules
    {
        public const int DescentRows = 5;
        public const int HullMax = 100;
        public const int Pings = 3;
        public const int VentRepair = 30;
        public const int DeepSalvageHull = 15;
        public const int ObserveStartleHull = 10;
        public const int ObserveStartlePercent = 30;
        public const int RefundBeforeRow = 3;

        /// <summary>Hull lost on each step down: deeper chapters wear the hull faster.</summary>
        public static int PressureCost(int chapter) => chapter <= 0 ? 1 : 2 + chapter / 2;

        // --- The submarine (docs/07): the Submarine Dock is the dive submarine --------------------------------------

        public const string DockId = "submarine_dock";

        /// <summary>Hull per Dock level (bounded so fights stay about routes and power, not raw hull).</summary>
        public const int HullPerDockLevel = 2;

        /// <summary>Metres the hull is rated to with no Dock, and per Dock level.</summary>
        public const int DepthRatingBase = 6000;
        public const int DepthPerDockLevel = 250;

        /// <summary>Every step below the rating costs one more hull per this many metres too deep.</summary>
        public const int OverpressureMetres = 100;

        /// <summary>What a Dock level gives the dive: hull, pings, cargo share and the depth it is rated to.</summary>
        public static SubmarineStats Submarine(int dockLevel) => Submarine(dockLevel, SubmarineRefit.None);

        /// <summary>The submarine with its refit: the refit's bonus grows with every refit tier (one per 10 Dock levels).</summary>
        public static SubmarineStats Submarine(int dockLevel, SubmarineRefit refit)
        {
            var level = Math.Max(0, dockLevel);
            var tier = RefitTier(level);
            var pings = Pings + level / 10 + (refit == SubmarineRefit.Scout ? ScoutPingsPerTier * tier : 0);
            var cargo = 100 + 2 * level + (refit == SubmarineRefit.Hauler ? HaulerCargoPerTier * tier : 0);
            var rating = DepthRatingBase + DepthPerDockLevel * level + (refit == SubmarineRefit.Bathyscaphe ? BathyscapheDepthPerTier * tier : 0);
            return new SubmarineStats(HullMax + HullPerDockLevel * level, pings, cargo, rating);
        }

        // --- Refits (docs/07): from Dock Lv.10 the submarine specialises; the bonus grows every 10 Dock levels ---------

        public const int RefitFromLevel = 10;
        public const int RefitLevelsPerTier = 10;
        public const int ScoutPingsPerTier = 1;
        public const int HaulerCargoPerTier = 10;
        public const int BathyscapheDepthPerTier = 400;

        /// <summary>Hadalite to change an existing refit (the first one is free).</summary>
        public const int RefitChangeHadalite = 50;

        /// <summary>Refit tier at a Dock level: 0 below Lv.10, then one more every 10 levels.</summary>
        public static int RefitTier(int dockLevel) => dockLevel < RefitFromLevel ? 0 : dockLevel / RefitLevelsPerTier;

        public static bool IsRefit(int value) => value is (int)SubmarineRefit.Scout or (int)SubmarineRefit.Hauler or (int)SubmarineRefit.Bathyscaphe;

        /// <summary>Metres at a row: the descent runs from the twilight zone to 6,000 m, chapters 500 m each from 6,000 m.</summary>
        public static int DepthAt(int chapter, int row)
        {
            if (chapter <= 0)
                return 200 + row * (DepthRatingBase - 200) / DescentRows;
            var top = 6000 + (chapter - 1) * 500;
            var bottom = chapter >= 10 ? 10935 : top + 500;
            return top + row * (bottom - top) / 10;
        }

        // --- Zone finds (docs/07): every depth zone's wrecks hold something of their own ---------------------------

        /// <summary>Chance a deep salvage of a wreck turns up the zone's find (chapters 1-10, rewarded runs).</summary>
        public const int ZoneFindPercent = 35;

        /// <summary>The zone's find: an item (chest or hero cards) and some Hadalite. Lost if the hull sinks.</summary>
        public static ZoneFind FindOf(int chapter) => chapter switch
        {
            1 => new ZoneFind("chest_bronze", 1, 5),
            2 => new ZoneFind("chest_bronze", 1, 7),
            3 => new ZoneFind("card_common", 2, 9),
            4 => new ZoneFind("chest_silver", 1, 11),
            5 => new ZoneFind("card_rare", 1, 13),
            6 => new ZoneFind("chest_silver", 2, 15),
            7 => new ZoneFind("card_rare", 2, 17),
            8 => new ZoneFind("chest_gold", 1, 19),
            9 => new ZoneFind("card_epic", 1, 21),
            10 => new ZoneFind("chest_gold", 2, 25),
            _ => default
        };

        /// <summary>Whether this wreck holds the zone's find: fixed by the run's seed so a retried command cannot reroll it.</summary>
        public static bool HoldsFind(int seed, int chapter, int node)
        {
            if (chapter < 1 || chapter > 10)
                return false;
            var rng = new SplitMix(unchecked((ulong)(uint)seed * 0xA24BAED4963EE407UL ^ (ulong)(uint)(node + 1) * 0x9FB21C651E98DF25UL ^ (ulong)chapter));
            return rng.Next(100) < ZoneFindPercent;
        }

        // --- Zone hazards ----------------------------------------------------------------------------------------------

        public const int CurrentsFromChapter = 2;
        public const int AmbushFromChapter = 4;
        public const int DarkFromChapter = 6;

        /// <summary>Hull a strong current costs on arrival, on top of the pressure.</summary>
        public const int CurrentHull = 3;

        /// <summary>An ambush hits harder (percent of the damage) and its hunter carries more (percent of the cargo).</summary>
        public const int AmbushDamagePercent = 125;
        public const int AmbushCargoPercent = 150;

        /// <summary>Hull a step to <paramref name="node"/> costs before any fight: pressure, overpressure and a current.</summary>
        public static int StepPressure(int chapter, SonarNode node, int rating) =>
            StepPressure(chapter, node.Row, rating) + (node.Hazard == SonarHazard.Current ? CurrentHull : 0);

        /// <summary>Extra hull lost per step at <paramref name="depth"/> by a hull rated to <paramref name="rating"/>.</summary>
        public static int Overpressure(int depth, int rating) =>
            depth <= rating ? 0 : (depth - rating + OverpressureMetres - 1) / OverpressureMetres;

        /// <summary>Hull a step down to <paramref name="row"/> costs before any fight: the chapter's pressure plus overpressure.</summary>
        public static int StepPressure(int chapter, int row, int rating) => PressureCost(chapter) + Overpressure(DepthAt(chapter, row), rating);

        /// <summary>The enemy strength of a row: the stage's recommended power, the boss's on the last row.</summary>
        public static long EnemyPower(ExpeditionCatalogData expedition, ExpeditionChapterData chapter, int row, bool elite)
        {
            var power = ExpeditionRules.RecommendedPower(expedition, chapter, Math.Max(1, Math.Min(row, expedition.stages)));
            return elite ? power * 14 / 10 : power;
        }

        /// <summary>Expected hull damage of a fight before the ±10% roll (what the client shows as a warning).</summary>
        public static int ExpectedDamage(long player, long enemy, SonarNodeKind kind)
        {
            var ratio = Math.Max(0.05, player / (double)Math.Max(1, enemy));
            var damage = 22 * Math.Pow(ratio, -1.3);
            if (kind == SonarNodeKind.Elite)
                damage *= 1.4;
            if (kind == SonarNodeKind.Boss)
                damage *= 1.6;
            return (int)Math.Max(3, Math.Min(999, Math.Round(damage)));
        }

        public static int RolledDamage(long player, long enemy, SonarNodeKind kind, ref SplitMix rng)
        {
            var expected = ExpectedDamage(player, enemy, kind);
            var roll = 0.9 + rng.Next(21) / 100.0;
            return Math.Max(3, (int)Math.Round(expected * roll));
        }

        /// <summary>
        /// Splits a fight into 3–6 rounds for the playback: the hull loss per round (summing to the damage, cut off when
        /// the hull runs out) and the enemy's remaining share after each round (0 when beaten).
        /// </summary>
        public static List<(int hullLoss, int enemyLeftPercent)> Rounds(int damage, int hullBefore, ref SplitMix rng)
        {
            var count = 3 + rng.Next(4);
            var weights = new int[count];
            for (var w = 0; w < count; w++)
                weights[w] = 1 + rng.Next(4);
            var total = weights.Sum();
            var rounds = new List<(int, int)>();
            var dealt = 0;
            var hull = hullBefore;
            for (var i = 0; i < count; i++)
            {
                var loss = i == count - 1 ? damage - dealt : damage * weights[i] / total;
                dealt += loss;
                var sunk = loss >= hull;
                loss = Math.Min(loss, hull);
                hull -= loss;
                var left = i == count - 1 ? 0 : 100 - 100 * (i + 1) / count;
                if (sunk)
                {
                    rounds.Add((loss, Math.Max(5, left + 10)));
                    break;
                }

                rounds.Add((loss, left));
            }

            return rounds;
        }

        /// <summary>Cargo found at a contact, in income hours of the rewarded-dive budget (docs/43 Rewards).</summary>
        public static double CargoHours(SonarNodeKind kind, bool bold) => kind switch
        {
            SonarNodeKind.Battle => 0.12,
            SonarNodeKind.Elite => 0.25,
            SonarNodeKind.Wreck => bold ? 0.4 : 0.2,
            SonarNodeKind.Encounter => bold ? 0.1 : 0.05,
            _ => 0
        };

        /// <summary>The descent pays fixed titanium once (new players have almost no income to scale by).</summary>
        public static long DescentTitanium(SonarNodeKind kind, bool bold) => kind switch
        {
            SonarNodeKind.Wreck => bold ? 240 : 120,
            SonarNodeKind.Encounter => bold ? 80 : 40,
            _ => 0
        };

        public static DiveRejectReason CanStart(ExpeditionCatalogData expedition, int chapter, int cleared, int reactorLevel, long oxygen)
        {
            if (chapter == 0)
                return DiveRejectReason.None;
            var data = ExpeditionRules.Chapter(expedition, chapter);
            if (data == null)
                return DiveRejectReason.UnknownStage;
            if (reactorLevel < data.reactor)
                return DiveRejectReason.ReactorLevelTooLow;
            if (ExpeditionRules.Index(expedition, chapter, 1) > cleared)
                return DiveRejectReason.Locked;
            if (oxygen < data.oxygen)
                return DiveRejectReason.NotEnoughOxygen;
            return DiveRejectReason.None;
        }

        /// <summary>A step's private dice: the run's seed, the contact and what is being rolled.</summary>
        public static SplitMix StepRng(int seed, int nodeId, int salt) =>
            new(unchecked((ulong)(uint)seed * 0xD6E8FEB86659FD93UL + (ulong)nodeId * 0x9E3779B97F4A7C15UL + (ulong)salt * 0x94D049BB133111EBUL));
    }

    /// <summary>SplitMix64: tiny, fast and identical on .NET and Unity's Mono (System.Random's seeded output is not promised).</summary>
    public struct SplitMix
    {
        private ulong _state;

        public SplitMix(ulong seed) => _state = seed;

        public ulong NextULong()
        {
            unchecked
            {
                var z = _state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>0 ≤ value &lt; max.</summary>
        public int Next(int max) => max <= 1 ? 0 : (int)(NextULong() % (ulong)max);
    }

    /// <summary>The dive submarine built at the Submarine Dock (docs/07).</summary>
    public readonly struct SubmarineStats
    {
        public SubmarineStats(int hullMax, int pings, int cargoPercent, int depthRating)
        {
            HullMax = hullMax;
            Pings = pings;
            CargoPercent = cargoPercent;
            DepthRating = depthRating;
        }

        public int HullMax { get; }
        public int Pings { get; }

        /// <summary>Cargo hold as a share of the base haul: 100 with no Dock.</summary>
        public int CargoPercent { get; }

        public int DepthRating { get; }
    }

    /// <summary>A depth zone's wreck find (docs/07).</summary>
    public readonly struct ZoneFind
    {
        public ZoneFind(string itemId, int count, int hadalite)
        {
            ItemId = itemId;
            Count = count;
            Hadalite = hadalite;
        }

        public string ItemId { get; }
        public int Count { get; }
        public int Hadalite { get; }
        public bool Exists => !string.IsNullOrEmpty(ItemId);
    }

    /// <summary>The submarine's specialisation chosen at the Dock (docs/07).</summary>
    public enum SubmarineRefit
    {
        None = 0,
        /// <summary>More sonar pings.</summary>
        Scout = 1,
        /// <summary>A bigger cargo hold.</summary>
        Hauler = 2,
        /// <summary>A deeper depth rating.</summary>
        Bathyscaphe = 3
    }

    /// <summary>Zone hazards on a sonar contact (docs/07).</summary>
    public enum SonarHazard
    {
        None = 0,
        Current = 1,
        Ambush = 2
    }
}
