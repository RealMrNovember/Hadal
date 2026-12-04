using System;
using System.Linq;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Simulation;
using UnityEngine;

namespace Hadal.UI
{
    /// <summary>
    /// The Depth Map campaign (docs/rehber 08 §5) as a Last Asylum page: power, oxygen and today's rewarded dives in the
    /// bar, the chapters as rows that open onto their ten stages, and the dive result with its reward tiles.
    /// </summary>
    public sealed partial class SocialView
    {
        private int _chapter;
        private DiveReportDto _dive;

        public void OpenExpedition()
        {
            _chapter = 0; // the current chapter
            Open(Page.Expedition);
        }

        private string ExpeditionKey() =>
            $"{View.IncomeVersion}|{View.DiveVersion}|{ReactorLevel()}|{(Wallet().TryGetValue(ResourceType.Oxygen, out var o2) ? o2 / 50 : 0)}";

        /// <summary>
        /// The Depth Map (docs/43): a run under way on top, then the descent, then the chapters. Each open chapter dives as
        /// a sonar route of ten rows; the deepest row reached so far shows as the chapter's progress.
        /// </summary>
        private void RenderExpedition()
        {
            BeginPage();
            var expedition = _catalog.Expedition;
            var state = View.Expedition ?? new ExpeditionStateDto { DailyRewarded = expedition.dailyRewarded };
            var reactor = ReactorLevel();
            var oxygen = Wallet().TryGetValue(ResourceType.Oxygen, out var o2) ? o2 : 0;
            var run = View.DiveRun;

            _title.text = Loc.T("exp.title");
            BarChips(new[]
            {
                ("power", (Func<string>)(() => CostChips.Compact(state.Power))),
                (Hud.HudIcons.Resource(ResourceType.Oxygen), WalletChip(ResourceType.Oxygen)),
                ("event_gift", (Func<string>)(() => $"{Math.Max(0, state.DailyRewarded - state.RewardedToday)}/{state.DailyRewarded}"))
            });

            if (run is { Active: true })
            {
                var resume = UiFrames.Plate(_list, UiFrames.Highlight).Row(150);
                var where = run.Chapter <= 0 ? Loc.T("dive.descent") : Loc.F("exp.chapter", run.Chapter, ChapterTitle(run.Chapter));
                UiKit.Label("Name", resume.transform, Loc.T("dive.resume.title"), UiKit.TypeScale.Body + 2, UiFrames.Ink, TextAnchor.MiddleLeft, FontStyle.Bold)
                    .rectTransform.Place(0.04f, 0.5f, 0.7f, 0.94f);
                UiKit.Label("Status", resume.transform, $"{where} · {Loc.F("dive.hull", run.Hull, Math.Max(1, run.HullMax))}", UiKit.TypeScale.Caption + 2,
                    UiFrames.InkSoft, TextAnchor.MiddleLeft).rectTransform.Place(0.04f, 0.08f, 0.7f, 0.5f);
                var go = UiKit.Button("Resume", resume.transform, Loc.T("dive.resume"), () => SonarDiveView.Show(_stateSync, _commands, run.Chapter),
                    UiKit.Gold, UiKit.TypeScale.Body);
                ((RectTransform)go.transform).Place(0.72f, 0.16f, 0.97f, 0.84f);
            }

            // The descent: free, once rewarded, open from the first day.
            {
                var row = UiFrames.Plate(_list, UiFrames.Card).Row(150);
                UiKit.Label("Name", row.transform, Loc.T("dive.descent"), UiKit.TypeScale.Body + 2, UiFrames.Ink, TextAnchor.MiddleLeft, FontStyle.Bold)
                    .rectTransform.Place(0.04f, 0.5f, 0.7f, 0.94f);
                UiKit.Label("Status", row.transform, Loc.T("dive.descent.hint"), UiKit.TypeScale.Caption + 2, UiFrames.InkSoft, TextAnchor.MiddleLeft)
                    .rectTransform.Place(0.04f, 0.08f, 0.7f, 0.5f);
                var dive = UiKit.Button("Dive", row.transform, Loc.T("exp.dive"), () => SonarDiveView.Show(_stateSync, _commands, 0),
                    run is { Active: true } ? UiKit.Panel : UiKit.Primary, UiKit.TypeScale.Body);
                dive.interactable = run is not { Active: true };
                ((RectTransform)dive.transform).Place(0.72f, 0.16f, 0.97f, 0.84f);
            }

            foreach (var chapter in expedition.chapters)
            {
                var done = Mathf.Clamp(state.Cleared - (chapter.chapter - 1) * expedition.stages, 0, expedition.stages);
                var reason = DiveRules.CanStart(expedition, chapter.chapter, state.Cleared, reactor, oxygen);
                var unlocked = reactor >= chapter.reactor && reason != DiveRejectReason.Locked;
                var row = UiFrames.Plate(_list, UiFrames.Card).Row(150);
                UiKit.Label("Name", row.transform, Loc.F("exp.chapter", chapter.chapter, ChapterTitle(chapter.chapter)), UiKit.TypeScale.Body + 2,
                    unlocked ? UiFrames.Ink : UiFrames.InkSoft, TextAnchor.MiddleLeft, FontStyle.Bold).rectTransform.Place(0.04f, 0.5f, 0.7f, 0.94f);
                var strong = state.Power >= chapter.powerBoss;
                var status = reactor < chapter.reactor ? Loc.F("exp.locked.reactor", chapter.reactor)
                    : !unlocked ? Loc.T("exp.locked")
                    : $"<color=#{ColorUtility.ToHtmlStringRGB(strong ? UiFrames.InkGood : UiFrames.InkSoft)}>{Loc.F("dive.boss.power", chapter.powerBoss.ToString("N0"))}</color>  " +
                      Loc.F("exp.oxygen", chapter.oxygen.ToString("N0"));
                UiKit.Label("Status", row.transform, status, UiKit.TypeScale.Caption + 2, !unlocked ? UiFrames.InkBad : UiFrames.InkSoft,
                    TextAnchor.MiddleLeft).rectTransform.Place(0.04f, 0.3f, 0.7f, 0.52f);
                if (unlocked)
                    UiFrames.Progress(row.transform, done, expedition.stages, done == expedition.stages ? "gold" : "green").Place(0.04f, 0.08f, 0.68f, 0.26f);

                var number = chapter.chapter;
                var can = unlocked && run is not { Active: true } && oxygen >= chapter.oxygen;
                var button = UiKit.Button("Dive", row.transform, !unlocked ? Loc.T("exp.locked") : done == expedition.stages ? Loc.T("exp.replay") : Loc.T("exp.dive"),
                    () => SonarDiveView.Show(_stateSync, _commands, number), can ? done == expedition.stages ? UiKit.Ok : UiKit.Primary : UiKit.Panel,
                    UiKit.TypeScale.Body);
                button.interactable = can;
                ((RectTransform)button.transform).Place(0.72f, 0.16f, 0.97f, 0.84f);
            }
        }

