using UnityEngine;

namespace AwayFromHome
{
    /// <summary>Which outline a Keeper Stone's leash draws on the ground.</summary>
    /// <remarks>
    /// The numbers are PERSISTED on the stone's ZDO, so they are part of the save format and must never
    /// be renumbered - only appended to. Circle is 0 so that a stone written before shapes existed, with no
    /// shape key at all, reads back as the circle it has always been.
    /// </remarks>
    public enum PenShape
    {
        Circle = 0,
        Square = 1,
        Rectangle = 2
    }

    // ONE PIECE OF GEOMETRY, READ BY EVERYTHING THAT CARES ABOUT THE PEN.
    //
    // WHY THIS IS A TYPE AND NOT TWO OR THREE FLOATS PASSED AROUND. Before shapes there was one number -
    // a radius - and three places each did their own `Vector3.Distance(a, b) <= leash`: the sweep that
    // walks strays back, the search that picks a spot to put them, and the ring drawn on the ground. Three
    // copies of one rule is survivable when the rule is a distance comparison. It is not survivable once
    // the rule involves a rotation, because a rectangle whose CONTAINMENT test rotates one way and whose
    // DRAWN OUTLINE rotates the other is a pen that visibly disagrees with itself - the player sets a box,
    // watches the ring sit over their fence line, and then watches the keeper haul animals out of it. That
    // failure would look exactly like a broken leash and would be nearly impossible to read from a log.
    //
    // So both the test and the outline come from this one struct, through the same Quaternion, and cannot
    // drift apart. Rotation is done with Quaternion.Euler rather than hand-rolled sin/cos precisely because
    // the inverse is then spelled with a minus sign in one obvious place instead of as a transposed matrix
    // somebody has to check by hand.
    //
    // HALF-EXTENTS, NOT WIDTHS, and the UI deliberately shows the opposite. Everything the keeper does is
    // measured OUT FROM THE STONE - "how far may an animal get" - so half-extents are the natural internal
    // unit and they keep the circle's radius and the box's reach directly comparable against one server cap.
    // Players do not think that way: a pen is "twenty metres across". So the panel talks in full width and
    // depth and halves them on the way in. The conversion happens once, at the panel, and nothing below
    // this line ever sees a full width.
    //
    // NOT A MonoBehaviour AND NOT SERIALISED ANYWHERE. It is built on demand from the stone's ZDO by
    // LivestockPin.PenFor, which owns the keys. This file is pure arithmetic so that it can be reasoned
    // about - and, if it ever comes to it, tested - without a world loaded.
    public readonly struct PenArea
    {
        public readonly PenShape Shape;
        public readonly Vector3 Centre;

        /// <summary>Half the pen's extent along its own X axis. For a circle this IS the radius.</summary>
        public readonly float HalfX;

        /// <summary>Half the pen's extent along its own Z axis. Equal to HalfX for a circle or a square.</summary>
        public readonly float HalfZ;

        /// <summary>The pen's rotation about Y, in degrees. Meaningless for a circle and stored as 0.</summary>
        public readonly float Yaw;

        public PenArea(PenShape shape, Vector3 centre, float halfX, float halfZ, float yaw)
        {
            Shape = shape;
            Centre = centre;
            // A circle and a square are both described by a single number; carrying a second one that must
            // stay equal to the first is an invariant waiting to be broken by a partial write, so it is
            // collapsed here at construction instead of trusted.
            HalfX = Mathf.Max(0f, halfX);
            HalfZ = shape == PenShape.Rectangle ? Mathf.Max(0f, halfZ) : HalfX;
            Yaw = shape == PenShape.Circle ? 0f : yaw;
        }

        /// <summary>No leash at all - the stone keeps the site but never moves an animal.</summary>
        public static readonly PenArea None = new PenArea(PenShape.Circle, Vector3.zero, 0f, 0f, 0f);

        /// <summary>True when this stone has no leash, so every caller can skip its work entirely.</summary>
        public bool IsNone => HalfX <= 0f || HalfZ <= 0f;

        /// <summary>
        /// The radius of the smallest circle containing the whole pen - the box's corner, or the circle's
        /// own radius. Used wherever a cheap conservative range is wanted (which animals to consider, how
        /// far to widen perception) rather than an exact answer.
        /// </summary>
        public float OuterRadius => Shape == PenShape.Circle ? HalfX : Mathf.Sqrt(HalfX * HalfX + HalfZ * HalfZ);

        /// <summary>Is this point inside the pen? Height is ignored - a pen is a footprint, not a box.</summary>
        public bool Contains(Vector3 p)
        {
            if (IsNone) return true;                       // no leash means nothing is ever outside it

            Vector3 d = p - Centre;
            d.y = 0f;

            if (Shape == PenShape.Circle) return d.sqrMagnitude <= HalfX * HalfX;

            Vector3 local = Quaternion.Euler(0f, -Yaw, 0f) * d;
            return Mathf.Abs(local.x) <= HalfX && Mathf.Abs(local.z) <= HalfZ;
        }

        /// <summary>
        /// How far outside the pen this point is, in metres, or 0 when it is inside. Reported in the
        /// stray log, where "strayed 3m" and "strayed 60m" are two completely different events and the
        /// old raw distance-from-stone could not tell them apart once the pen stopped being round.
        /// </summary>
        public float HowFarOutside(Vector3 p)
        {
            if (IsNone) return 0f;

            Vector3 d = p - Centre;
            d.y = 0f;

            if (Shape == PenShape.Circle) return Mathf.Max(0f, d.magnitude - HalfX);

            Vector3 local = Quaternion.Euler(0f, -Yaw, 0f) * d;
            float dx = Mathf.Max(0f, Mathf.Abs(local.x) - HalfX);
            float dz = Mathf.Max(0f, Mathf.Abs(local.z) - HalfZ);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// A point on the pen's outline, where t runs 0..1 once around it. Spaced by ARC LENGTH rather
        /// than by angle, so a long thin rectangle gets its segments spread evenly along the fence line
        /// instead of bunched at the ends - which is what an angular parameterisation would do and what
        /// makes a home-made box outline look home-made.
        /// </summary>
        public Vector3 PerimeterPoint(float t)
        {
            t = Mathf.Repeat(t, 1f);

            if (Shape == PenShape.Circle)
            {
                // sin on X, cos on Z: vanilla's own convention in CircleProjector.Update. Matching it means
                // segment 0 sits where a vanilla ring's segment 0 sits, which matters only for looking
                // right beside a workbench ring - but that is exactly where players will see it.
                float a = t * Mathf.PI * 2f;
                return Centre + new Vector3(Mathf.Sin(a) * HalfX, 0f, Mathf.Cos(a) * HalfX);
            }

            float w = HalfX * 2f;
            float d2 = HalfZ * 2f;
            float s = t * (w + d2) * 2f;

            Vector3 local;
            if (s < w) local = new Vector3(-HalfX + s, 0f, HalfZ);                     // far edge, left to right
            else if (s < w + d2) local = new Vector3(HalfX, 0f, HalfZ - (s - w));      // right edge, back toward us
            else if (s < w + w + d2) local = new Vector3(HalfX - (s - w - d2), 0f, -HalfZ);  // near edge, right to left
            else local = new Vector3(-HalfX, 0f, -HalfZ + (s - w - w - d2));           // left edge, away again

            return Centre + Quaternion.Euler(0f, Yaw, 0f) * local;
        }

        /// <summary>
        /// The pen in one short phrase, for hover text and the panel. Deliberately quoted in FULL widths,
        /// not half-extents - see the note at the top of this file about which unit the player thinks in.
        /// </summary>
        public string Describe()
        {
            if (IsNone) return "none";
            switch (Shape)
            {
                case PenShape.Square: return $"{HalfX * 2f:0.#}m square";
                case PenShape.Rectangle: return $"{HalfX * 2f:0.#} x {HalfZ * 2f:0.#}m pen";
                default: return $"{HalfX:0.#}m circle";
            }
        }

        /// <summary>
        /// Describe() in the player's language (9L), for the hover text. Describe() itself stays English: it is in the logs
        /// and in the server's reply, which AFHText.FromWire translates on arrival.
        /// </summary>
        public string DescribeLocal()
        {
            if (IsNone) return AFHText.L("$afh_pen_none");
            switch (Shape)
            {
                case PenShape.Square: return AFHText.L("$afh_pen_square", AFHText.N(HalfX * 2f));
                case PenShape.Rectangle: return AFHText.L("$afh_pen_rect", AFHText.N(HalfX * 2f), AFHText.N(HalfZ * 2f));
                default: return AFHText.L("$afh_pen_circle", AFHText.N(HalfX));
            }
        }
    }
}
