using System.Collections.Generic;
using Hadal.UI;
using NUnit.Framework;
using UnityEngine;

namespace Hadal.Tests.EditMode
{
    /// <summary>Tapping 3D map objects (WorldMapView.Tap.cs): taps versus pans, and which object a tap hits.</summary>
    public sealed class WorldMapTapTests
    {
        private const float Height = 1920f;

        [Test]
        public void A_small_movement_is_a_tap_and_a_drag_is_not()
        {
            Assert.IsTrue(WorldMapView.IsTap(new Vector2(500, 900), new Vector2(510, 905), Height));
            Assert.IsTrue(WorldMapView.IsTap(new Vector2(500, 900), new Vector2(500, 900 + WorldMapView.TapSlop * Height - 0.5f), Height));
            Assert.IsFalse(WorldMapView.IsTap(new Vector2(500, 900), new Vector2(500, 900 + WorldMapView.TapSlop * Height + 2), Height));
            Assert.IsFalse(WorldMapView.IsTap(new Vector2(100, 100), new Vector2(400, 500), Height));
        }

        [Test]
        public void A_tap_hits_the_nearest_object_within_reach()
        {
            var points = new List<Vector3> { new(100, 100, 10), new(520, 940, 10), new(560, 960, 10) };
            Assert.AreEqual(1, WorldMapView.Nearest(new Vector2(525, 945), points, Height));
            Assert.AreEqual(2, WorldMapView.Nearest(new Vector2(558, 961), points, Height));
            Assert.AreEqual(-1, WorldMapView.Nearest(new Vector2(1000, 1700), points, Height), "open water");
        }

        [Test]
        public void Objects_behind_the_camera_are_never_hit()
        {
            var points = new List<Vector3> { new(520, 940, -5), new(700, 940, 10) };
            Assert.AreEqual(-1, WorldMapView.Nearest(new Vector2(520, 940), points, Height));
            Assert.AreEqual(1, WorldMapView.Nearest(new Vector2(700, 950), points, Height));
        }

        [Test]
        public void Reach_scales_with_the_screen()
        {
            var points = new List<Vector3> { new(0, 0, 1) };
            var tap = new Vector2(0, WorldMapView.TapReach * 1080f - 1f);
            Assert.AreEqual(0, WorldMapView.Nearest(tap, points, 1080f));
            Assert.AreEqual(-1, WorldMapView.Nearest(tap * 2.2f, points, 1080f));
        }
    }
}
