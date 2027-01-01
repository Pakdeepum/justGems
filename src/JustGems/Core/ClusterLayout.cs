using Rhino;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>
/// Places several gems around a ring. Distances between gems are measured on the ring rolled out flat,
/// in millimeters at the height of the girdles.
/// </summary>
public static class ClusterLayout
{
    /// <summary>Gap between the girdles of neighboring gems that are packed.</summary>
    public const double packedGap = 0.12;

    private const double fingerGap = 0.3;
    private const double largestOpening = 270;
    private const int outlinePoints = 64;

    /// <summary>Lowest girdle height that keeps the gem away from the finger.</summary>
    public static double LowestSeat(GemSpec gem)
    {
        return Math.Round(gem.DepthBelow() + fingerGap, 3);
    }

    /// <summary>Plane of the girdle, relative to the plane of the ring and in millimeters. Z points away from the finger.</summary>
    public static Plane PlaneOf(RingSpec ring, GemSpec gem)
    {
        if (gem.seatHeight < gem.DepthBelow())
        {
            throw new ArgumentException($"The gem reaches into the finger. Use a height on ring of {LowestSeat(gem):0.##} mm or more.");
        }

        var angle = RhinoMath.ToRadians(gem.around);
        var outward = new Vector3d(Math.Sin(angle), 0, Math.Cos(angle));
        var origin = Point3d.Origin + outward * RadiusOf(ring, gem) + Vector3d.YAxis * gem.along;

        var lean = angle + RhinoMath.ToRadians(gem.tilt);

        return new Plane(origin, new Vector3d(Math.Cos(lean), 0, -Math.Sin(lean)), Vector3d.YAxis);
    }

    /// <summary>Sets the position values of a gem from a point, relative to the plane of the ring and in millimeters.</summary>
    public static void PlaceAt(RingSpec ring, GemSpec gem, Point3d point)
    {
        gem.around = Math.Round(RhinoMath.ToDegrees(Math.Atan2(point.X, point.Z)), 3);
        gem.along = Math.Round(point.Y, 3);
        var height = Math.Sqrt(point.X * point.X + point.Z * point.Z) - ring.InsideDiameter() / 2;
        gem.seatHeight = Math.Max(Math.Round(height, 3), LowestSeat(gem));
    }

    /// <summary>Puts a gem on the outside of the metal, with its girdle just above the surface and its table level with it.</summary>
    public static void PlaceOnSurface(RingSpec ring, Brep body, GemSpec gem)
    {
        const double lift = 0.1;
        var angle = RhinoMath.ToRadians(gem.around);
        var outward = new Vector3d(Math.Sin(angle), 0, Math.Cos(angle));
        var start = new Point3d(0, gem.along, 0);
        Rhino.Geometry.Intersect.Intersection.CurveBrep(new LineCurve(start, start + outward * 60), body, 1e-3, out _, out var points);

        if (points is null || points.Length == 0)
        {
            throw new ArgumentException($"There is no metal below {NameOf(gem)}.");
        }

        var hit = points.MaxBy(point => point.DistanceTo(start));
        body.ClosestPoint(hit, out _, out _, out _, out _, 0, out var normal);
        gem.tilt = Math.Round(RhinoMath.ToDegrees(Math.Atan2(normal.X, normal.Z)) - gem.around, 3);

        if (Math.Abs(gem.tilt) > 180)
        {
            gem.tilt -= Math.Sign(gem.tilt) * 360;
        }

        gem.seatHeight = Math.Round(hit.DistanceTo(start) - ring.InsideDiameter() / 2 + lift, 3);
    }

    /// <summary>Distance from the finger to the foot of a setting. It stays inside the metal when the band is not cut open.</summary>
    private static double FootOf(RingSpec ring)
    {
        return ring.opening > 0 || ring.openingFollowsGems ? 0 : 0.4;
    }

    /// <summary>Lets the lowest rail end at the finger.</summary>
    public static void FitSetting(RingSpec ring, GemSpec gem, RailSpec rails)
    {
        var height = gem.seatHeight - FootOf(ring);

        if (rails.hasBase)
        {
            rails.baseHeight = Math.Round(height + rails.BaseTop(), 3);

            return;
        }

        var lowest = height - rails.height / 2;

        if (rails.count <= 1)
        {
            rails.distance = Math.Round(lowest, 3);

            return;
        }

        rails.distance = Math.Round(Math.Min(RailSpec.CreateFor(gem).distance, lowest * 0.4), 3);
        rails.spacing = Math.Round((lowest - rails.distance) / (rails.count - 1), 3);
    }

