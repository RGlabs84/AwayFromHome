using System;
using System.Collections.Generic;
using UnityEngine;

namespace AwayFromHome
{
    // THE LEASH, DRAWN ON THE GROUND.
    //
    // A leash the player cannot see is a number they have to guess at, and the whole point of moving the
    // leash from per-animal homes to a shape around the stone was to make it something a player SETS
    // rather than something the mod decides. So it has to be visible while they set it.
    //
    // WHY THIS NO LONGER USES CircleProjector, having previously been built on it. CircleProjector is
    // Valheim's only ground-outline component - the workbench build radius, the guard stone ward, the
    // turret arc - and it draws exactly one thing: a circle. Once pens could be square or rectangular
    // there were only two ways forward. Keep it for circles and write a second, separate drawer for boxes,
    // or write one drawer that does both. Two drawers is the worse answer for a reason that has nothing to
    // do with tidiness: the outline the player sees is the ONLY feedback they get about where the keeper
    // thinks the fence is, so an outline that comes from different code than the containment test is an
    // outline that can lie. PenArea.PerimeterPoint and PenArea.Contains are two faces of one struct, and
    // PenProjector below draws whatever PerimeterPoint says - so a box that draws wrong is a box that
    // ALSO enforces wrong, which is a bug you can see rather than one you cannot.
    //
    // WE STILL SHIP NO ART FOR THIS. What is harvested from vanilla is no longer a whole marker object but
    // the two fields that actually matter: the little segment prefab, and - just as importantly - the
    // correctly-authored LayerMask for the downward raycast that makes the outline follow hills instead of
    // floating through them. Guessing at that mask is how you get a ring that sits on top of trees.
    //
    // SERVER-SIDE THIS ENTIRE FILE DOES NOTHING. A dedicated server has no camera, no player looking at
    // anything, and no reason to own a pile of segment objects; every entry point below returns early when
    // there is no local player.
    public sealed class KeeperStoneRing : MonoBehaviour
    {
        // Vanilla uses 20 segments for a ~10m workbench ring, which is about a segment every three metres.
        // 64 is comfortably denser than that at any pen size the cap allows, and - because PenArea spaces
        // segments by ARC LENGTH rather than by angle - it stays that density on a long thin rectangle
        // instead of bunching at the short ends. Set once, at creation: changing it destroys and rebuilds
        // every segment, which would happen on every frame of a slider drag.
        private const int Segments = 64;

        // Matches the guard stone's own fade: the outline is re-armed every frame the player is looking at
        // the stone, so it disappears about half a second after they look away.
        private const float HideAfter = 0.5f;

        private static GameObject _segmentPrefab;
        private static LayerMask _mask;
        private static bool _searched;

        private GameObject _marker;
        private PenProjector _projector;
        private ZNetView _nview;
        private float _hideAt;
        private bool _shown;
        private bool _panelDriven;

        /// <summary>
        /// Takes the segment prefab and ground-raycast mask off any vanilla ground-outline marker. Called
        /// once from KeeperStone.TryRegister. Cosmetic and fail-soft: no template simply means no outline,
        /// and the leash still works.
        /// </summary>
        public static void HarvestTemplate()
        {
            if (_searched) return;
            _searched = true;

            try
            {
                if (ZNetScene.instance == null) { _searched = false; return; }   // try again next call

                foreach (GameObject prefab in ZNetScene.instance.m_prefabs)
                {
                    if (prefab == null) continue;

                    // Found by SCANNING for the first CraftingStation with a marker rather than by
                    // hardcoding a prefab name, because no prefab-name string for the workbench exists
                    // anywhere in the decompile to check a guess against, and a wrong name would fail
                    // silently - which for a purely cosmetic feature means nobody notices for a release.
                    CraftingStation station = prefab.GetComponent<CraftingStation>();
                    GameObject marker = station != null ? station.m_areaMarker : null;
                    if (marker == null) continue;

                    CircleProjector cp = marker.GetComponent<CircleProjector>();
                    if (cp == null || cp.m_prefab == null) continue;

                    _segmentPrefab = cp.m_prefab;
                    _mask = cp.m_mask;

                    Plugin.Log.LogInfo($"AwayFromHome: took the leash outline's look from '{prefab.name}'.");
                    return;
                }

                Plugin.Log.LogWarning("AwayFromHome: found no vanilla ground-outline to copy - the leash will still work, it just will not be drawn.");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: harvesting the leash outline failed (non-fatal, cosmetic only). Reason: {ex}");
            }
        }

        /// <summary>
        /// Show this pen's outline, and keep it up for another half second. Safe to call every frame -
        /// that is exactly how vanilla drives its own markers, from GetHoverText.
        /// </summary>
        public void Show(PenArea pen)
        {
            try
            {
                if (Player.m_localPlayer == null) return;   // dedicated server: nothing to draw for
                if (pen.IsNone) { Hide(); return; }
                if (!EnsureMarker()) return;

                // Assignment only - the projector re-lays its existing segments on the next frame. No
                // rebuild, no allocation, which is what makes a live-dragging slider cheap.
                _projector.Pen = pen;

                if (!_shown)
                {
                    _marker.SetActive(true);
                    _shown = true;
                }

                _hideAt = Time.time + HideAfter;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"AwayFromHome: drawing the leash outline failed (non-fatal, cosmetic only). Reason: {ex}");
            }
        }

