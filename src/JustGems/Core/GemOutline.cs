using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>A point on the girdle with its outward normal.</summary>
public readonly record struct Station(Point2d point, Vector2d normal);

/// <summary>Girdle outline of a gem in millimeters, counter-clockwise and centered on the origin.</summary>
public sealed class GemOutline
{
    private const int samplesPerSegment = 400;
    private const int samplesPerCorner = 24;

    private readonly List<Station> samples = [];
    private readonly List<double> weights = [];

    private GemOutline(Curve curve, List<Curve> segments, Point2d focus, bool isHalf)
    {
        this.curve = curve;
        this.segments = segments;
        this.focus = focus;
        this.isHalf = isHalf;
    }

    /// <summary>Closed girdle curve.</summary>
    public Curve curve { get; }

    /// <summary>Point the facets converge to.</summary>
    public Point2d focus { get; }

    /// <summary>True when only the right half is sampled because the full outline is not convex.</summary>
    public bool isHalf { get; }

    private List<Curve> segments { get; }

    /// <summary>Creates the outline that matches the gem shape and size.</summary>
    public static GemOutline Create(GemSpec spec)
    {
        var polygon = CreatePolygon(spec);

        if (polygon.Count > 0)
        {
            var closed = new Polyline(polygon.Select(p => new Point3d(p.X, p.Y, 0))) { };
            closed.Add(closed[0]);

            return new GemOutline(closed.ToPolylineCurve(), [], Point2d.Origin, false);
        }

        var isHalf = spec.shape == GemShape.HeartShape;
        var unitSegments = CreateUnitSegments(spec.shape);
        var allSegments = new List<Curve>(unitSegments);

        if (isHalf)
        {
            allSegments.AddRange(MirrorSegments(unitSegments));
        }

        var unitCurve = JoinClosed(allSegments);
        var box = unitCurve.GetBoundingBox(true);
        var fit = Transform.Scale(Plane.WorldXY, spec.sizeX / (box.Max.X - box.Min.X), spec.sizeY / (box.Max.Y - box.Min.Y), 1)
            * Transform.Translation(-box.Center.X, -box.Center.Y, 0);
        var focus = Point3d.Origin;
        focus.Transform(fit);
        unitCurve.Transform(fit);
        unitSegments.ForEach(segment => segment.Transform(fit));
        var outline = new GemOutline(unitCurve, unitSegments, new Point2d(focus.X, focus.Y), isHalf);
        outline.BuildSamples();

        return outline;
    }

    /// <summary>Returns the corners of straight-sided shapes, or an empty list for curved shapes.</summary>
    public static List<Point2d> CreatePolygon(GemSpec spec)
    {
        var x = spec.sizeX / 2;
        var y = spec.sizeY / 2;
        var shorter = Math.Min(spec.sizeX, spec.sizeY);

        return spec.shape switch
        {
            GemShape.Square or GemShape.Baguette or GemShape.PrincessCut => [new(-x, -y), new(x, -y), new(x, y), new(-x, y)],
            GemShape.TaperedBaguette => [new(-x * 0.6, -y), new(x * 0.6, -y), new(x, y), new(-x, y)],
            GemShape.Octagon => CreateCutCorners(x, y, shorter * 0.25),
            GemShape.EmeraldCut => CreateCutCorners(x, y, shorter * 0.15),
            _ => []
        };
    }

    /// <summary>Angles, in degrees from the focus, of the sharp tips of a trilliant after scaling.</summary>
    public static List<double> CreateTipAngles(GemSpec spec)
    {
        var outline = Create(spec);

        return outline.segments.Skip(1).Select(segment => segment.PointAtStart)
            .Select(tip => Math.Round(Rhino.RhinoMath.ToDegrees(Math.Atan2(tip.Y - outline.focus.Y, tip.X - outline.focus.X)), 2))
            .Select(degrees => degrees < 0 ? degrees + 360 : degrees).ToList();
    }

    /// <summary>Returns a girdle station, where position runs from 0 to 1 starting at the bottom (-Y).</summary>
    public Station StationAt(double position)
    {
        var target = Math.Clamp(position, 0, 1) * weights[^1];
        var index = weights.BinarySearch(target);

        if (index >= 0)
        {
            return samples[index];
        }

        var next = Math.Clamp(~index, 1, samples.Count - 1);
        var span = weights[next] - weights[next - 1];
        var ratio = span > 0 ? (target - weights[next - 1]) / span : 0;
        var before = samples[next - 1];
        var after = samples[next];
        var normal = before.normal * (1 - ratio) + after.normal * ratio;
        normal.Unitize();

        return new Station(before.point + (after.point - before.point) * ratio, normal);
    }