    /// <summary>Lets straight prongs end at the finger.</summary>
    public static void FitSetting(RingSpec ring, GemSpec gem, ProngSpec prongs)
    {
        if (prongs.connectTo == ProngSpec.noRail)
        {
            prongs.below = Math.Round(gem.seatHeight - FootOf(ring), 3);
        }
    }

    /// <summary>Lets a bezel end at the finger.</summary>
    public static void FitSetting(RingSpec ring, GemSpec gem, BezelSpec bezel)
    {
        bezel.below = Math.Round(gem.seatHeight - FootOf(ring), 3);
    }

    /// <summary>
    /// Angle to cut out of the band, so that it ends inside the settings of the outer gems.
    /// The cut is the same on both sides.
    /// </summary>
    public static double OpeningFor(RingSpec ring, IReadOnlyList<GemSpec> gems)
    {
        if (gems.Count == 0)
        {
            return 0;
        }

        // The band ends under the girdle of the outer gems, where it meets their rails and stays below the gems.
        var half = gems.Max(gem => Math.Abs(gem.around) + RhinoMath.ToDegrees(HalfWidth(gem) * 0.85 / RadiusOf(ring, gem)));

        return Math.Round(Math.Min(half * 2, largestOpening), 2);
    }

    /// <summary>Keeps the distances between the gems when the ring gets another size.</summary>
    private static void KeepDistances(RingSpec oldRing, RingSpec newRing, IReadOnlyList<GemSpec> gems)
    {
        foreach (var gem in gems)
        {
            gem.around = Math.Round(gem.around * RadiusOf(oldRing, gem) / RadiusOf(newRing, gem), 3);
        }
    }

    /// <summary>Slides the gems around the ring until each one sits next to its neighbors. The gem closest to the top stays.</summary>
    public static void Pack(RingSpec ring, IReadOnlyList<GemSpec> gems)
    {
        SpreadPairs(ring, gems, gems.Select(gem => new Footprint(ring, gem)).ToList(), (_, _) => packedGap);
        Slide(ring, gems, (_, _) => packedGap);
    }

    /// <summary>
    /// Moves the neighbors of a gem that got another size, so that the gaps stay as they were.
    /// It also keeps the gaps when the ring itself gets another size.
    /// </summary>
    public static void MakeRoom(RingSpec oldRing, RingSpec newRing, IReadOnlyList<GemSpec> oldGems, IReadOnlyList<GemSpec> newGems)
    {
        var before = oldGems.Select(gem => new Footprint(oldRing, gem)).ToList();
        double OldGap(int a, int b) => before[a].GapTo(before[b]);

        KeepDistances(oldRing, newRing, newGems);
        SpreadPairs(newRing, newGems, before, OldGap);
        Slide(newRing, newGems, OldGap);
    }

    /// <summary>Two gems beside each other on the finger make room along the finger, not around it.</summary>
    private static void SpreadPairs(RingSpec ring, IReadOnlyList<GemSpec> gems, List<Footprint> before, Func<int, int, double> wantedGap)
    {
        const double sameSpot = 0.5;

        for (var a = 0; a < gems.Count; a++)
        {
            for (var b = a + 1; b < gems.Count; b++)
            {
                if (Math.Abs(before[a].DistanceTo(before[b])) > sameSpot || gems[a].along * gems[b].along >= 0)
                {
                    continue;
                }

                var missing = wantedGap(a, b) - new Footprint(ring, gems[a]).GapTo(new Footprint(ring, gems[b]));

                foreach (var gem in new[] { gems[a], gems[b] })
                {
                    gem.along = Math.Round(gem.along + Math.Sign(gem.along) * missing / 2, 3);
                }
            }
        }
    }