        public void Hide()
        {
            if (!_shown || _marker == null) return;
            _marker.SetActive(false);
            _shown = false;
        }

        private bool EnsureMarker()
        {
            if (_marker != null) return true;
            if (_segmentPrefab == null) return false;

            // Deliberately NOT parented to the stone. Parenting would drag it into WearNTear's highlight
            // tinting and into the stone's own scale, and the outline wants neither - it is a flat overlay
            // on the world, positioned in world space from the pen itself.
            _marker = new GameObject("AFH_LeashOutline");
            _projector = _marker.AddComponent<PenProjector>();
            _projector.SegmentPrefab = _segmentPrefab;
            _projector.Mask = _mask;
            _projector.SegmentCount = Segments;
            return true;
        }

        private void Update()
        {
            // While this stone's leash panel is open, the outline tracks the PANEL rather than the saved
            // value and stays up whether or not the crosshair is on the stone. Dragging a pen you cannot
            // see is the exact problem this whole file exists to solve, and the player has to be able to
            // look down at the ground - and walk around the fence line - while they do it.
            if (_nview == null) _nview = GetComponent<ZNetView>();
            if (_nview != null && _nview.IsValid() && KeeperUIManager.LeashPanelSite == _nview.GetZDO().m_uid)
            {
                Show(KeeperUIManager.LeashPanelPen(transform.position));
                _panelDriven = true;
                return;
            }

            // 1.0.19: the panel just closed (Apply or Cancel). Its preview goes at once instead of lingering for HideAfter; if
            // the crosshair is still on the stone, the readout draws the SAVED pen again this same frame (Hud.UpdateCrosshair
            // runs after Update), so an abandoned preview is never left on the ground.
            if (_panelDriven) { _panelDriven = false; Hide(); return; }

            if (_shown && Time.time >= _hideAt) Hide();
        }

        private void OnDestroy()
        {
            // PenProjector's segments are its own children and it defines no OnDestroy, so destroying the
            // marker takes the whole outline with it. Nothing else to clean up.
            if (_marker != null) Destroy(_marker);
        }
    }

    // Draws a PenArea's outline on the terrain.
    //
    // This is CircleProjector's Update, generalised. The three things it does are worth naming because
    // every one of them is a thing a naive implementation gets wrong and only notices on sloped ground:
    //
    //   1. Each segment is raycast DOWN 500m and seated on whatever it hits, using vanilla's own mask.
    //      Without this the outline is a flat plane at the stone's height, which on a hillside is either
    //      buried or floating.
    //   2. Each segment is ROTATED to look along the outline, from its previous neighbour to its next.
    //      The segment art is a short directional dash, so an unrotated ring is a scatter of specks.
    //   3. Segments are spaced by arc length (PenArea.PerimeterPoint takes 0..1 around the whole
    //      perimeter), so density does not change with shape or aspect ratio.
    //
    // It is NOT a subclass of CircleProjector and does not try to be: that class's Update is private and
    // unconditional, so a subclass would draw its own circle underneath ours forever.
    internal sealed class PenProjector : MonoBehaviour
    {
        public GameObject SegmentPrefab;
        public LayerMask Mask;
        public int SegmentCount = 64;

        /// <summary>The pen to draw. Assign freely - it is read fresh every frame and costs nothing.</summary>
        public PenArea Pen;

        private readonly List<GameObject> _segments = new List<GameObject>();

        private void Update()
        {
            try
            {
                if (Pen.IsNone || SegmentPrefab == null) return;
                if (!EnsureSegments()) return;

                int n = _segments.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = Pen.PerimeterPoint(i / (float)n);

                    // Vanilla's own numbers: start half a kilometre up, cast a kilometre down. Generous on
                    // purpose - a pen can straddle a cliff, and a short ray would leave the segments on
                    // the high side hanging in the air.
                    if (Physics.Raycast(at + Vector3.up * 500f, Vector3.down, out RaycastHit hit, 1000f, Mask.value))
                        at.y = hit.point.y;

                    _segments[i].transform.position = at;
                }

                // Orientation is a SECOND pass, exactly as vanilla does it, and the split is load-bearing:
                // a segment is aimed from its neighbours' final seated positions, so all of them have to
                // be placed before any of them is turned. Doing both in one loop aims each segment at
                // where its successor USED to be, which on a slope reads as a visible twist in the line.
                for (int i = 0; i < n; i++)
                {
                    Vector3 prev = _segments[(i - 1 + n) % n].transform.position;
                    Vector3 next = _segments[(i + 1) % n].transform.position;

                    Vector3 along = (next - prev).normalized;
                    if (along.sqrMagnitude > 0.0001f)
                        _segments[i].transform.rotation = Quaternion.LookRotation(along, Vector3.up);
                }
            }
            catch (Exception ex)
            {
                enabled = false;   // never let a cosmetic overlay spam the log every frame
                Plugin.Log.LogError($"AwayFromHome: the leash outline failed and has been switched off for this stone (non-fatal, cosmetic only). Reason: {ex}");
            }
        }

        private bool EnsureSegments()
        {
            if (_segments.Count == SegmentCount) return true;

            foreach (GameObject segment in _segments) if (segment != null) Destroy(segment);
            _segments.Clear();

            for (int i = 0; i < SegmentCount; i++)
            {
                GameObject seg = Instantiate(SegmentPrefab, transform.position, Quaternion.identity, transform);
                _segments.Add(seg);
            }
            return _segments.Count > 0;
        }
    }
}
