using HADAL.Shared.Catalog;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Protocol;
using HADAL.Shared.Simulation;

namespace Hadal.Game
{
    /// <summary>
    /// The sonar dive (docs/43): a run down one chapter's chart, contact by contact. The server rolls every step from the
    /// run's seed; the client draws the same chart from the seed and plays back what the server decided.
    /// </summary>
    public sealed partial class PlayerSession
    {
        private void Dive(DiveCommand command, DateTimeOffset now)
        {
            RollDailyIfNeeded(now);
            var run = _state.Dive;
            DiveEventDto? step = null;
            List<ResolvedReward>? paid = null;
            var firstClear = false;
            string? reject = null;

            switch (command.Action)
            {
                case DiveActions.View:
                    break;

                case DiveActions.Start:
                    if (run is { Active: true })
                    {
                        reject = "DiveUnderWay";
                        break;
                    }

                    reject = StartDive(command.Chapter, now);
                    break;

                case DiveActions.Move:
                    if (run is not { Active: true })
                        reject = "NoDive";
                    else if (run.Pending)
                        reject = "ChoiceFirst";
                    else
                        reject = MoveDive(run, command.Node, now, out step, out paid, out firstClear);
                    break;

                case DiveActions.Ping:
                    if (run is not { Active: true })
                        reject = "NoDive";
                    else
                        reject = PingDive(run, command.Node, out step);
                    break;

                case DiveActions.Choose:
                    if (run is not { Active: true })
                        reject = "NoDive";
                    else if (!run.Pending)
                        reject = "NoChoice";
                    else
                        reject = ChooseDive(run, command.Choice, now, out step, out paid);
                    break;

                case DiveActions.Refit:
                    reject = Refit(command.Node, now);
                    break;

                case DiveActions.Surface:
                    if (run is not { Active: true })
                        reject = "NoDive";
                    else
                    {
                        paid = EndDive(run, DiveEnds.Surfaced, now);
                        step = new DiveEventDto { Node = run.Node, HullBefore = run.Hull, HullAfter = run.Hull, Outcome = DiveEnds.Surfaced };
                    }

                    break;

                default:
                    reject = "MalformedCommand";
                    break;
            }

            if (reject != null)
            {
                Reject(command.CommandId, command.ClientSequence, reject, now);
                return;
            }

            if (command.Action is not (DiveActions.View or DiveActions.Refit) && _state.Dive != null)
                _state.Dive.Step++;
            _state.IsDirty = true;
            var changes = new List<EntityChangeDto>
            {
                new()
                {
                    EntityId = EntityIds.DiveRun,
                    Kind = EntityChangeKind.Update,
                    Payload = _serializer.Serialize(DiveRunDto(step, paid, firstClear))
                },
                Accepted(command.CommandId, command.ClientSequence)
            };
            if (command.Action != DiveActions.View)
            {
                changes.Add(ExpeditionChange());
                changes.Add(WalletChange());
            }

            if (paid is { Count: > 0 })
            {
                changes.Add(HeroesChange(now));
                changes.Add(InventoryChange());
            }

            SendDelta(now, changes);
        }

        /// <summary>
        /// Chooses the submarine's refit at the Dock (docs/07): from Dock Lv.10, not during a dive; the first choice is free
        /// and a change costs Hadalite.
        /// </summary>
        private string? Refit(int value, DateTimeOffset now)
        {
            if (!DiveRules.IsRefit(value))
                return "MalformedCommand";
            if (_state.Dive is { Active: true })
                return "DiveUnderWay";
            if (HighestLevel(DiveRules.DockId) < DiveRules.RefitFromLevel)
                return "DockTooLow";
            var refit = (SubmarineRefit)value;
            if (refit == _state.SubmarineRefit)
                return "AlreadyRefitted";
            if (_state.SubmarineRefit != SubmarineRefit.None)
            {
                var hadalite = _state.Wallet.TryGetValue(ResourceType.Hadalite, out var h) ? h : 0;
                if (hadalite < DiveRules.RefitChangeHadalite)
                    return "NotEnoughResources";
                var before = WalletSnapshot();
                _state.Wallet[ResourceType.Hadalite] = hadalite - DiveRules.RefitChangeHadalite;
                LogWalletDelta("refit", before, now);
                _walletDirty = true;
            }

            _state.SubmarineRefit = refit;
            return null;
        }