    /// <summary>Slides gems around the ring, from the top outward, until they have the wanted gap to the gems before them.</summary>
    private static void Slide(RingSpec ring, IReadOnlyList<GemSpec> gems, Func<int, int, double> wantedGap)
    {
        if (gems.Count < 2)
        {
            return;
        }

        var prints = gems.Select(gem => new Footprint(ring, gem)).ToList();
        var anchor = Enumerable.Range(0, gems.Count).OrderBy(i => Math.Abs(prints[i].angle)).ThenBy(i => gems[i].along).First();
        var done = new List<int> { anchor };

        foreach (var index in Enumerable.Range(0, gems.Count).Where(i => i != anchor).OrderBy(i => Math.Abs(prints[anchor].DistanceTo(prints[i]))))
        {
            var reach = prints[anchor].DistanceTo(prints[index]);

            // Only the closest gems keep their gap. The others just must not be hit.
            var nearest = done.Min(other => wantedGap(index, other));
            var wanted = done.ToDictionary(other => other, other => wantedGap(index, other) is var gap && gap <= nearest + 0.3 ? gap : Math.Min(gap, packedGap));
            double SpareAt(double shift) => done.Min(other => prints[index].GapTo(prints[other], shift) - wanted[other]);
            prints[index].Move(FindShift(SpareAt, reach >= 0 ? 1 : -1, Math.Abs(reach)));
            gems[index].around = Math.Round(RhinoMath.ToDegrees(prints[index].angle), 3);
            done.Add(index);
        }
    }
    /// <summary>Finds the smallest outward shift without a missing gap. Negative shifts go back, but never past the first gem.</summary>
    private static double FindShift(Func<double, double> spareAt, int direction, double reach)
    {
        const double step = 0.05;
        const double farthest = 12;
        var distance = 0.0;

        // Gems next to the path have to be passed first, so the search walks before it narrows down.
        if (spareAt(0) >= 0)
        {
            while (distance > -reach && spareAt(direction * (distance - step)) >= 0)
            {
                distance -= step;
            }

            // Nothing is in the way, so there is no neighbor to sit next to.
            if (distance <= -reach)
            {
                return 0;
            }
        }
        else
        {
            while (distance < farthest && spareAt(direction * distance) < 0)
            {
                distance += step;
            }
        }

        var outside = distance;
        var inside = distance - step;

        for (var i = 0; i < 12; i++)
        {
            var middle = (outside + inside) / 2;

            if (spareAt(direction * middle) >= 0)
            {
                outside = middle;
            }
            else
            {
                inside = middle;
            }
        }

        return direction * outside;
    }

    /// <summary>
    /// Lets one prong hold two gems where the prongs of neighbors would stand in each other. The prong of the larger gem
    /// moves between both gems and the other one is hidden. Prongs that would stand in a neighbor slide along their own gem first.
    /// </summary>
    public static void ShareProngs(RingSpec ring, IReadOnlyList<ProngSpec> settings)
    {
        var kept = new List<KeptProng>();

        foreach (var prongs in settings)
        {
            prongs.hiddenAngles = [];
            prongs.sharedShifts = [];
        }

        foreach (var prongs in settings)
        {
            ClearNeighbors(ring, prongs, settings);
        }

        foreach (var prongs in settings.OrderByDescending(item => item.gem.sizeX * item.gem.sizeY))
        {
            var plane = PlaneOf(ring, prongs.gem);
            var placement = Transform.PlaneToPlane(Plane.WorldXY, plane);
            var outline = PlacedOutline(prongs.gem, placement);
            var centers = prongs.CentersAtGirdle().Select(center => placement * center).ToList();
            var own = new List<KeptProng>();

            for (var i = 0; i < centers.Count; i++)
            {
                var angle = prongs.angles[i];

                if (!prongs.share || !kept.Where(other => other.owner.share).OrderBy(other => other.center.DistanceTo(centers[i])).Any(other => TryShare(other, prongs, centers[i], outline)))
                {
                    own.Add(new KeptProng(prongs, angle, plane, outline) { center = centers[i] });

                    continue;
                }

                prongs.hiddenAngles.Add(angle);
            }

            kept.AddRange(own);
        }
    }

    /// <summary>Slides the prongs that stand in a neighboring gem along the girdle of their own gem until they are free.</summary>
    private static void ClearNeighbors(RingSpec ring, ProngSpec prongs, IReadOnlyList<ProngSpec> settings)
    {
        const int step = 3;
        const int farthest = 60;
        var plane = PlaneOf(ring, prongs.gem);
        var neighbors = settings.Where(item => item != prongs).Select(item => (plane: PlaneOf(ring, item.gem), outline: PlacedOutline(item.gem, Transform.Identity))).ToList();
        bool IsFree(Point3d center) => neighbors.All(other => !StandsIn(plane, center, other.plane, other.outline));

        for (var i = 0; i < prongs.angles.Count; i++)
        {
            var angle = prongs.angles[i];

            if (IsFree(prongs.CentersAtGirdle()[i]))
            {
                continue;
            }

            // The nearest free place that does not run into another prong of this gem is used.
            var others = prongs.CentersAtGirdle().Where((_, index) => index != i).ToList();
            var places = Enumerable.Range(1, farthest / step).SelectMany(count => new[] { angle + count * step, angle - count * step }).Select(prongs.CenterAt);

            foreach (var place in places.Where(place => IsFree(place) && others.All(other => other.DistanceTo(place) > prongs.diameter * 1.1)).Take(1))
            {
                MoveProng(prongs, angle, place);
            }
        }
    }

