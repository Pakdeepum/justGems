using System.Text.Json.Serialization;
using Rhino;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Shape of the prong top.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProngCap
{
    Round,
    Flat
}

/// <summary>Parameters of the prongs around one gem.</summary>
public sealed class ProngSpec : JewelSpec
{
    public GemSpec gem { get; set; } = new();
    public List<double> angles { get; set; } = [45, 135, 225, 315];
    public double diameter { get; set; } = 0.8;
    public double above { get; set; } = 0.6;
    public double below { get; set; } = 2;
    public double depth { get; set; } = 0.25;
    public double taper { get; set; }
    public ProngCap cap { get; set; } = ProngCap.Round;

    /// <summary>Rail the prongs bend into: -1 for none, 0 for the base rail, 1 for the top rail and so on.</summary>
    public int connectTo { get; set; } = noRail;

    /// <summary>Distance from the girdle down to where the bend starts. Zero picks a place by itself.</summary>
    public double bendStart { get; set; }

    /// <summary>Copy of the rails the prongs are connected to.</summary>
    public RailSpec? rails { get; set; }

    /// <summary>Part id of the connected rails in the document.</summary>
    public Guid railId { get; set; }

    /// <summary>How far the connected rails were moved away from the gem, as X, Y and Z.</summary>
    public double[] railShift { get; set; } = [0, 0, 0];

    /// <summary>Lets a prong of a neighboring gem replace one of these prongs.</summary>
    public bool share { get; set; } = true;

    /// <summary>Angles without a prong, because a neighbor holds the gem there.</summary>
    public List<double> hiddenAngles { get; set; } = [];

    /// <summary>Prongs that moved to hold two gems or to clear a neighbor, as angle, X and Y.</summary>
    public List<double[]> sharedShifts { get; set; } = [];

    public const int noRail = -1;

    /// <summary>Smallest bend radius, as a multiple of the prong radius.</summary>
    private const double tightestBend = 1.05;

    public override string LayerName() => "Prongs";

    public override GemSpec? BaseGem() => gem;

    /// <summary>Starting values that suit the size and shape of a gem.</summary>
    public static ProngSpec CreateFor(GemSpec gem)
    {
        var diameter = Math.Round(Math.Clamp(Math.Min(gem.sizeX, gem.sizeY) * 0.15, 0.4, 1.2), 2);

        return new ProngSpec
        {
            gem = gem.Copy<GemSpec>(),
            angles = DefaultAngles(gem),
            diameter = diameter,
            above = Math.Round(gem.CrownHeight() * 0.8, 2),
            below = Math.Round(gem.PavilionDepth(), 2),
            depth = Math.Round(diameter * 0.3, 2)
        };
    }

    /// <summary>Prong angles that protect the tips and corners of each shape.</summary>
    public static List<double> DefaultAngles(GemSpec gem)
    {
        switch (gem.shape)
        {
            case GemShape.Marquise:
                return [0, 90, 180, 270];

            case GemShape.Trilliant:
                return GemOutline.CreateTipAngles(gem);

            case GemShape.Pear:
                return [90, 215, 325];

            case GemShape.HeartShape:
                return [50, 130, 270];

            default:
                var corner = RhinoMath.ToDegrees(Math.Atan2(gem.sizeY, gem.sizeX));

                // The lower corners of a tapered baguette sit closer together.
                var lower = gem.shape == GemShape.TaperedBaguette ? RhinoMath.ToDegrees(Math.Atan2(gem.sizeY, gem.sizeX * 0.6)) : corner;

                return new[] { corner, 180 - corner, 180 + lower, 360 - lower }.Select(angle => Math.Round(angle, 2)).ToList();
        }
    }

    /// <summary>Spreads prongs evenly, starting half a step from +X.</summary>
    public static List<double> EvenAngles(int count)
    {
        return Enumerable.Range(0, count).Select(i => Math.Round(360.0 / count * (i + 0.5), 2)).ToList();
    }

    /// <summary>Builds one solid per prong.</summary>
    public override List<Brep> Build()
    {
        gem.RequireValid();
        RequirePositive(diameter, "Prong diameter");

        if (connectTo == noRail)
        {
            RequirePositive(above + below, "Prong length");
        }

        if (angles.Count == 0)
        {
            throw new ArgumentException("At least one prong angle is needed.");
        }

        if (taper is < 0 or > 0.9)
        {
            throw new ArgumentException("Prong taper must be between 0 and 0.9.");
        }

        var outline = GemOutline.Create(gem);
        var local = gem.LocalTransform();

        if (connectTo != noRail)
        {
            return BuildConnected(outline, local, VisibleAngles());
        }

        var prong = BuildProng();
        return VisibleAngles().Select(angle => PlaceProng(prong, PositionOf(outline, angle, local))).ToList();
    }