        private string? StartDive(int chapterNumber, DateTimeOffset now)
        {
            var expedition = _catalog.Expedition;
            var oxygen = _state.Wallet.TryGetValue(ResourceType.Oxygen, out var o2) ? o2 : 0;
            var verdict = DiveRules.CanStart(expedition, chapterNumber, _state.ExpeditionCleared, ReactorLevel(), oxygen);
            if (verdict != DiveRejectReason.None)
                return verdict.ToString();

            var rewarded = false;
            if (chapterNumber == 0)
                rewarded = !_state.DescentRewarded;
            else
            {
                var chapter = ExpeditionRules.Chapter(expedition, chapterNumber)!;
                var before = WalletSnapshot();
                _state.Wallet[ResourceType.Oxygen] = oxygen - chapter.oxygen;
                LogWalletDelta("dive", before, now);
                _walletDirty = true;

                var used = _state.DailyCounters.TryGetValue(DailyRewardedDives, out var u) ? u : 0;
                if (used < expedition.dailyRewarded)
                {
                    _state.DailyCounters[DailyRewardedDives] = used + 1;
                    rewarded = true;
                }
            }

            var seed = Random.Shared.Next(1, int.MaxValue);
            // The submarine is the one at the Dock when the run starts; an upgrade mid-dive helps the next run.
            var sub = DiveRules.Submarine(HighestLevel(DiveRules.DockId), _state.SubmarineRefit);
            var run = new DiveRun
            {
                Active = true, Chapter = chapterNumber, Seed = seed, Node = SonarChart.StartId, Hull = sub.HullMax, HullMax = sub.HullMax,
                Pings = sub.Pings, DepthRating = sub.DepthRating, CargoPercent = sub.CargoPercent, Rewarded = rewarded
            };
            _state.Dive = run;
            Record("dive");
            return null;
        }

        private SonarChart Chart(DiveRun run) => SonarChart.Generate(run.Chapter, run.Seed, _catalog.Expedition.stages);

