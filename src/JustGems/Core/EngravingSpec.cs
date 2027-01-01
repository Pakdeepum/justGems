using System.Text.Json.Serialization;
using Rhino;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Side of the ring that gets a pattern.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum EngravingSurface
{
    Outside,
    FrontSide,
    BackSide,
    BothSides
}

/// <summary>
/// A flat pattern that is wrapped around a ring and cut in with an even depth.
/// X of the pattern runs around the ring. Y runs along the finger, or away from the finger on the sides.
/// </summary>
public sealed class EngravingSpec
{
    /// <summary>Lines of the pattern in millimeters, centered on the origin.</summary>
    public List<CurveData> curves { get; set; } = [];

    public double depth { get; set; } = 0.2;
    public double lineWidth { get; set; } = 0.25;

    /// <summary>Cuts the whole area inside closed lines instead of the lines.</summary>
    public bool isFilled { get; set; }

    public EngravingSurface surface { get; set; } = EngravingSurface.Outside;
    public double scale { get; set; } = 1;

    /// <summary>Place of the first copy in degrees from the top of the ring.</summary>
    public double position { get; set; } = 180;

    /// <summary>Moves the pattern across the surface.</summary>
    public double shift { get; set; }

    public int count { get; set; } = 1;

    /// <summary>Degrees between two copies. Zero spreads them over the whole ring.</summary>
    public double step { get; set; }

    /// <summary>Adds the mirrored pattern on the other half of the ring.</summary>
    public bool isMirrored { get; set; }

    /// <summary>Takes over flat curves and centers them on the origin.</summary>
    public void SetCurves(IEnumerable<Curve> flatCurves)
    {
        var copies = flatCurves.Select(curve => curve.DuplicateCurve()).ToList();

        if (copies.Count == 0)
        {
            throw new ArgumentException("The pattern needs at least one curve.");
        }

        var box = BoundingBox.Empty;
        copies.ForEach(curve => box.Union(curve.GetBoundingBox(true)));
        copies.ForEach(curve => curve.Translate(Point3d.Origin - box.Center));
        curves = copies.Select(CurveData.From).ToList();
    }

    /// <summary>Checks the values before any geometry is made.</summary>
    public void RequireUsable(RingSpec ring)
    {
        var limit = surface == EngravingSurface.Outside ? Math.Min(ring.thicknessTop, ring.thicknessBottom) : Math.Min(ring.widthTop, ring.widthBottom) / 2;

        if (!(depth > 0) || depth > limit - 0.2)
        {
            throw new ArgumentException($"The engraving depth must be more than 0 and at most {limit - 0.2:0.##} mm on this ring.");
        }

        if (!(lineWidth > 0) || !(scale > 0))
        {
            throw new ArgumentException("The line width and the scale of an engraving must be greater than 0.");
        }

        if (count is < 1 or > 200)
        {
            throw new ArgumentException("An engraving can have 1 to 200 copies.");
        }
    }

    /// <summary>Builds the solids that cross the surface of the ring at every place of the pattern.</summary>
    public List<Brep> BuildCutters(RingSpec ring)
    {
        var regions = CreateRegions();
        var places = Enumerable.Range(0, count).Select(i => (angle: position + i * (step == 0 ? 360.0 / count : step), isFlipped: false)).ToList();

        if (isMirrored)
        {
            places.AddRange(places.Select(place => (-place.angle, true)).ToList());
        }

        var sides = surface switch
        {
            EngravingSurface.FrontSide => new[] { -1 },
            EngravingSurface.BackSide => [1],
            EngravingSurface.BothSides => [-1, 1],
            _ => [0]
        };
        var cutters = new List<Brep>();

        foreach (var region in regions)
        {
            var flat = region.Faces[0].CreateExtrusion(new LineCurve(Point3d.Origin, new Point3d(0, 0, 1)), true)
                ?? throw new InvalidOperationException("The engraving pattern did not close.");

            foreach (var (angle, isFlipped) in places)
            {
                foreach (var side in sides)
                {
                    var cutter = flat.DuplicateBrep();
                    var wrap = new RingWrap(ring, this, RhinoMath.ToRadians(angle), isFlipped, side);

                    if (!wrap.Morph(cutter) || !cutter.IsSolid)
                    {
                        throw new InvalidOperationException("The pattern could not be wrapped around the ring.");
                    }

                    cutters.Add(SolidTools.FaceOutward(cutter));
                }
            }
        }

        return cutters;
    }

    /// <summary>Turns the lines into flat areas. Lines that cross become one area.</summary>
    private List<Brep> CreateRegions()
    {
        var outlines = new List<Curve>();

        foreach (var data in curves)
        {
            var curve = data.ToCurve();
            curve.Transform(Transform.Scale(Point3d.Origin, scale));
            curve.Translate(0, shift, 0);

            if (isFilled)
            {
                outlines.Add(curve.IsClosed ? curve : throw new ArgumentException("Only closed curves can be cut as an area."));

                continue;
            }

            outlines.AddRange(CreateStroke(curve));
        }

        // Every stroke is a region of its own, so the union also works for rings with a hole.
        var regions = isFilled
            ? Brep.CreatePlanarBreps(outlines, 1e-3)?.ToList()
            : outlines.Count == 0 ? null : UniteStrokes();

        return regions is { Count: > 0 } ? regions : throw new InvalidOperationException("The pattern gives no area to cut.");

        // Joins the strokes that overlap.
        List<Brep> UniteStrokes()
        {
            var united = Curve.CreateBooleanUnion(outlines, 1e-3);

            return Brep.CreatePlanarBreps(united is { Length: > 0 } ? united : outlines, 1e-3)?.ToList() ?? [];
        }
    }