    /// <summary>Center of every prong at the height of the girdle, with the hidden ones included.</summary>
    public List<Point3d> CentersAtGirdle()
    {
        var outline = GemOutline.Create(gem);

        return angles.Select(angle => PositionOf(outline, angle, gem.LocalTransform())).ToList();
    }

    /// <summary>Center of one prong at the height of the girdle, moved when it also holds a neighbor.</summary>
    private Point3d PositionOf(GemOutline outline, double angle, Transform local)
    {
        var position = FindPosition(outline.StationAtAngle(angle), local);
        var shift = sharedShifts.FirstOrDefault(item => item[0] == angle);

        return shift is null ? position : position + new Vector3d(shift[1], shift[2], 0);
    }

    /// <summary>Center a prong would have at another angle, at the height of the girdle.</summary>
    internal Point3d CenterAt(double angle)
    {
        return FindPosition(GemOutline.Create(gem).StationAtAngle(angle), gem.LocalTransform());
    }

    /// <summary>Angles that get a prong.</summary>
    private List<double> VisibleAngles()
    {
        return angles.Where(angle => !hiddenAngles.Contains(angle)).ToList();
    }

    /// <summary>Builds a prong on the Z axis. The taper narrows its foot.</summary>
    private Brep BuildProng()
    {
        var radius = diameter / 2;
        var foot = radius * (1 - taper);
        var top = new Point3d(0, 0, above);
        var profile = new PolyCurve();
        profile.Append(new Line(new Point3d(0, 0, -below), new Point3d(foot, 0, -below)));

        if (cap == ProngCap.Flat)
        {
            var edge = new Point3d(radius, 0, above);
            profile.Append(new Line(new Point3d(foot, 0, -below), edge));
            profile.Append(new Line(edge, top));

            return SolidTools.Revolve(profile);
        }

        // The round top is a half sphere, so the straight part ends one radius below the top.
        if (above + below <= radius)
        {
            throw new ArgumentException("The prong is too short for a round cap.");
        }

        var shoulder = new Point3d(radius, 0, above - radius);
        profile.Append(new Line(new Point3d(foot, 0, -below), shoulder));
        profile.Append(new Arc(shoulder, Vector3d.ZAxis, top));

        return SolidTools.Revolve(profile);
    }

    /// <summary>Moves a prong next to the girdle so it overlaps the gem by the depth.</summary>
    private static Brep PlaceProng(Brep prong, Point3d position)
    {
        var copy = prong.DuplicateBrep();
        copy.Translate((Vector3d)position);

        return copy;
    }

    /// <summary>Center of a prong at the height of the girdle.</summary>
    private Point3d FindPosition(Station station, Transform local)
    {
        var distance = diameter / 2 - depth;
        var position = new Point3d(station.point.X + station.normal.X * distance, station.point.Y + station.normal.Y * distance, 0);
        position.Transform(local);

        return position;
    }

    /// <summary>Builds prongs that run down straight and then bend into a rail.</summary>
    private List<Brep> BuildConnected(GemOutline outline, Transform local, List<double> visible)
    {
        if (rails is null)
        {
            throw new ArgumentException("There are no rails to connect to. Add gallery rails to this gem first.");
        }

        // The stored copy can be older than the gem, so the gem of the prongs is used.
        var carrier = rails.Copy<RailSpec>();
        carrier.gem = gem.Copy<GemSpec>();
        var target = carrier.TargetOf(connectTo, diameter / 2);
        var shift = new Vector3d(railShift[0], railShift[1], railShift[2]);
        var center = target.center.DuplicateCurve();
        center.Translate(shift.X, shift.Y, 0);
        var endHeight = target.height + shift.Z;
        var heights = new List<double> { -bendStart };

        // The first choice starts below the rails it has to pass. The others give a tight bend more room.
        if (bendStart <= 0)
        {
            var lowestRail = carrier.LowestRailAbove(target.top) + shift.Z;
            heights = [Math.Max(Math.Min(lowestRail, endHeight * 0.35), endHeight * 0.6), endHeight * 0.7, endHeight * 0.8];
            heights.AddRange(Enumerable.Range(2, 12).Select(i => endHeight + diameter * 0.25 * i));
        }

        var body = gem.Build()[0];

        return visible.Select(angle => BuildBentProng(PositionOf(outline, angle, local), center, heights, endHeight, body)).ToList();
    }

