using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Hadal.UI
{
    /// <summary>
    /// Tapping the 3D objects on the map. Bases, resource nodes and creatures have no colliders; their label plates
    /// carry the menus. A short tap on the map (not on UI, not a pan) picks the object drawn nearest to the finger
    /// and runs its plate's own action, so the model and the label open the same menu.
    /// </summary>
    public sealed partial class WorldMapView
    {
        /// <summary>Finger travel below this share of the screen height still counts as a tap, not a pan.</summary>
        public const float TapSlop = 0.02f;

        /// <summary>How far from an object's centre on screen a tap still hits it, as a share of the screen height.</summary>
        public const float TapReach = 0.06f;

        /// <summary>True for a press and release that moved less than <see cref="TapSlop"/> of the screen height.</summary>
        public static bool IsTap(Vector2 down, Vector2 up, float screenHeight) =>
            (up - down).magnitude <= TapSlop * Mathf.Max(1f, screenHeight);

        /// <summary>
        /// The candidate whose screen point lies nearest to <paramref name="tap"/> within <see cref="TapReach"/>; -1 when
        /// none is close enough. Points behind the camera (z ≤ 0) never match.
        /// </summary>
        public static int Nearest(Vector2 tap, IReadOnlyList<Vector3> screenPoints, float screenHeight)
        {
            var best = -1;
            var bestDistance = TapReach * Mathf.Max(1f, screenHeight);
            for (var i = 0; i < screenPoints.Count; i++)
            {
                var p = screenPoints[i];
                if (p.z <= 0f)
                    continue;
                var d = Vector2.Distance(tap, new Vector2(p.x, p.y));
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        private readonly List<Vector3> _tapPoints = new();
        private readonly List<Button> _tapButtons = new();

        /// <summary>Runs the action of the map object under a tap. False when the tap hit open water.</summary>
        private bool TapWorld(Vector2 screen)
        {
            if (_camera == null)
                return false;
            _tapPoints.Clear();
            _tapButtons.Clear();
            Collect(_bases.Values);
            Collect(_nodes.Values);
            Collect(_monsters.Values);

            var hit = Nearest(screen, _tapPoints, Screen.height);
            if (hit < 0)
                return false;
            _tapButtons[hit].onClick.Invoke();
            return true;
        }

        private void Collect(IEnumerable<(GameObject Model, RectTransform Plate)> entries)
        {
            foreach (var (model, plate) in entries)
            {
                if (model == null || plate == null || !model.activeInHierarchy || !plate.gameObject.activeInHierarchy)
                    continue;
                var button = plate.GetComponent<Button>();
                if (button == null || !button.interactable)
                    continue;
                _tapPoints.Add(_camera.WorldToScreenPoint(model.transform.position));
                _tapButtons.Add(button);
            }
        }
    }
}