    /// <summary>
    /// Returns the girdle station seen from the focus at an angle in degrees.
    /// At a sharp corner the normal is the bisector of both sides.
    /// </summary>
    public Station StationAtAngle(double degrees)
    {
        var radians = Rhino.RhinoMath.ToRadians(degrees);
        var start = new Point3d(focus.X, focus.Y, 0);
        var box = curve.GetBoundingBox(false);
        var ray = new LineCurve(start, start + new Vector3d(Math.Cos(radians), Math.Sin(radians), 0) * box.Diagonal.Length * 2);
        var hits = Rhino.Geometry.Intersect.Intersection.CurveCurve(curve, ray, 1e-5, 1e-5);

        if (hits is null || hits.Count == 0)
        {
            throw new InvalidOperationException($"No girdle point at {degrees} degrees.");
        }

        var hit = hits.OrderBy(item => item.ParameterB).First();
        var domain = curve.Domain;
        var step = domain.Length * 1e-4;
        var normal = OutwardNormal(WrapParameter(domain, hit.ParameterA - step)) + OutwardNormal(WrapParameter(domain, hit.ParameterA + step));
        normal.Unitize();

        return new Station(new Point2d(hit.PointA.X, hit.PointA.Y), normal);
    }

    /// <summary>Keeps a parameter inside a closed curve domain.</summary>
    private static double WrapParameter(Interval domain, double parameter)
    {
        if (parameter < domain.Min)
        {
            return parameter + domain.Length;
        }

        return parameter > domain.Max ? parameter - domain.Length : parameter;
    }

    /// <summary>Returns the outward normal of the counter-clockwise curve.</summary>
    private Vector2d OutwardNormal(double parameter)
    {
        var tangent = curve.TangentAt(parameter);

        return new Vector2d(tangent.Y, -tangent.X);
    }

    /// <summary>
    /// Samples the outline and weighs it by length and turning angle,
    /// so evenly spaced positions give evenly shaped facets even around sharp tips.
    /// </summary>
    private void BuildSamples()
    {
        var down = new Vector2d(0, -1);
        var previous = down;

        foreach (var segment in segments)
        {
            for (var i = 0; i <= samplesPerSegment; i++)
            {
                var parameter = segment.Domain.ParameterAt(i / (double)samplesPerSegment);
                var point = segment.PointAt(parameter);
                var tangent = segment.TangentAt(parameter);
                var station = new Station(new Point2d(point.X, point.Y), new Vector2d(tangent.Y, -tangent.X));

                if (i == 0)
                {
                    AddCorner(station.point, previous, station.normal);
                }

                samples.Add(station);
                previous = station.normal;
            }
        }

        if (!isHalf)
        {
            AddCorner(samples[0].point, previous, down);
        }

        var lengths = new double[samples.Count];
        var turns = new double[samples.Count];

        for (var i = 1; i < samples.Count; i++)
        {
            lengths[i] = lengths[i - 1] + samples[i].point.DistanceTo(samples[i - 1].point);
            turns[i] = turns[i - 1] + Math.Abs(TurnAngle(samples[i - 1].normal, samples[i].normal));
        }

        for (var i = 0; i < samples.Count; i++)
        {
            weights.Add(lengths[i] / lengths[^1] + turns[i] / turns[^1]);
        }
    }

    /// <summary>Adds the normals that sweep around a sharp corner.</summary>
    private void AddCorner(Point2d point, Vector2d from, Vector2d to)
    {
        var turn = TurnAngle(from, to);

        if (Math.Abs(turn) < 1e-3)
        {
            return;
        }

        for (var i = 0; i <= samplesPerCorner; i++)
        {
            var normal = from;
            normal.Rotate(turn * i / samplesPerCorner);
            samples.Add(new Station(point, normal));
        }
    }

    /// <summary>Signed angle between two unit vectors.</summary>
    private static double TurnAngle(Vector2d from, Vector2d to)
    {
        return Math.Atan2(from.X * to.Y - from.Y * to.X, from.X * to.X + from.Y * to.Y);
    }

    /// <summary>Rectangle with 45 degree cut corners.</summary>
    private static List<Point2d> CreateCutCorners(double x, double y, double cut)
    {
        return
        [
            new(-x + cut, -y), new(x - cut, -y), new(x, -y + cut), new(x, y - cut),
            new(x - cut, y), new(-x + cut, y), new(-x, y - cut), new(-x, -y + cut)
        ];
    }