    /// <summary>True when a prong center of one gem lies inside the girdle of another gem.</summary>
    private static bool StandsIn(Plane plane, Point3d center, Plane otherPlane, Curve otherOutline)
    {
        otherPlane.RemapToPlaneSpace(plane.PointAt(center.X, center.Y), out var local);
        local.Z = 0;

        return otherOutline.Contains(local, Plane.WorldXY, 1e-3) == PointContainment.Inside;
    }

    /// <summary>Stores the new place of a prong as a shift from the place its angle gives.</summary>
    private static void MoveProng(ProngSpec prongs, double angle, Point3d place)
    {
        var start = prongs.CenterAt(angle);
        prongs.sharedShifts.RemoveAll(item => item[0] == angle);
        prongs.sharedShifts.Add([angle, Math.Round(place.X - start.X, 4), Math.Round(place.Y - start.Y, 4)]);
    }

    /// <summary>Uses a prong of another gem in place of a prong at a position, when it can hold both gems.</summary>
    private static bool TryShare(KeptProng other, ProngSpec prongs, Point3d center, Curve outline)
    {
        if (other.center.DistanceTo(center) > (other.owner.diameter + prongs.diameter) * 0.9)
        {
            return false;
        }

        var reach = other.owner.diameter * 0.48;

        // A prong that is shared already stays where it is.
        if (other.isShared)
        {
            return DistanceTo(outline, other.center) < reach;
        }

        var middle = (other.center + center) / 2;
        var gap = ClosestBetween(outline, other.outline);
        var siblings = other.owner.CentersAtGirdle().Where((_, index) => other.owner.angles[index] != other.angle).ToList();

        // Between round gems the middle can be out of reach of both, so it slides toward the place where the gems meet.
        for (var slide = 0.0; slide <= 0.6; slide += 0.1)
        {
            other.plane.RemapToPlaneSpace(middle + (gap - middle) * slide, out var target);
            target.Z = 0;
            var moved = other.plane.PointAt(target.X, target.Y);

            if (DistanceTo(outline, moved) > reach || DistanceTo(other.outline, moved) > reach || siblings.Any(sibling => sibling.DistanceTo(target) < other.owner.diameter * 1.1))
            {
                continue;
            }

            MoveProng(other.owner, other.angle, target);
            other.center = moved;
            other.isShared = true;

            return true;
        }

        return false;
    }

    /// <summary>Middle of the shortest line between two girdles.</summary>
    private static Point3d ClosestBetween(Curve first, Curve second)
    {
        return first.ClosestPoints(second, out var onFirst, out var onSecond) ? (onFirst + onSecond) / 2 : first.PointAtStart;
    }

    /// <summary>Distance from a point to a curve.</summary>
    private static double DistanceTo(Curve curve, Point3d point)
    {
        curve.ClosestPoint(point, out var parameter);

        return curve.PointAt(parameter).DistanceTo(point);
    }

    /// <summary>Girdle of a gem at its place on the ring.</summary>
    private static Curve PlacedOutline(GemSpec gem, Transform placement)
    {
        var outline = GemOutline.Create(gem).curve;
        outline.Transform(placement * gem.LocalTransform());

        return outline;
    }

    /// <summary>A prong that is built, with its place on the ring.</summary>
    private sealed class KeptProng(ProngSpec owner, double angle, Plane plane, Curve outline)
    {
        public ProngSpec owner { get; } = owner;
        public double angle { get; } = angle;
        public Plane plane { get; } = plane;
        public Curve outline { get; } = outline;
        public Point3d center { get; set; }
        public bool isShared { get; set; }
    }

    /// <summary>Describes prongs that stand in the gem of a neighbor.</summary>
    public static List<string> FindProngProblems(RingSpec ring, IReadOnlyList<ProngSpec> settings)
    {
        var problems = new List<string>();

        foreach (var prongs in settings)
        {
            var plane = PlaneOf(ring, prongs.gem);
            var centers = prongs.CentersAtGirdle();

            for (var i = 0; i < centers.Count; i++)
            {
                if (prongs.hiddenAngles.Contains(prongs.angles[i]))
                {
                    continue;
                }

                foreach (var other in settings.Where(item => item != prongs))
                {
                    if (StandsIn(plane, centers[i], PlaneOf(ring, other.gem), PlacedOutline(other.gem, Transform.Identity)))
                    {
                        problems.Add($"The prong at {prongs.angles[i]:0.#}° of {NameOf(prongs.gem)} stands in {NameOf(other.gem)}.");
                    }
                }
            }
        }

        return problems;
    }