        private string? MoveDive(DiveRun run, int target, DateTimeOffset now, out DiveEventDto? step, out List<ResolvedReward>? paid, out bool firstClear)
        {
            step = null;
            paid = null;
            firstClear = false;
            var chart = Chart(run);
            var from = chart.Node(run.Node);
            var to = chart.Node(target);
            if (from == null || to == null || !from.Next.Contains(target))
                return "NotLinked";

            var expedition = _catalog.Expedition;
            var chapter = ExpeditionRules.Chapter(expedition, run.Chapter);
            var pressure = DiveRules.StepPressure(run.Chapter, to, run.DepthRating);
            var hullBefore = run.Hull;
            run.Node = target;
            run.Revealed.Add(target);
            run.Hull = Math.Max(0, run.Hull - pressure);
            step = new DiveEventDto { Kind = (int)to.Kind, Node = target, HullBefore = hullBefore, Pressure = pressure, Species = to.Species };


            // Reaching a row counts its stage as cleared (the boss row only on a win), even when the hull gives out there.
            if (run.Chapter > 0 && to.Kind != SonarNodeKind.Boss)
                _state.ExpeditionCleared = Math.Max(_state.ExpeditionCleared, ExpeditionRules.Index(expedition, run.Chapter, to.Row) + 1);

            // Crushed by pressure on arrival: a hull rated too shallow gives out before the contact can be fought or used.
            if (run.Hull <= 0)
            {
                step.HullAfter = 0;
                step.Outcome = DiveOutcomes.Sunk;
                run.Pending = false;
                paid = EndDive(run, DiveEnds.Sunk, now);
                return null;
            }

            switch (to.Kind)
            {
                case SonarNodeKind.Battle:
                case SonarNodeKind.Elite:
                case SonarNodeKind.Boss:
                {
                    var power = ComputePower();
                    var enemy = DiveRules.EnemyPower(expedition, chapter!, to.Row, to.Kind == SonarNodeKind.Elite);
                    if (to.Kind == SonarNodeKind.Boss)
                        enemy = chapter!.powerBoss;
                    var rng = DiveRules.StepRng(run.Seed, target, 1);
                    var damage = DiveRules.RolledDamage(power, enemy, to.Kind, ref rng);
                    if (to.Hazard == SonarHazard.Ambush)
                        damage = damage * DiveRules.AmbushDamagePercent / 100;
                    var rounds = DiveRules.Rounds(damage, run.Hull, ref rng);
                    run.Hull = Math.Max(0, run.Hull - rounds.Sum(r => r.hullLoss));
                    step.EnemyPower = enemy;
                    step.Rounds = rounds.Select(r => new DiveRoundDto { HullLoss = r.hullLoss, EnemyLeft = r.enemyLeftPercent }).ToArray();
                    if (run.Hull <= 0)
                    {
                        step.Outcome = DiveOutcomes.Sunk;
                        break;
                    }

                    step.Outcome = DiveOutcomes.Won;
                    Record("monster");
                    if (to.Kind == SonarNodeKind.Boss)
                    {
                        var bossIndex = ExpeditionRules.Index(expedition, run.Chapter, expedition.stages);
                        firstClear = _state.ExpeditionCleared <= bossIndex;
                        _state.ExpeditionCleared = Math.Max(_state.ExpeditionCleared, bossIndex + 1);
                        step.HullAfter = run.Hull;
                        paid = EndDive(run, DiveEnds.Boss, now, firstClear ? BossRewards(chapter!).ToList() : null);
                        return null;
                    }

                    step.Found = AddCargo(run, to.Kind, bold: false, to.Hazard == SonarHazard.Ambush ? DiveRules.AmbushCargoPercent : 100);
                    break;
                }

                case SonarNodeKind.Vent:
                    run.Hull = Math.Min(run.HullMax, run.Hull + DiveRules.VentRepair);
                    step.Outcome = DiveOutcomes.Repaired;
                    break;

                case SonarNodeKind.Encounter:
                case SonarNodeKind.Wreck:
                    run.Pending = true;
                    step.Outcome = DiveOutcomes.Waiting;
                    break;
            }

            step.HullAfter = run.Hull;
            if (run.Hull <= 0)
            {
                step.Outcome = DiveOutcomes.Sunk;
                run.Pending = false;
                paid = EndDive(run, DiveEnds.Sunk, now);
            }

            return null;
        }

        private string? PingDive(DiveRun run, int target, out DiveEventDto? step)
        {
            step = null;
            var chart = Chart(run);
            var node = chart.Node(target);
            if (node == null || node.Row <= SonarChart.RowOf(run.Node))
                return "NotAhead";
            if (run.Pings <= 0)
                return "NoPings";
            if (!run.Revealed.Add(target))
                return "AlreadyKnown";
            run.Pings--;
            step = new DiveEventDto { Node = target, HullBefore = run.Hull, HullAfter = run.Hull, Kind = (int)node.Kind, Outcome = DiveOutcomes.Pinged };
            return null;
        }

        private string? ChooseDive(DiveRun run, string choice, DateTimeOffset now, out DiveEventDto? step, out List<ResolvedReward>? paid)
        {
            step = null;
            paid = null;
            var node = Chart(run).Node(run.Node);
            if (node == null)
                return "NoChoice";
            var valid = node.Kind == SonarNodeKind.Encounter
                ? choice is DiveChoices.Scan or DiveChoices.Observe or DiveChoices.Avoid
                : choice is DiveChoices.Quick or DiveChoices.Deep;
            if (!valid)
                return "BadChoice";

            var hullBefore = run.Hull;
            step = new DiveEventDto { Kind = (int)node.Kind, Node = node.Id, HullBefore = hullBefore, Species = node.Species, Outcome = choice };
            run.Pending = false;
            switch (choice)
            {
                case DiveChoices.Scan:
                    step.Found = AddCargo(run, node.Kind, bold: false);
                    break;
                case DiveChoices.Observe:
                {
                    var rng = DiveRules.StepRng(run.Seed, node.Id, 2);
                    if (rng.Next(100) < DiveRules.ObserveStartlePercent)
                    {
                        run.Hull = Math.Max(0, run.Hull - DiveRules.ObserveStartleHull);
                        step.Outcome = DiveOutcomes.Startled;
                    }
                    else
                        step.Found = AddCargo(run, node.Kind, bold: true);

                    break;
                }
                case DiveChoices.Quick:
                    step.Found = AddCargo(run, node.Kind, bold: false);
                    break;
                case DiveChoices.Deep:
                    run.Hull = Math.Max(0, run.Hull - DiveRules.DeepSalvageHull);
                    step.Found = AddCargo(run, node.Kind, bold: true);
                    // Deep in a wreck: the zone's own find, if this wreck holds it (docs/07).
                    if (run.Rewarded && node.Kind == SonarNodeKind.Wreck && DiveRules.HoldsFind(run.Seed, run.Chapter, node.Id))
                        step.Found = step.Found.Concat(AddFind(run)).ToArray();
                    break;
            }

            step.HullAfter = run.Hull;
            if (run.Hull <= 0)
            {
                step.Outcome = DiveOutcomes.Sunk;
                paid = EndDive(run, DiveEnds.Sunk, now);
                return null;
            }

            // The descent ends at its last contact, the Hadal Threshold beacon.
            var chart = Chart(run);
            if (run.Chapter == 0 && node.Row == chart.Depth)
                paid = EndDive(run, DiveEnds.Arrived, now);
            return null;
        }