    /// <summary>Outline around a line with the line width and round ends.</summary>
    private List<Curve> CreateStroke(Curve curve)
    {
        var half = lineWidth / 2;
        var left = OffsetLine(curve, half);
        var right = OffsetLine(curve, -half);

        if (curve.IsClosed)
        {
            // A closed line leaves a band between two outlines, which is cut once so that it has a single border.
            var seam = new LineCurve(left.PointAtStart, right.PointAtStart);
            right.Reverse();
            left.Domain = new Interval(0, 1);
            var gap = Math.Min(0.02, 0.01 / Math.Max(left.GetLength(), 1e-3));
            var trimmedLeft = left.Trim(gap, 1 - gap);
            right.Domain = new Interval(0, 1);
            var trimmedRight = right.Trim(gap, 1 - gap);

            if (trimmedLeft is null || trimmedRight is null || !seam.IsValid)
            {
                throw new InvalidOperationException("A closed line of the pattern is too small for the line width.");
            }

            return Close(trimmedLeft, new LineCurve(trimmedLeft.PointAtEnd, trimmedRight.PointAtStart), trimmedRight, new LineCurve(trimmedRight.PointAtEnd, trimmedLeft.PointAtStart));
        }

        var endTangent = curve.TangentAtEnd;
        var startTangent = -curve.TangentAtStart;
        right.Reverse();

        return Close(left,
            new ArcCurve(new Arc(left.PointAtEnd, curve.PointAtEnd + endTangent * half, right.PointAtStart)),
            right,
            new ArcCurve(new Arc(right.PointAtEnd, curve.PointAtStart + startTangent * half, left.PointAtStart)));
    }

    /// <summary>Joins pieces to one closed curve.</summary>
    private static List<Curve> Close(params Curve[] pieces)
    {
        var joined = Curve.JoinCurves(pieces, 2e-3);

        return joined.Length == 1 && joined[0].IsClosed
            ? [joined[0]]
            : throw new InvalidOperationException("A line of the pattern bends too sharply for the line width. Use a smaller line width.");
    }

    /// <summary>Moves a line sideways and keeps its direction.</summary>
    private static Curve OffsetLine(Curve curve, double distance)
    {
        var pieces = curve.Offset(Plane.WorldXY, distance, 1e-3, CurveOffsetCornerStyle.Round);
        var joined = pieces is null ? [] : Curve.JoinCurves(pieces, 1e-3);

        if (joined.Length == 0)
        {
            throw new InvalidOperationException("A line of the pattern bends too sharply for the line width. Use a smaller line width.");
        }

        var longest = joined.MaxBy(piece => piece.GetLength())!;

        if (!curve.IsClosed && longest.PointAtStart.DistanceTo(curve.PointAtStart) > longest.PointAtEnd.DistanceTo(curve.PointAtStart))
        {
            longest.Reverse();
        }

        return longest;
    }

    /// <summary>Bends the flat pattern around the finger. Height 0 to 1 of the pattern crosses the surface.</summary>
    private sealed class RingWrap : SpaceMorph
    {
        private readonly RingSpec ring;
        private readonly EngravingSpec pattern;
        private readonly double angle;
        private readonly double direction;
        private readonly int side;

        public RingWrap(RingSpec ring, EngravingSpec pattern, double angle, bool isFlipped, int side)
        {
            this.ring = ring;
            this.pattern = pattern;
            this.angle = angle;
            this.side = side;
            direction = isFlipped ? -1 : 1;
            Tolerance = 1e-3;
            PreserveStructure = false;
            QuickPreview = false;
        }

        /// <summary>Returns the place of a pattern point on the ring.</summary>
        public override Point3d MorphPoint(Point3d point)
        {
            var inside = ring.InsideDiameter() / 2;
            var centerRadius = side == 0 ? inside + ring.ThicknessAt(angle) : inside + ring.WallAt(angle) / 2;
            var turn = angle + direction * point.X / centerRadius;
            double radius;
            double along;

            if (side == 0)
            {
                var thickness = ring.ThicknessAt(turn);
                var low = inside + Math.Max(0.05, ring.WallAt(turn) - pattern.depth - 0.3);
                radius = low + (inside + thickness + 0.6 - low) * point.Z;
                along = point.Y;
            }
            else
            {
                radius = inside + ring.WallAt(turn) / 2 + point.Y;
                var far = Math.Max(ring.WidthAt(turn) / 2, ring.hasShoulders ? ring.shoulderSpread : 0) + 0.6;
                along = side * (0.05 + (far - 0.05) * point.Z);
            }

            return new Point3d(Math.Sin(turn) * radius, along, Math.Cos(turn) * radius);
        }
    }
}