    /// <summary>Describes gems that overlap and gems that are too far away to be joined to the others.</summary>
    public static List<string> FindProblems(RingSpec ring, IReadOnlyList<GemSpec> gems)
    {
        const double loose = 0.6;
        var prints = gems.Select(gem => new Footprint(ring, gem)).ToList();
        var problems = new List<string>();

        for (var a = 0; a < gems.Count; a++)
        {
            var gaps = Enumerable.Range(0, gems.Count).Where(b => b != a).Select(b => (other: b, gap: prints[a].GapTo(prints[b]))).ToList();

            foreach (var (other, gap) in gaps.Where(item => item.other > a && item.gap < -0.02))
            {
                problems.Add($"{NameOf(gems[a])} overlaps {NameOf(gems[other])} by {-gap:0.00} mm.");
            }

            // A band that is not cut open holds every gem by itself.
            if (ring.opening > 0 && gaps.Count > 0 && gaps.Min(item => item.gap) > loose)
            {
                problems.Add($"{NameOf(gems[a])} is {gaps.Min(item => item.gap):0.00} mm away from the closest gem.");
            }
        }

        return problems;
    }

    /// <summary>Short name of a gem for messages.</summary>
    private static string NameOf(GemSpec gem)
    {
        return $"{gem.shape} at {gem.around:0.#}°";
    }

    /// <summary>Distance from the center of the finger to the girdle.</summary>
    private static double RadiusOf(RingSpec ring, GemSpec gem)
    {
        return ring.InsideDiameter() / 2 + gem.seatHeight;
    }

    /// <summary>Half of the width of a gem around the finger.</summary>
    private static double HalfWidth(GemSpec gem)
    {
        var outline = GemOutline.Create(gem).curve;
        outline.Transform(gem.LocalTransform());
        var box = outline.GetBoundingBox(true);

        return (box.Max.X - box.Min.X) / 2;
    }

    /// <summary>Girdle of a placed gem on the rolled out ring.</summary>
    private sealed class Footprint
    {
        private readonly List<Vector2d> corners;
        private readonly List<Vector2d> normals = [];
        private readonly double v;
        private readonly double radius;
        private readonly double wall;

        public Footprint(RingSpec ring, GemSpec gem)
        {
            radius = RadiusOf(ring, gem);
            angle = RhinoMath.ToRadians(gem.around);
            v = gem.along;
            wall = gem.wall;
            var outline = GemOutline.Create(gem).curve;
            outline.Transform(gem.LocalTransform());

            // Straight shapes only need their corners, which keeps their sides exact.
            var points = outline.TryGetPolyline(out var polyline)
                ? polyline.Take(polyline.Count - 1)
                : outline.DivideByCount(outlinePoints, true).Select(outline.PointAt);
            corners = points.Select(point => new Vector2d(point.X, point.Y)).ToList();

            for (var i = 0; i < corners.Count; i++)
            {
                var side = corners[(i + 1) % corners.Count] - corners[i];
                var normal = new Vector2d(side.Y, -side.X);

                if (normal.Unitize())
                {
                    normals.Add(normal);
                    normals.Add(-normal);
                }
            }
        }

        /// <summary>Position around the finger in radians.</summary>
        public double angle { get; private set; }

        /// <summary>Moves the gem around the finger by millimeters.</summary>
        public void Move(double distance)
        {
            angle += distance / radius;
        }

        /// <summary>Distance around the finger to another gem, at the middle of both heights.</summary>
        public double DistanceTo(Footprint other)
        {
            return (other.angle - angle) * (radius + other.radius) / 2;
        }

        /// <summary>
        /// Largest gap a straight line can have between both gems when this one is shifted. Negative when they overlap.
        /// Two bezels next to each other share one wall.
        /// </summary>
        public double GapTo(Footprint other, double shift = 0)
        {
            var offset = new Vector2d(DistanceTo(other) - shift, other.v - v);
            var between = offset;
            var directions = normals.Concat(other.normals);

            if (between.Unitize())
            {
                directions = directions.Append(between);
            }

            return directions.Max(direction => offset * direction + other.corners.Min(corner => corner * direction) - corners.Max(corner => corner * direction)) - Math.Max(wall, other.wall);
        }
    }
}