        private string ChapterTitle(int chapter)
        {
            var data = ExpeditionRules.Chapter(_catalog.Expedition, chapter);
            return data == null ? string.Empty : Loc.T("exp.ch." + data.id);
        }

        /// <summary>The dive's outcome: a Victory or Defeat banner, the numbers, a hint, the rewards as tiles, and Done.</summary>
        private void RenderDiveResult()
        {
            BeginPage();
            var dive = _dive ?? new DiveReportDto();
            var chapter = ExpeditionRules.Chapter(_catalog.Expedition, dive.Chapter);
            _title.text = dive.Won ? Loc.T("exp.won") : Loc.T("exp.lost");

            var banner = UiKit.Box("Result", _list, dive.Won ? new Color(0.13f, 0.42f, 0.24f, 1f) : new Color(0.5f, 0.14f, 0.13f, 1f)).Row(220);
            banner.sprite = UiKit.Rounded;
            banner.raycastTarget = false;
            ArtText(banner.transform, dive.Won ? Loc.T("exp.won") : Loc.T("exp.lost"), UiKit.TypeScale.Display, dive.Won ? UiKit.Gold : Color.white,
                0.04f, 0.45f, 0.96f, 0.95f);
            if (chapter != null)
                ArtText(banner.transform, $"{Loc.F("exp.chapter", dive.Chapter, Loc.T("exp.ch." + chapter.id))} · " +
                                          (ExpeditionRules.IsBoss(_catalog.Expedition, dive.Stage) ? Loc.T("exp.boss") : Loc.F("exp.stage", dive.Stage)),
                    UiKit.TypeScale.Body, Color.white, 0.04f, 0.08f, 0.96f, 0.45f, TextAnchor.MiddleCenter, FontStyle.Normal);

            NoteRow(Loc.F("exp.result", dive.Power.ToString("N0"), dive.Recommended.ToString("N0"), dive.OxygenSpent.ToString("N0")), 120);
            if (dive.FirstClear)
                SectionRow(Loc.T("exp.first"));
            if (dive.Won && !dive.Rewarded)
                NoteRow(Loc.T("exp.norewards"), 130);
            if (!dive.Won)
                NoteRow(Loc.T("exp.lost.hint"), 150);

            var rewards = (dive.Rewards ?? Array.Empty<RewardEntryDto>())
                .GroupBy(r => (r.Type, r.Id))
                .Select(g => (g.Key.Type, g.Key.Id, Amount: g.Sum(r => r.Amount)))
                .ToArray();
            if (rewards.Length > 0)
                RewardGrid(_list, rewards);

            BottomButton(Loc.T("hero.pod.done"), UiKit.Primary, () =>
            {
                _title.color = Color.white;
                Open(Page.Expedition);
            });
        }
    }
}