        /// <summary>Puts the zone's find aboard: the item with the finds, the Hadalite with the cargo.</summary>
        private static RewardEntryDto[] AddFind(DiveRun run)
        {
            var find = DiveRules.FindOf(run.Chapter);
            if (!find.Exists)
                return Array.Empty<RewardEntryDto>();
            run.Finds[find.ItemId] = (run.Finds.TryGetValue(find.ItemId, out var had) ? had : 0) + find.Count;
            run.Cargo[ResourceType.Hadalite] = (run.Cargo.TryGetValue(ResourceType.Hadalite, out var h) ? h : 0) + find.Hadalite;
            return new[]
            {
                new RewardEntryDto { Type = "item", Id = find.ItemId, Amount = find.Count },
                new RewardEntryDto { Type = "resource", Id = ResourceType.Hadalite.ToString(), Amount = find.Hadalite }
            };
        }

        /// <summary>Adds what a contact yields to the cargo (nothing on a run without rewards) and returns it for the event.</summary>
        private RewardEntryDto[] AddCargo(DiveRun run, SonarNodeKind kind, bool bold, int percent = 100)
        {
            if (!run.Rewarded)
                return Array.Empty<RewardEntryDto>();

            var found = new Dictionary<ResourceType, long>();
            if (run.Chapter == 0)
            {
                var titanium = DiveRules.DescentTitanium(kind, bold);
                if (titanium > 0)
                    found[ResourceType.Titanium] = titanium;
            }
            else
            {
                var hours = DiveRules.CargoHours(kind, bold) * ExpeditionRules.RewardIncomeHours(_catalog.Expedition, ReactorLevel()) * 1.3;
                var titanium = (long)Math.Round(_catalog.IncomeHour(ReactorLevel()) * hours);
                if (titanium > 0)
                {
                    found[ResourceType.Titanium] = titanium;
                    var biomass = (long)Math.Round(titanium * _catalog.Data.incomeBiomassRatio);
                    if (biomass > 0)
                        found[ResourceType.Biomass] = biomass;
                    var chapter = ExpeditionRules.Chapter(_catalog.Expedition, run.Chapter);
                    if (chapter is { diveAlloy: > 0 } && kind is SonarNodeKind.Elite or SonarNodeKind.Wreck)
                        found[ResourceType.Alloy] = Math.Max(1, chapter.diveAlloy / 3);
                }
            }

            // A bigger hold (Submarine Dock) carries more of what is found.
            foreach (var key in found.Keys.ToList())
                found[key] = Math.Max(1, found[key] * run.CargoPercent / 100 * percent / 100);
            foreach (var pair in found)
                run.Cargo[pair.Key] = (run.Cargo.TryGetValue(pair.Key, out var had) ? had : 0) + pair.Value;
            return found.Select(p => new RewardEntryDto { Type = "resource", Id = p.Key.ToString(), Amount = p.Value }).ToArray();
        }