    /// <summary>Builds one prong that ends inside a rail.</summary>
    private Brep BuildBentProng(Point3d position, Curve center, List<double> heights, double endHeight, Brep body)
    {
        var radius = diameter / 2;
        var shoulder = cap == ProngCap.Round ? above - radius : above;
        center.ClosestPoint(position, out var parameter);
        var end = center.PointAt(parameter);
        end.Z = endHeight;
        var start = new Point3d(position.X, position.Y, shoulder);
        var bend = FindBend(start, end, heights, body, out var isInGem);
        var path = new PolyCurve();
        path.Append(new LineCurve(start, bend.PointAtStart));
        path.Append(bend);
        var domain = path.Domain;
        var pipe = Brep.CreatePipe(path, [domain.Min, path.SegmentDomain(0).Max, domain.Max], [radius, radius, radius * (1 - taper)], false, PipeCapMode.None, false, 1e-4, 1e-3);

        if (pipe is null || pipe.Length != 1)
        {
            throw new InvalidOperationException("The prong could not bend into the rail. Try another bend start or a smaller diameter.");
        }

        var faces = new List<Brep> { pipe[0] };

        if (cap == ProngCap.Round)
        {
            var arc = new ArcCurve(new Arc(start + Vector3d.XAxis * radius, Vector3d.ZAxis, start + Vector3d.ZAxis * radius));
            faces.Add(Brep.CreateFromRevSurface(RevSurface.Create(arc, new Line(start, Vector3d.ZAxis, 1)), false, false));
        }

        var joined = Brep.JoinBreps(faces, 1e-3);

        if (joined is null || joined.Length != 1)
        {
            throw new InvalidOperationException("The prong top did not join the prong.");
        }

        var solid = joined[0].CapPlanarHoles(1e-3) ?? joined[0];

        var prong = SolidTools.JoinSolid([solid], "prong");

        // Where the bend has no way around the gem, the gem is cut out of the prong.
        return isInGem ? SolidTools.CutGem(prong, body).MaxBy(piece => Math.Abs(piece.GetVolume()))! : prong;
    }

    /// <summary>Picks the first bend that stays out of the gem, or the one that enters it the least.</summary>
    private Curve FindBend(Point3d start, Point3d end, List<double> heights, Brep body, out bool isInGem)
    {
        const double allowed = 0.02;
        Curve? best = null;
        var leastExcess = double.MaxValue;

        foreach (var height in heights.Where(height => height < start.Z - 1e-3 && height > end.Z + 1e-3))
        {
            var bendStartPoint = new Point3d(start.X, start.Y, height);

            foreach (var curve in new[] { CreateEllipseBend(bendStartPoint, end), CreateArcBend(bendStartPoint, end) })
            {
                if (curve is null)
                {
                    continue;
                }

                var excess = MeasureExcess(curve, start, body);

                if (excess < leastExcess)
                {
                    best = curve;
                    leastExcess = excess;
                }

                if (excess <= allowed)
                {
                    isInGem = false;

                    return curve;
                }
            }
        }

        isInGem = true;

        return best ?? throw new ArgumentException("There is no room to bend the prong into this rail. Try another bend start, a smaller diameter or a lower rail.");
    }

    /// <summary>Returns how much deeper a bend goes into the gem than a straight prong does at the same height.</summary>
    private double MeasureExcess(Curve curve, Point3d start, Brep body)
    {
        double DepthAt(Point3d point)
        {
            var gap = point.DistanceTo(body.ClosestPoint(point));

            return Math.Max(0, diameter / 2 + (body.IsPointInside(point, 1e-6, false) ? gap : -gap));
        }

        return curve.DivideByCount(16, true).Select(curve.PointAt).Max(point => DepthAt(point) - DepthAt(new Point3d(start.X, start.Y, point.Z)));
    }

    /// <summary>Quarter of an ellipse that enters the rail level, or null when it is too tight for the prong.</summary>
    private Curve? CreateEllipseBend(Point3d start, Point3d end)
    {
        const double pull = 0.5523;
        var inward = new Vector3d(end.X - start.X, end.Y - start.Y, 0);
        var reach = inward.Length;
        var drop = start.Z - end.Z;

        if (Math.Min(reach * reach / drop, drop * drop / Math.Max(reach, 1e-9)) < diameter / 2 * tightestBend)
        {
            return null;
        }

        return new BezierCurve([start, start - Vector3d.ZAxis * (drop * pull), end - inward * pull, end]).ToNurbsCurve();
    }

    /// <summary>
    /// Arc that leaves the straight part smoothly and ends in the rail. A wide reach gets a level line after the arc.
    /// Returns null when the arc is too tight for the prong.
    /// </summary>
    private Curve? CreateArcBend(Point3d start, Point3d end)
    {
        var inward = new Vector3d(end.X - start.X, end.Y - start.Y, 0);
        var reach = inward.Length;
        var drop = start.Z - end.Z;

        if (reach < 1e-3)
        {
            return new LineCurve(start, end);
        }

        if (Math.Min(drop, (reach * reach + drop * drop) / (2 * reach)) < diameter / 2 * tightestBend && reach > drop * 0.2)
        {
            return null;
        }

        if (reach <= drop * 1.001)
        {
            return new ArcCurve(new Arc(start, -Vector3d.ZAxis, end));
        }

        inward.Unitize();
        var corner = start + inward * drop - Vector3d.ZAxis * drop;
        var path = new PolyCurve();
        path.Append(new ArcCurve(new Arc(start, -Vector3d.ZAxis, corner)));
        path.Append(new LineCurve(corner, end));

        return path;
    }
}