    /// <summary>
    /// Curved outlines before scaling, counter-clockwise from the bottom.
    /// The origin is the point where the facets converge.
    /// </summary>
    private static List<Curve> CreateUnitSegments(GemShape shape)
    {
        var bottom = new Point3d(0, -1, 0);
        var top = new Point3d(0, 1, 0);

        switch (shape)
        {
            case GemShape.Marquise:
                return ToNurbs(new Arc(bottom, new Point3d(0.5, 0, 0), top), new Arc(top, new Point3d(-0.5, 0, 0), bottom));

            case GemShape.Pear:
                var right = new Point3d(0.5, 0, 0);
                var left = new Point3d(-0.5, 0, 0);
                var lower = new Point3d(0, -0.5, 0);
                var rightSide = new Arc(right, Vector3d.YAxis, top);
                var leftSide = new Arc(left, Vector3d.YAxis, top);
                leftSide.Reverse();

                return ToNurbs(new Arc(lower, Vector3d.XAxis, right), rightSide, leftSide, new Arc(left, -Vector3d.YAxis, lower));

            case GemShape.HeartShape:
                var lobeCenter = new Point3d(0.235, 0.2, 0);
                var lobeRadius = 0.265;
                var lobeSide = new Point3d(0.5, 0.2, 0);
                var side = new Arc(lobeSide, -Vector3d.YAxis, new Point3d(0, -0.5, 0));
                side.Reverse();
                var cleft = new Point3d(0, 0.2 + Math.Sqrt(lobeRadius * lobeRadius - 0.235 * 0.235), 0);

                return ToNurbs(side, new Arc(lobeSide, lobeCenter + Vector3d.YAxis * lobeRadius, cleft));

            case GemShape.Trilliant:
                return CreateTrilliant();

            case GemShape.AntiqueCushion:
                return CreateCushion();

            default:
                var circle = new Circle(Plane.WorldXY, 0.5).ToNurbsCurve();
                circle.Rotate(-Math.PI / 2, Vector3d.ZAxis, Point3d.Origin);

                return [circle];
        }
    }

    /// <summary>Triangle with bowed sides, one tip pointing to +Y.</summary>
    private static List<Curve> CreateTrilliant()
    {
        var tips = new[] { -30, 90, 210 }.Select(degrees => OnCircle(degrees, 1)).ToArray();

        // The flat side of the unit triangle is 0.5 from the center, so 0.66 bows it outward.
        var bottom = OnCircle(-90, 0.66);
        var bottomArc = new Arc(tips[2], bottom, tips[0]).ToNurbsCurve();
        var halves = bottomArc.Split(bottomArc.Domain.Mid);

        return
        [
            halves[1],
            new Arc(tips[0], OnCircle(30, 0.66), tips[1]).ToNurbsCurve(),
            new Arc(tips[1], OnCircle(150, 0.66), tips[2]).ToNurbsCurve(),
            halves[0]
        ];
    }

    /// <summary>Square with bowed sides and rounded corners.</summary>
    private static List<Curve> CreateCushion()
    {
        var corners = new[] { 225, 315, 45, 135 }.Select(degrees => OnCircle(degrees, 1)).ToArray();
        var bow = Math.Sqrt(0.5) + 0.07;
        var sides = new PolyCurve();

        for (var i = 0; i < 4; i++)
        {
            sides.Append(new Arc(corners[i], OnCircle(270 + 90 * i, bow), corners[(i + 1) % 4]));
        }

        var rounded = Curve.CreateFilletCornersCurve(sides, 0.3, 1e-6, 1e-4) ?? throw new InvalidOperationException("Could not round the cushion corners.");
        rounded.ClosestPoint(OnCircle(270, bow), out var seam);
        rounded.ChangeClosedCurveSeam(seam);

        return [rounded.ToNurbsCurve()];
    }

    /// <summary>Point on a circle around the origin.</summary>
    private static Point3d OnCircle(double degrees, double radius)
    {
        var radians = Rhino.RhinoMath.ToRadians(degrees);

        return new Point3d(Math.Cos(radians) * radius, Math.Sin(radians) * radius, 0);
    }

    /// <summary>Converts arcs to NURBS so they can be scaled unevenly.</summary>
    private static List<Curve> ToNurbs(params Arc[] arcs)
    {
        return arcs.Select(arc => (Curve)arc.ToNurbsCurve()).ToList();
    }

    /// <summary>Mirrors the right half to the left and keeps the counter-clockwise order.</summary>
    private static List<Curve> MirrorSegments(List<Curve> segments)
    {
        var mirrored = new List<Curve>();

        foreach (var segment in Enumerable.Reverse(segments))
        {
            var copy = segment.DuplicateCurve();
            copy.Transform(Transform.Mirror(Plane.WorldYZ));
            copy.Reverse();
            mirrored.Add(copy);
        }

        return mirrored;
    }

    /// <summary>Joins ordered segments into one closed curve.</summary>
    private static Curve JoinClosed(List<Curve> segments)
    {
        if (segments.Count == 1)
        {
            return segments[0].DuplicateCurve();
        }

        var joined = Curve.JoinCurves(segments, 1e-6, true);

        if (joined.Length != 1 || !joined[0].IsClosed)
        {
            throw new InvalidOperationException("The gem outline is not closed.");
        }

        return joined[0].ToNurbsCurve();
    }
}