        /// <summary>
        /// Ends the run and pays: the whole cargo, or half after an emergency ascent (with the oxygen refund when it sank
        /// in the first rows), plus any extra rewards (the boss's first clear). Resources land in the bag as capsules.
        /// </summary>
        private List<ResolvedReward> EndDive(DiveRun run, string reason, DateTimeOffset now, List<ResolvedReward>? extra = null)
        {
            run.Active = false;
            run.Pending = false;
            run.EndReason = reason;
            var share = reason == DiveEnds.Sunk ? 0.5 : 1.0;
            var rewards = run.Cargo
                .Select(p => new ResolvedReward("resource", p.Key.ToString(), (long)Math.Floor(p.Value * share)))
                .ToList();
            if (extra != null)
                rewards.AddRange(extra);
            // Zone finds come home only with the hull: a sunk run loses them.
            if (reason != DiveEnds.Sunk)
                rewards.AddRange(run.Finds.Select(p => new ResolvedReward("item", p.Key, p.Value)));

            if (reason == DiveEnds.Sunk && run.Chapter > 0 && SonarChart.RowOf(run.Node) < DiveRules.RefundBeforeRow)
            {
                var chapter = ExpeditionRules.Chapter(_catalog.Expedition, run.Chapter);
                if (chapter != null)
                {
                    var before = WalletSnapshot();
                    _state.Wallet[ResourceType.Oxygen] = (_state.Wallet.TryGetValue(ResourceType.Oxygen, out var o2) ? o2 : 0)
                                                         + ExpeditionRules.Refund(_catalog.Expedition, chapter);
                    LogWalletDelta("dive", before, now);
                    _walletDirty = true;
                }
            }

            if (run.Chapter == 0 && run.Rewarded && reason != DiveEnds.Sunk)
                _state.DescentRewarded = true;
            if (run.Chapter > 0 && reason != DiveEnds.Sunk)
                Score(EventActions.Dive, 1);

            rewards = rewards.Where(r => r.Amount > 0).Select(r => r.Type == "resource" && GameCatalog.TryParseResource(r.Id, out var res) && Capsules.Holds(res)
                ? new ResolvedReward("item", Capsules.Id(res, r.Amount), 1)
                : r).ToList();
            foreach (var r in rewards)
                Grant(r, now);
            return rewards;
        }

        private DiveRunDto DiveRunDto(DiveEventDto? step = null, List<ResolvedReward>? paid = null, bool firstClear = false)
        {
            var run = _state.Dive;
            var dock = HighestLevel(DiveRules.DockId);
            if (run == null)
            {
                var sub = DiveRules.Submarine(dock, _state.SubmarineRefit);
                return new DiveRunDto
                {
                    HullMax = sub.HullMax, Pings = sub.Pings, DepthRating = sub.DepthRating, CargoPercent = sub.CargoPercent, DockLevel = dock,
                    Refit = (int)_state.SubmarineRefit,
                    Power = ComputePower()
                };
            }

            return new DiveRunDto
            {
                Active = run.Active,
                Chapter = run.Chapter,
                Seed = run.Seed,
                Node = run.Node,
                Hull = run.Hull,
                HullMax = run.HullMax,
                DepthRating = run.DepthRating == int.MaxValue ? 0 : run.DepthRating,
                CargoPercent = run.CargoPercent,
                DockLevel = dock,
                Refit = (int)_state.SubmarineRefit,
                Pings = run.Pings,
                Revealed = run.Revealed.OrderBy(i => i).ToArray(),
                Pending = run.Pending,
                Cargo = run.Cargo.Select(p => new RewardEntryDto { Type = "resource", Id = p.Key.ToString(), Amount = p.Value }).ToArray(),
                Finds = run.Finds.Select(p => new RewardEntryDto { Type = "item", Id = p.Key, Amount = p.Value }).ToArray(),
                Rewarded = run.Rewarded,
                EndReason = run.EndReason,
                Paid = (paid ?? new List<ResolvedReward>()).Select(r => new RewardEntryDto { Type = r.Type, Id = r.Id, Amount = r.Amount }).ToArray(),
                Event = step,
                Power = ComputePower(),
                FirstClear = firstClear,
                Step = run.Step
            };
        }
    }
}
