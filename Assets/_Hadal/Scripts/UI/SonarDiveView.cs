using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HADAL.Shared.Commands;
using HADAL.Shared.DTOs;
using HADAL.Shared.Enums;
using HADAL.Shared.Simulation;
using Hadal.Core.Catalog;
using Hadal.Core.Network;
using Hadal.Core.StateSync;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hadal.UI
{
    /// <summary>
    /// The sonar dive screen (docs/43): a dark scope with the chapter's contacts row by row, the submarine on its contact,
    /// hull, pings and cargo at the top, and a step card at the bottom. The server decides every step; this screen draws
    /// the chart from the run's seed, sends the player's choices and plays back what happened.
    /// </summary>
    public sealed class SonarDiveView : MonoBehaviour
    {
        private static SonarDiveView _instance;

        private static readonly Color Scope = new(0.01f, 0.05f, 0.055f, 1f);
        private static readonly Color Grid = new(0.2f, 0.85f, 0.65f, 0.08f);
        private static readonly Color Phosphor = new(0.35f, 1f, 0.75f, 1f);
        private static readonly Color Dim = new(0.35f, 1f, 0.75f, 0.35f);
        private static readonly Vector2 SubOffset = new(0, 64);
        private static readonly Color CardColor = new(0.02f, 0.09f, 0.1f, 0.97f);

        private IStateSyncService _stateSync;
        private ICommandDispatcher _commands;
        private ulong _sequence;
        private Canvas _canvas;

        private RectTransform _root;
        private RectTransform _chartArea;
        private RectTransform _lines;
        private RectTransform _nodeLayer;
        private RectTransform _card;
        private TMP_Text _title;
        private TMP_Text _hullText;
        private Image _hullFill;
        private TMP_Text _pingText;
        private TMP_Text _cargoText;
        private TMP_Text _depthText;
        private RectTransform _sub;

        private SonarChart _chart;
        private (int chapter, int seed) _chartKey = (-1, -1);
        private readonly Dictionary<int, RectTransform> _nodeRects = new();
        private readonly Dictionary<int, Image> _nodeImages = new();
        private readonly List<Image> _pulses = new();

        private int _renderedVersion = -1;
        private int _shownStep = -1;
        private int _pendingChapter = -1;
        private float _busyUntil;
        private Coroutine _playback;
        private Vector2 _subFrom;
        private Vector2 _subTo;
        private float _subT = 1f;

        private ClientStateView View => _stateSync.View;
        private static HADAL.Shared.Catalog.GameCatalog Catalog => ClientCatalog.Catalog;

        public static bool IsOpen => _instance != null && _instance._root != null && _instance._root.gameObject.activeSelf;

        /// <summary>Opens the dive screen: resumes the run under way, or starts one in <paramref name="chapter"/> (0 = the descent).</summary>
        public static void Show(IStateSyncService stateSync, ICommandDispatcher commands, int chapter)
        {
            if (_instance == null)
            {
                var go = new GameObject("SonarDive");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<SonarDiveView>();
                _instance._stateSync = stateSync;
                _instance._commands = commands;
                _instance._canvas = UiKit.Canvas("SonarDive", 46);
                _instance._canvas.transform.SetParent(go.transform, false);
                _instance.Build();
            }

            _instance.Open(chapter);
        }

        private void Open(int chapter)
        {
            _root.gameObject.SetActive(true);
            _pendingChapter = chapter;
            _shownStep = -1;
            _renderedVersion = View.DiveVersion;
            ClearCard();
            CardText(Loc.T("dive.connecting"), UiKit.Muted);
            Send(DiveActions.View);
        }

        private void Close()
        {
            if (_playback != null)
                StopCoroutine(_playback);
            _playback = null;
            _root.gameObject.SetActive(false);
        }

        private void Send(string action, int chapter = 0, int node = 0, string choice = "")
        {
            _busyUntil = Time.unscaledTime + 4f;
            _commands.Dispatch(new DiveCommand
            {
                CommandId = Guid.NewGuid().ToString("N"), ClientSequence = ++_sequence, Action = action, Chapter = chapter, Node = node, Choice = choice
            });
        }

        private bool Busy => Time.unscaledTime < _busyUntil || _playback != null;

        // --- Layout -------------------------------------------------------------------------------------------------

        private void Build()
        {
            _root = UiKit.Rect("Root", _canvas.transform).Place(0, 0, 1, 1);
            var bg = _root.gameObject.AddComponent<Image>();
            bg.color = Scope;
            // Everything but the scope's background stays clear of notches and the gesture bar.
            var safe = UiKit.Rect("Safe", _root).Place(0, 0, 1, 1);
            safe.gameObject.AddComponent<Hud.SafeArea>();

            // Scope grid: faint vertical bearings and a soft vignette band at the top.
            for (var i = 1; i < 6; i++)
            {
                var line = UiKit.Rect("Bearing", safe).Place(i / 6f, 0.2f, i / 6f, 0.87f);
                line.sizeDelta = new Vector2(2, 0);
                line.gameObject.AddComponent<Image>().color = Grid;
            }

            // Top bar: chapter, close, hull, pings, cargo.
            var top = UiKit.Rect("Top", safe).Place(0, 0.87f, 1, 1);
            top.gameObject.AddComponent<Image>().color = new Color(0, 0.03f, 0.035f, 0.95f);
            _title = UiKit.Label("Title", top, string.Empty, UiKit.TypeScale.Title, Phosphor, TextAnchor.MiddleLeft, FontStyle.Bold);
            _title.rectTransform.Place(0.04f, 0.58f, 0.8f, 0.95f);
            var close = UiKit.Button("Close", top, "X", Close, new Color(0.05f, 0.16f, 0.17f, 1f), UiKit.TypeScale.Title);
            ((RectTransform)close.transform).Place(0.86f, 0.6f, 0.97f, 0.94f);

            var hullBack = UiKit.Rect("Hull", top).Place(0.04f, 0.36f, 0.6f, 0.52f);
            hullBack.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.2f, 0.2f, 1f);
            var fill = UiKit.Rect("Fill", hullBack).Place(0, 0, 1, 1);
            _hullFill = fill.gameObject.AddComponent<Image>();
            _hullFill.color = Phosphor;
            _hullFill.type = Image.Type.Filled;
            _hullFill.fillMethod = Image.FillMethod.Horizontal;
            _hullFill.sprite = UiKit.Rounded;
            _hullText = UiKit.Label("HullText", hullBack, string.Empty, UiKit.TypeScale.Caption + 4, Color.black, TextAnchor.MiddleCenter, FontStyle.Bold);
            _hullText.rectTransform.Place(0, 0, 1, 1);
            _pingText = UiKit.Label("Pings", top, string.Empty, UiKit.TypeScale.Body, Phosphor, TextAnchor.MiddleRight, FontStyle.Bold);
            _pingText.rectTransform.Place(0.62f, 0.34f, 0.97f, 0.54f);
            _cargoText = UiKit.Label("Cargo", top, string.Empty, UiKit.TypeScale.Caption + 4, UiKit.Gold, TextAnchor.MiddleLeft);
            _cargoText.rectTransform.Place(0.04f, 0.04f, 0.7f, 0.32f);
            _depthText = UiKit.Label("Depth", top, string.Empty, UiKit.TypeScale.Caption + 4, Dim, TextAnchor.MiddleRight);
            _depthText.rectTransform.Place(0.62f, 0.04f, 0.97f, 0.32f);

            _chartArea = UiKit.Rect("Chart", safe).Place(0.03f, 0.215f, 0.97f, 0.86f);
            _lines = UiKit.Rect("Lines", _chartArea).Place(0, 0, 1, 1);
            _nodeLayer = UiKit.Rect("Nodes", _chartArea).Place(0, 0, 1, 1);

            _card = UiKit.Rect("Card", safe).Place(0.02f, 0.01f, 0.98f, 0.205f);
            var card = _card.gameObject.AddComponent<Image>();
            card.sprite = UiKit.Rounded;
            card.type = Image.Type.Sliced;
            card.color = CardColor;
            var outline = _card.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(Phosphor.r, Phosphor.g, Phosphor.b, 0.35f);
            outline.effectDistance = new Vector2(2, -2);
        }

        // --- Update loop ----------------------------------------------------------------------------------------------

        private void Update()
        {
            if (_root == null || !_root.gameObject.activeSelf)
                return;

            if (View.DiveVersion != _renderedVersion)
            {
                _renderedVersion = View.DiveVersion;
                _busyUntil = 0;
                OnRun(View.DiveRun);
            }
            else if (_busyUntil > 0 && Time.unscaledTime > _busyUntil && _playback == null)
            {
                // A rejected command never answers with a run; let the player try again.
                _busyUntil = 0;
                if (View.DiveRun != null)
                    ShowCard(View.DiveRun);
            }

            var pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (var p in _pulses)
                if (p != null)
                    p.color = new Color(p.color.r, p.color.g, p.color.b, pulse);

            if (_sub != null && _subT < 1f)
            {
                _subT = Mathf.Min(1f, _subT + Time.unscaledDeltaTime * 1.6f);
                _sub.anchoredPosition = Vector2.Lerp(_subFrom, _subTo, UiKit.EaseInOut(_subT));
            }
        }

        private void OnRun(DiveRunDto run)
        {
            if (run == null)
                return;

            if (_pendingChapter >= 0)
            {
                var chapter = _pendingChapter;
                _pendingChapter = -1;
                if (!run.Active)
                {
                    Send(DiveActions.Start, chapter);
                    _shownStep = run.Step + 1; // the start itself has nothing to play back
                    return;
                }

                _shownStep = run.Step; // resuming: no replay of the old step
            }

            EnsureChart(run);
            DrawState(run);

            if (run.Step != _shownStep && run.Event != null)
            {
                _shownStep = run.Step;
                if (_playback != null)
                    StopCoroutine(_playback);
                _playback = StartCoroutine(Play(run));
                return;
            }

            _shownStep = run.Step;
            ShowCard(run);
        }

        // --- Chart ----------------------------------------------------------------------------------------------------

        private void EnsureChart(DiveRunDto run)
        {
            if (_chartKey == (run.Chapter, run.Seed) && _chart != null)
                return;
            _chartKey = (run.Chapter, run.Seed);
            _chart = SonarChart.Generate(run.Chapter, run.Seed, Catalog.Expedition.stages);
            foreach (Transform child in _lines)
                Destroy(child.gameObject);
            foreach (Transform child in _nodeLayer)
                Destroy(child.gameObject);
            _nodeRects.Clear();
            _nodeImages.Clear();
            _sub = null;

            Canvas.ForceUpdateCanvases();
            var size = _chartArea.rect.size;
            if (size.x < 1)
                size = new Vector2(1000, 1200);

            foreach (var node in _chart.All)
            {
                var rect = UiKit.Rect("Node" + node.Id, _nodeLayer);
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.anchoredPosition = Position(node, size);
                _nodeRects[node.Id] = rect;
            }

            foreach (var node in _chart.All)
            foreach (var next in node.Next)
                Line(_nodeRects[node.Id].anchoredPosition, _nodeRects[next].anchoredPosition, "L" + node.Id + "_" + next);

            // Depth marks on the left of each row.
            for (var row = 1; row <= _chart.Depth; row++)
            {
                var y = Position(_chart.Rows[row][0], size).y;
                var mark = UiKit.Label("Depth" + row, _lines, $"{DepthOf(run.Chapter, row):N0} m", UiKit.TypeScale.Caption, Dim, TextAnchor.MiddleLeft);
                mark.rectTransform.anchorMin = mark.rectTransform.anchorMax = Vector2.zero;
                mark.rectTransform.sizeDelta = new Vector2(160, 40);
                mark.rectTransform.pivot = new Vector2(0, 0.5f);
                mark.rectTransform.anchoredPosition = new Vector2(0, y);
            }

            _sub = UiKit.Rect("Sub", _nodeLayer);
            _sub.anchorMin = _sub.anchorMax = Vector2.zero;
            _sub.sizeDelta = new Vector2(70, 34);
            var hull = _sub.gameObject.AddComponent<Image>();
            hull.sprite = UiKit.Rounded;
            hull.color = UiKit.Gold;
            var light = UiKit.Rect("Light", _sub).Place(0.36f, -0.6f, 0.64f, -0.05f);
            light.gameObject.AddComponent<Image>().color = new Color(1f, 0.95f, 0.6f, 0.35f);
            _sub.anchoredPosition = _subTo = _subFrom = _nodeRects[run.Node].anchoredPosition + SubOffset;
            _subT = 1f;
        }

        private Vector2 Position(SonarNode node, Vector2 size)
        {
            var rows = _chart.Depth;
            var y = size.y - 40 - node.Row * (size.y - 90) / rows;
            var width = _chart.Rows[node.Row].Length;
            var x = size.x * (0.14f + 0.8f * (node.Index + 1) / (width + 1));
            return new Vector2(x, y);
        }

        /// <summary>Metres at a row: the descent goes from the twilight zone to the threshold, chapters 500 m each from 6,000 m.</summary>
        private static int DepthOf(int chapter, int row)
        {
            if (chapter <= 0)
                return 200 + row * (6000 - 200) / DiveRules.DescentRows;
            var top = 6000 + (chapter - 1) * 500;
            var bottom = chapter >= 10 ? 10935 : top + 500;
            return top + row * (bottom - top) / 10;
        }

        private void Line(Vector2 a, Vector2 b, string name)
        {
            var rect = UiKit.Rect(name, _lines);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0, 0.5f);
            rect.anchoredPosition = a;
            var d = b - a;
            rect.sizeDelta = new Vector2(d.magnitude, 4);
            rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            rect.gameObject.AddComponent<Image>().color = new Color(Phosphor.r, Phosphor.g, Phosphor.b, 0.12f);
        }

        /// <summary>Redraws every contact for the run: known kinds in colour, unknown ones as echoes, the next row's choices pulsing.</summary>
        private void DrawState(DiveRunDto run)
        {
            _pulses.Clear();
            var current = _chart.Node(run.Node);
            var currentRow = SonarChart.RowOf(run.Node);
            var known = new HashSet<int>(run.Revealed ?? Array.Empty<int>());
            var choices = run.Active && !run.Pending && current != null ? new HashSet<int>(current.Next) : new HashSet<int>();

            foreach (var node in _chart.All)
            {
                if (node.Row == 0)
                    continue;
                var rect = _nodeRects[node.Id];
                foreach (Transform child in rect)
                    Destroy(child.gameObject);

                var visible = known.Contains(node.Id) || node.Row <= currentRow + 1;
                var passed = node.Row <= currentRow;
                var scale = _chart.Depth > 6 ? 0.72f : 1f; // ten rows share the scope with the labels
                var size = scale * (node.Kind == SonarNodeKind.Boss && visible ? 130 : visible ? 96 : 50 + 18 * node.Echo);
                rect.sizeDelta = new Vector2(size, size);

                var disc = UiKit.Rect("Disc", rect).Place(0, 0, 1, 1).gameObject.AddComponent<Image>();
                disc.sprite = visible ? UiKit.Circle : UiKit.CircleRing;
                var colour = visible ? KindColor(node.Kind) : Dim;
                if (passed && node.Id != run.Node)
                    colour = new Color(colour.r, colour.g, colour.b, 0.25f);
                disc.color = colour;
                _nodeImages[node.Id] = disc;

                var glyph = UiKit.Label("Glyph", rect, visible ? Glyph(node.Kind) : "?", UiKit.TypeScale.Title, visible ? Color.black : Dim,
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                glyph.rectTransform.Place(0, 0, 1, 1);

                if (visible && !passed)
                {
                    // One line under the contact: its name, and for a fight within reach the hull it will cost.
                    var text = KindName(node);
                    if (choices.Contains(node.Id) && node.Kind is SonarNodeKind.Battle or SonarNodeKind.Elite or SonarNodeKind.Boss)
                    {
                        var damage = ExpectedDamage(run, node);
                        var tone = damage >= run.Hull ? UiKit.Danger : damage > 25 ? UiKit.Amber : UiKit.Text;
                        text += $"  <b><color=#{ColorUtility.ToHtmlStringRGB(tone)}>{Loc.F("dive.hull.cost", damage)}</color></b>";
                    }

                    var name = UiKit.Label("Name", rect, text, UiKit.TypeScale.Caption, colour, TextAnchor.UpperCenter);
                    var nr = name.rectTransform;
                    nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0f);
                    nr.pivot = new Vector2(0.5f, 1f);
                    nr.sizeDelta = new Vector2(340, 32);
                    nr.anchoredPosition = new Vector2(0, -2);
                }

                if (choices.Contains(node.Id))
                {
                    var ring = UiKit.Rect("Pulse", rect).Place(-0.18f, -0.18f, 1.18f, 1.18f).gameObject.AddComponent<Image>();
                    ring.sprite = UiKit.CircleRing;
                    ring.color = Phosphor;
                    ring.raycastTarget = false;
                    _pulses.Add(ring);
                }

                var id = node.Id;
                var button = rect.gameObject.GetComponent<Button>();
                if (button == null)
                    button = rect.gameObject.AddComponent<Button>();
                button.targetGraphic = disc;
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() => Tap(id));
            }

            if (_sub != null && _nodeRects.TryGetValue(run.Node, out var at))
            {
                if ((at.anchoredPosition + SubOffset - _subTo).sqrMagnitude > 1f)
                {
                    _subFrom = _sub.anchoredPosition;
                    _subTo = at.anchoredPosition + SubOffset;
                    _subT = 0f;
                }

                _sub.SetAsLastSibling();
            }

            DrawTop(run);
        }

        private void DrawTop(DiveRunDto run)
        {
            _title.text = run.Chapter <= 0 ? Loc.T("dive.descent") : Loc.F("exp.chapter", run.Chapter, ChapterName(run.Chapter));
            var max = Math.Max(1, run.HullMax);
            _hullFill.fillAmount = Mathf.Clamp01(run.Hull / (float)max);
            _hullFill.color = run.Hull > 50 ? Phosphor : run.Hull > 25 ? UiKit.Amber : UiKit.Danger;
            _hullText.text = Loc.F("dive.hull", run.Hull, max);
            _pingText.text = Loc.F("dive.pings", run.Pings);
            var cargo = (run.Cargo ?? Array.Empty<RewardEntryDto>()).Where(c => c.Amount > 0).ToArray();
            _cargoText.text = !run.Rewarded ? Loc.T("dive.cargo.none")
                : cargo.Length == 0 ? Loc.T("dive.cargo.empty")
                : Loc.T("dive.cargo") + " " + string.Join("  ", cargo.Select(c => $"{ResourceName(c.Id)} {c.Amount:N0}"));
            _depthText.text = $"{DepthOf(run.Chapter, SonarChart.RowOf(run.Node)):N0} m";
        }

        private void Tap(int id)
        {
            var run = View.DiveRun;
            if (run is not { Active: true } || Busy || _chart == null)
                return;
            var node = _chart.Node(id);
            var current = _chart.Node(run.Node);
            if (node == null || current == null)
                return;

            if (current.Next.Contains(id))
            {
                if (run.Pending)
                {
                    Toaster.Show(Loc.T("dive.choose.first"), UiKit.Amber);
                    return;
                }

                Send(DiveActions.Move, node: id);
                return;
            }

            var known = (run.Revealed ?? Array.Empty<int>()).Contains(id) || node.Row <= SonarChart.RowOf(run.Node) + 1;
            if (node.Row <= SonarChart.RowOf(run.Node))
                return;
            if (known)
            {
                Toaster.Show(Loc.T("dive.too.deep"), UiKit.Muted);
                return;
            }

            if (run.Pings <= 0)
            {
                Toaster.Show(Loc.T("dive.no.pings"), UiKit.Amber);
                return;
            }

            Send(DiveActions.Ping, node: id);
        }

        private int ExpectedDamage(DiveRunDto run, SonarNode node)
        {
            var chapter = ExpeditionRules.Chapter(Catalog.Expedition, run.Chapter);
            if (chapter == null)
                return 0;
            var enemy = node.Kind == SonarNodeKind.Boss ? chapter.powerBoss
                : DiveRules.EnemyPower(Catalog.Expedition, chapter, node.Row, node.Kind == SonarNodeKind.Elite);
            return DiveRules.ExpectedDamage(run.Power, enemy, node.Kind) + DiveRules.PressureCost(run.Chapter);
        }

        // --- Step playback and the card -------------------------------------------------------------------------------

        private IEnumerator Play(DiveRunDto run)
        {
            var e = run.Event;
            var kind = (SonarNodeKind)e.Kind;
            ClearCard();

            if (e.Outcome == DiveOutcomes.Pinged)
            {
                CardText(Loc.F("dive.pinged", KindName(_chart.Node(e.Node))), Phosphor);
                yield return Wait(0.9f);
            }
            else if (e.Outcome == DiveEnds.Surfaced)
            {
                CardText(Loc.T("dive.surfacing"), Phosphor);
                yield return Wait(0.8f);
            }
            else if (e.Rounds is { Length: > 0 })
            {
                yield return Wait(0.6f); // the submarine glides to the contact
                yield return PlayBattle(run, e, kind);
            }
            else if (kind == SonarNodeKind.Vent)
            {
                yield return Wait(0.6f);
                CardText(Loc.F("dive.vent", e.HullAfter - e.HullBefore + e.Pressure), UiKit.Ok);
                Toaster.Show(Loc.F("dive.vent", e.HullAfter - e.HullBefore + e.Pressure), UiKit.Ok);
                yield return Wait(1.6f);
            }
            else if (e.Outcome is DiveChoices.Scan or DiveChoices.Observe or DiveChoices.Avoid or DiveChoices.Quick or DiveChoices.Deep
                     or DiveOutcomes.Startled)
            {
                CardText(ChoiceResult(e), e.Outcome == DiveOutcomes.Startled ? UiKit.Danger : Phosphor);
                Toaster.Show(ChoiceResult(e), e.Outcome == DiveOutcomes.Startled ? UiKit.Danger : UiKit.Ok);
                yield return Wait(1.8f);
            }
            else
                yield return Wait(0.6f);

            _playback = null;
            ShowCard(run);
        }

        private IEnumerator PlayBattle(DiveRunDto run, DiveEventDto e, SonarNodeKind kind)
        {
            ClearCard();
            var node = _chart.Node(e.Node);
            var title = UiKit.Label("Title", _card, $"{KindName(node)} · {Loc.F("dive.enemy.power", e.EnemyPower.ToString("N0"))}",
                UiKit.TypeScale.Body, KindColor(kind), TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(0.05f, 0.7f, 0.95f, 0.95f);

            var enemyBar = Bar(0.05f, 0.5f, 0.95f, 0.62f, KindColor(kind), Loc.T("dive.enemy"));
            var hullBar = Bar(0.05f, 0.3f, 0.95f, 0.42f, Phosphor, Loc.T("dive.hull.label"));
            var log = UiKit.Label("Log", _card, string.Empty, UiKit.TypeScale.Caption + 4, UiKit.Text, TextAnchor.MiddleLeft);
            log.rectTransform.Place(0.05f, 0.04f, 0.95f, 0.26f);

            var hull = e.HullBefore - e.Pressure;
            hullBar.fillAmount = hull / (float)Math.Max(1, run.HullMax);
            var round = 0;
            foreach (var r in e.Rounds)
            {
                round++;
                yield return Wait(0.45f);
                hull -= r.HullLoss;
                enemyBar.fillAmount = r.EnemyLeft / 100f;
                hullBar.fillAmount = Mathf.Max(0, hull) / (float)Math.Max(1, run.HullMax);
                log.text = Loc.F("dive.round", round, r.HullLoss);
                Shake(_card, 6f);
            }

            yield return Wait(0.5f);
            if (e.Outcome == DiveOutcomes.Sunk)
                log.text = Loc.T("dive.sunk.battle");
            else
                log.text = Loc.T("dive.won") + FoundText(e);
            yield return Wait(1.2f);
        }

        private Image Bar(float x0, float y0, float x1, float y1, Color colour, string label)
        {
            var back = UiKit.Rect("Bar", _card).Place(x0, y0, x1, y1);
            back.gameObject.AddComponent<Image>().color = new Color(0.1f, 0.18f, 0.18f, 1f);
            var fill = UiKit.Rect("Fill", back).Place(0, 0, 1, 1).gameObject.AddComponent<Image>();
            fill.color = colour;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.sprite = UiKit.Rounded;
            var text = UiKit.Label("Label", back, label, UiKit.TypeScale.Caption, Color.black, TextAnchor.MiddleLeft, FontStyle.Bold);
            text.rectTransform.Place(0.02f, 0, 1, 1);
            return fill;
        }

        /// <summary>What the bottom card offers now: a choice at an encounter or wreck, the run's end, or where to go next.</summary>
        private void ShowCard(DiveRunDto run)
        {
            ClearCard();
            if (!run.Active)
            {
                EndCard(run);
                return;
            }

            var node = _chart?.Node(run.Node);
            if (run.Pending && node != null)
            {
                if (node.Kind == SonarNodeKind.Encounter)
                {
                    Header(Loc.F("dive.encounter", SpeciesName(node.Species)), KindColor(node.Kind));
                    Hint(Loc.T("dive.encounter.hint"));
                    Buttons(
                        (Loc.T("dive.scan"), UiKit.Primary, () => Send(DiveActions.Choose, choice: DiveChoices.Scan)),
                        (Loc.F("dive.observe", DiveRules.ObserveStartlePercent), new Color(0.1f, 0.45f, 0.42f, 1f), () => Send(DiveActions.Choose, choice: DiveChoices.Observe)),
                        (Loc.T("dive.avoid"), UiKit.Panel, () => Send(DiveActions.Choose, choice: DiveChoices.Avoid)));
                }
                else
                {
                    Header(Loc.T("dive.wreck"), KindColor(node.Kind));
                    Hint(Loc.T("dive.wreck.hint"));
                    Buttons(
                        (Loc.T("dive.quick"), UiKit.Primary, () => Send(DiveActions.Choose, choice: DiveChoices.Quick)),
                        (Loc.F("dive.deep", DiveRules.DeepSalvageHull), UiKit.Amber, () => Send(DiveActions.Choose, choice: DiveChoices.Deep)));
                }

                return;
            }

            var first = SonarChart.RowOf(run.Node) == 0;
            Header(first ? Loc.T("dive.start.title") : Loc.T("dive.next.title"), Phosphor);
            Hint(first ? Loc.F("dive.start.hint", DiveRules.PressureCost(run.Chapter)) : Loc.T("dive.next.hint"));
            Buttons((Loc.T("dive.surface"), new Color(0.2f, 0.3f, 0.32f, 1f), () => Send(DiveActions.Surface)));
        }

        private void EndCard(DiveRunDto run)
        {
            var (title, colour) = run.EndReason switch
            {
                DiveEnds.Boss => (Loc.T("dive.end.boss"), UiKit.Gold),
                DiveEnds.Arrived => (Loc.T("dive.end.arrived"), Phosphor),
                DiveEnds.Sunk => (Loc.T("dive.end.sunk"), UiKit.Danger),
                _ => (Loc.T("dive.end.surfaced"), Phosphor)
            };
            Header(title, colour);
            var paid = (run.Paid ?? Array.Empty<RewardEntryDto>()).Select(RewardText).Where(t => t.Length > 0).ToArray();
            var lines = paid.Length > 0 ? Loc.T("dive.paid") + " " + string.Join("  ", paid)
                : run.Rewarded ? Loc.T("dive.paid.none") : Loc.T("dive.cargo.none");
            if (run.EndReason == DiveEnds.Sunk)
                lines = Loc.T("dive.sunk.half") + "\n" + lines;
            if (run.FirstClear)
                lines = Loc.T("exp.first") + "\n" + lines;
            Hint(lines);
            var chapter = run.Chapter;
            Buttons(
                (Loc.T("dive.again"), UiKit.Primary, () => Send(DiveActions.Start, chapter)),
                (Loc.T("hero.pod.done"), UiKit.Panel, Close));
        }

        private void ClearCard()
        {
            foreach (Transform child in _card)
                Destroy(child.gameObject);
        }

        private void CardText(string text, Color colour)
        {
            var label = UiKit.Label("Text", _card, text, UiKit.TypeScale.Body, colour, TextAnchor.MiddleCenter, FontStyle.Bold);
            label.rectTransform.Place(0.04f, 0.08f, 0.96f, 0.92f);
        }

        private void Header(string text, Color colour)
        {
            var label = UiKit.Label("Header", _card, text, UiKit.TypeScale.Body + 2, colour, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Place(0.05f, 0.72f, 0.95f, 0.96f);
        }

        private void Hint(string text)
        {
            var label = UiKit.Label("Hint", _card, text, UiKit.TypeScale.Caption + 4, UiKit.Text, TextAnchor.UpperLeft);
            label.rectTransform.Place(0.05f, 0.36f, 0.95f, 0.72f);
        }

        private void Buttons(params (string text, Color fill, Action click)[] buttons)
        {
            var n = buttons.Length;
            for (var i = 0; i < n; i++)
            {
                var b = buttons[i];
                var click = b.click;
                var button = UiKit.Button("Choice" + i, _card, b.text, () =>
                {
                    if (!Busy)
                        click();
                }, b.fill, UiKit.TypeScale.Caption + 6);
                ((RectTransform)button.transform).Place(0.04f + 0.92f * i / n + 0.01f, 0.05f, 0.04f + 0.92f * (i + 1) / n - 0.01f, 0.33f);
            }
        }

        private static WaitForSecondsRealtime Wait(float seconds) => new(seconds);

        private void Shake(RectTransform target, float strength) => StartCoroutine(ShakeRoutine(target, strength));

        private static IEnumerator ShakeRoutine(RectTransform target, float strength)
        {
            var origin = target.anchoredPosition;
            for (var t = 0f; t < 0.18f; t += Time.unscaledDeltaTime)
            {
                var k = 1f - t / 0.18f;
                target.anchoredPosition = origin + new Vector2(Mathf.Sin(t * 90f), Mathf.Cos(t * 70f)) * strength * k;
                yield return null;
            }

            target.anchoredPosition = origin;
        }

        // --- Words ----------------------------------------------------------------------------------------------------

        private static Color KindColor(SonarNodeKind kind) => kind switch
        {
            SonarNodeKind.Battle => new Color(0.95f, 0.42f, 0.36f, 1f),
            SonarNodeKind.Elite => new Color(1f, 0.55f, 0.2f, 1f),
            SonarNodeKind.Boss => new Color(0.92f, 0.2f, 0.32f, 1f),
            SonarNodeKind.Encounter => new Color(0.4f, 0.85f, 1f, 1f),
            SonarNodeKind.Wreck => new Color(0.95f, 0.78f, 0.35f, 1f),
            SonarNodeKind.Vent => new Color(0.45f, 1f, 0.55f, 1f),
            _ => Phosphor
        };

        private static string Glyph(SonarNodeKind kind) => kind switch
        {
            SonarNodeKind.Battle => "!",
            SonarNodeKind.Elite => "!!",
            SonarNodeKind.Boss => "!!!",
            SonarNodeKind.Encounter => "~",
            SonarNodeKind.Wreck => "#",
            SonarNodeKind.Vent => "+",
            _ => "?"
        };

        private static string KindName(SonarNode node) => node == null ? string.Empty
            : node.Kind == SonarNodeKind.Encounter ? SpeciesName(node.Species)
            : Loc.T("dive.kind." + node.Kind.ToString().ToLowerInvariant());

        private static string SpeciesName(string id) => Loc.T("species." + id);

        private static string ChapterName(int chapter)
        {
            var data = ExpeditionRules.Chapter(Catalog.Expedition, chapter);
            return data == null ? string.Empty : Loc.T("exp.ch." + data.id);
        }

        private static string ResourceName(string id) => Loc.Resource(id);

        private static string RewardText(RewardEntryDto r)
        {
            if (r.Type == "item" && Capsules.TryParse(r.Id, out var resource, out var amount))
                return $"{ResourceName(resource.ToString())} {amount:N0}";
            if (r.Type == "resource")
                return $"{ResourceName(r.Id)} {r.Amount:N0}";
            if (r.Type == "shards")
                return $"{Loc.T("hero." + r.Id + ".name")} ×{r.Amount}";
            return $"{r.Id} ×{r.Amount}";
        }

        private static string FoundText(DiveEventDto e)
        {
            var found = (e.Found ?? Array.Empty<RewardEntryDto>()).Select(RewardText).ToArray();
            return found.Length == 0 ? string.Empty : "  " + Loc.T("dive.found") + " " + string.Join("  ", found);
        }

        private static string ChoiceResult(DiveEventDto e) => e.Outcome switch
        {
            DiveOutcomes.Startled => Loc.F("dive.startled", SpeciesName(e.Species), DiveRules.ObserveStartleHull),
            DiveChoices.Scan => Loc.F("dive.scanned", SpeciesName(e.Species)) + FoundText(e),
            DiveChoices.Observe => Loc.F("dive.observed", SpeciesName(e.Species)) + FoundText(e),
            DiveChoices.Avoid => Loc.T("dive.avoided"),
            DiveChoices.Deep => Loc.T("dive.salvaged.deep") + FoundText(e),
            _ => Loc.T("dive.salvaged") + FoundText(e)
        };
    }
}
