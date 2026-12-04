# 43 — Sonar Dive (the Depth Map made playable)

**Status:** in development (2026-12-04). Replaces the one-button stage dive of docs/rehber 08 §5 with a
route the player chooses. Chapters, oxygen cost, daily rewarded dives, boss rewards and the
`ExpeditionCleared` progress counter stay as they are.

## Why

Before this, a dive was a list row and a power comparison: no decision, no risk, nothing to look at.
HADAL's identity is going down into the dark. The dive is now a short run (2–4 minutes on a phone)
where every step is a choice made on a sonar screen.

## The run

A **dive** is one descent through one chapter. It starts at the top of the chapter's depth band and
ends at the chapter boss, or earlier if the player surfaces or the hull gives out.

- **Chart.** The chapter is drawn as a sonar chart of **10 rows**, row *n* being stage *n* of the
  chapter (row 10 is the boss). Rows 1–9 hold 2–3 contacts each; each contact links to the one, two
  or three contacts below it. The chart comes from the chapter and a seed, so server and client draw
  the same chart (`SonarChart.Generate`, shared code, own PRNG).
- **Moving.** From the current contact the player picks one linked contact in the next row and the
  submarine goes there. The contact resolves (see below), then the next choice.
- **Sight.** The kinds of the next row's contacts are always shown. Deeper contacts show only as
  echoes (small / medium / large) until pinged.
- **Sonar pings.** 3 per dive. A ping shows the kind of one deeper contact. Using them well is how a
  player avoids an elite with a weak submarine or finds the vent before the boss.
- **Hull.** 100 at the start. Battles, pressure and risky choices cost hull; vents repair it. At 0 the
  submarine makes an emergency ascent: the run ends and half of the cargo is lost.
- **Pressure.** Each step down costs `2 + chapter / 2` hull (rounded down): deeper chapters wear the
  hull faster, so long routes without a vent are a risk.
- **Cargo.** Resources found on the way are carried, not paid. They are paid when the run ends:
  in full on surfacing or after the boss, half after an emergency ascent.
- **Surface.** Allowed at any time between steps; keeps the full cargo but ends the run.

### Contacts

| Kind | What happens | Choices |
|---|---|---|
| Battle | The chapter's creatures. Resolved against the player's power; costs hull by strength ratio. | — |
| Elite | Boss guards: 1.4× strength, 2× cargo. | — |
| Encounter | A real species of the depth (docs/rehber 08 §5.6). Never a target. | Scan (safe, catalogue entry), Observe (better reward, 30% it startles: −10 hull), Avoid (nothing) |
| Wreck | Salvage. | Quick (safe cargo), Deep (2× cargo, −15 hull) |
| Vent | Hydrothermal vent: +30 hull (not above 100). | — |
| Boss | Row 10. Clears the chapter on a win. | — |

### Battles

Enemy strength is the chapter's recommended power for that row (`ExpeditionRules.RecommendedPower`),
the boss its boss power. With power ratio `r = player / enemy`:

- hull damage = `round(22 × r^-1.3 × (0.9…1.1))`, at least 3; elites ×1.4.
- the battle is lost only if the damage takes the hull to 0 (emergency ascent).
- the server sends 3–6 rounds (who hit whom, for how much) so the client can play the fight; the
  outcome is the server's.

A strong submarine sails through; a weak one can still reach the boss by picking vents and avoiding
elites, which is the decision the chart is for.

### Rewards

- **Cargo** is income hours (GS) like the old rewarded dive: a full run pays about
  `RewardIncomeHours × 1.3` of titanium (biomass by the catalog ratio, alloy in chapters 7+), split over
  battles (0.12 each), elites (0.25), wrecks (0.2 / 0.4) and encounters (0.05 / 0.1). Only the day's
  first `dailyRewarded` dives carry resource cargo; later dives still clear the chapter.
- **Progress:** reaching row *n* counts stage *n* as cleared (`ExpeditionCleared`); beating the boss
  clears the chapter and pays the boss's one-time rewards (unchanged).
- **Oxygen:** the chapter's oxygen is paid at the start. An emergency ascent before row 3 refunds 80%.

## Chapter 0 · Descent

From the very first minute, without reactor level or oxygen: 5 rows from the twilight zone down to
the Hadal Threshold (docs/rehber 08 §5.2), no battles, only encounters, wrecks and a vent. It teaches
route, ping, hull and cargo, and pays a small titanium cargo once. Replayable without reward.

## Server

- One command, `DiveCommand { Action, Chapter, Node, Choice }` with actions `start`, `move`, `ping`,
  `choose` (encounter/wreck choice), `surface`.
- One active run per player, saved in the player document (`DiveDoc`): chapter, seed, row, node,
  hull, pings, revealed nodes, pending choice, cargo, rewarded flag.
- After every action the server sends `DiveRunDto` (entity `EntityIds.DiveRun`): the run state and
  the last step's event (kind, hull change, battle rounds, cargo found, outcome).

## Client

A full-screen sonar screen: dark green-black scope, rows of glowing contacts linked by lines, the
submarine on its contact, hull and cargo at the top, ping counter, and a step card at the bottom
(battle playback, encounter and wreck choices, results). Opened from the Expedition button; the
chapter list stays as the entry.
