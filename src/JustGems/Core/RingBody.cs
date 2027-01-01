using Rhino;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Moves the surfaces of a ring inward. Negative values move them outward.</summary>
/// <param name="outer">Outside surface.</param>
/// <param name="side">Side walls.</param>
/// <param name="inner">Finger hole, where a positive value makes the hole larger.</param>
public readonly record struct BodyInset(double outer, double side, double inner);

/// <summary>Builds the plain metal of a ring, before gems and patterns are cut out of it.</summary>
public sealed class RingBody(RingSpec ring, BodyInset inset = default)
{
    private const int sections = 32;

    /// <summary>The shoulders start slightly inside of the band, so the solids cross each other.</summary>
    private const double sink = 0.05;

    /// <summary>Builds the band with its shoulders.</summary>
    public Brep Build()
    {
        var isUniform = Math.Abs(ring.widthTop - ring.widthBottom) < 1e-6 && Math.Abs(ring.thicknessTop - ring.thicknessBottom) < 1e-6;
        var band = SolidTools.FaceOutward(isUniform ? BuildUniform() : BuildVariable());

        return ring.hasShoulders ? AddShoulders(band) : band;
    }

    /// <summary>Revolves one section, which gives an exact inside circle.</summary>
    private Brep BuildUniform()
    {
        var faces = new List<Brep>();
        var cut = RhinoMath.ToRadians(ring.opening);

        foreach (var curve in CreateSection(cut / 2))
        {
            var surface = RevSurface.Create(curve, new Line(Point3d.Origin, Vector3d.YAxis, 1), 0, Math.PI * 2 - cut);
            faces.Add(Brep.CreateFromRevSurface(surface, false, false));
        }

        return CloseEnds(faces);
    }

    /// <summary>Lofts sections around the finger so the width and thickness change smoothly from top to bottom.</summary>
    private Brep BuildVariable()
    {
        var isOpen = ring.opening > 0;
        var cut = RhinoMath.ToRadians(ring.opening);
        var rings = Enumerable.Range(0, isOpen ? sections + 1 : sections).Select(i => CreateSection(cut / 2 + (Math.PI * 2 - cut) * i / sections)).ToList();
        var faces = new List<Brep>();

        for (var edge = 0; edge < rings[0].Count; edge++)
        {
            var index = edge;
            var loft = Brep.CreateFromLoft(rings.Select(section => section[index]), Point3d.Unset, Point3d.Unset, LoftType.Normal, !isOpen);

            if (loft is null || loft.Length != 1)
            {
                throw new InvalidOperationException("The ring surface could not be lofted.");
            }

            faces.Add(loft[0]);
        }

        return CloseEnds(faces);
    }

    /// <summary>Joins the faces and closes the ends of a band that is cut open.</summary>
    private Brep CloseEnds(List<Brep> faces)
    {
        if (ring.opening <= 0)
        {
            return SolidTools.JoinSolid(faces, "ring");
        }

        var joined = Brep.JoinBreps(faces, 1e-3);
        var closed = joined?.Length == 1 ? joined[0].CapPlanarHoles(1e-3) : null;

        return SolidTools.JoinSolid([closed ?? throw new InvalidOperationException("The ends of the ring could not be closed.")], "ring");
    }

    /// <summary>Creates the edges of the section at an angle from the top: inside, side, outside, side.</summary>
    private List<Curve> CreateSection(double angle)
    {
        var half = ring.WidthAt(angle) / 2 - inset.side;
        var thickness = ring.ThicknessAt(angle) - inset.outer;
        var inside = ring.InsideDiameter() / 2;
        var outward = new Vector3d(Math.Sin(angle), 0, Math.Cos(angle));
        var wall = ring.WallAt(angle) - inset.outer;
        Point3d At(double radius, double along)
        {
            return Point3d.Origin + outward * radius + Vector3d.YAxis * along;
        }

        var innerLeft = At(inside + inset.inner, -half);
        var innerRight = At(inside + inset.inner, half);
        var outerLeft = At(inside + wall, -half);
        var outerRight = At(inside + wall, half);
        Curve outside = ring.profile == RingProfile.HalfRound
            ? new Arc(outerRight, At(inside + thickness, 0), outerLeft).ToNurbsCurve()
            : new LineCurve(outerRight, outerLeft);

        return [new LineCurve(innerLeft, innerRight), new LineCurve(innerRight, outerRight), outside, new LineCurve(outerLeft, innerLeft)];
    }

    /// <summary>Joins both shoulders to the band.</summary>
    private Brep AddShoulders(Brep band)
    {
        var right = BuildShoulder();
        var left = right.DuplicateBrep();
        left.Transform(Transform.Mirror(Plane.WorldYZ));
        right = EndAtSetting(right);
        left = EndAtSetting(SolidTools.FaceOutward(left));

        foreach (var tolerance in new[] { 1e-3, 1e-4, 1e-2 })
        {
            var united = Brep.CreateBooleanUnion([band, right, left], tolerance);

            if (united is { Length: 1 } && united[0].IsValid && united[0].IsSolid)
            {
                return SolidTools.FaceOutward(united[0]);
            }
        }

        throw new InvalidOperationException("The shoulders did not join the band. Try another shoulder height, width or thickness.");
    }

    /// <summary>Cuts a shoulder along the outline around the gem.</summary>
    private Brep EndAtSetting(Brep shoulder)
    {
        if (ring.shoulderStop is null)
        {
            return shoulder;
        }

        var outline = ring.shoulderStop.ToCurve();

        if (Math.Abs(inset.inner) > 1e-6)
        {
            outline = OutlineTools.Offset(outline, inset.inner);
        }

        var column = Extrude(outline, Vector3d.ZAxis * (ring.OutsideRadius() + ring.shoulderRise + 10));

        return SolidTools.Subtract([shoulder], [column]).MaxBy(piece => Math.Abs(piece.GetVolume()))!;
    }

    /// <summary>
    /// Builds the right shoulder. It leaves the band as a straight slab that touches the band, and its outline in the top view
    /// widens and splits into two arms.
    /// </summary>
    private Brep BuildShoulder()
    {
        var top = new Point3d(ring.shoulderReach, 0, ring.OutsideRadius() + ring.shoulderRise);
        var distance = Math.Sqrt(top.X * top.X + top.Z * top.Z);
        var start = Math.Atan2(top.X, top.Z);

        // The band can change its thickness, so the touching point is refined.
        for (var i = 0; i < 6; i++)
        {
            var radius = ring.InsideDiameter() / 2 + ring.ThicknessAt(start) - sink;

            if (distance <= radius + 0.1)
            {
                throw new ArgumentException("The shoulders must end above the band. Use a larger shoulder rise.");
            }

            start = Math.Atan2(top.X, top.Z) + Math.Acos(radius / distance);
        }

        if (start > Math.PI * 0.55)
        {
            throw new ArgumentException("The shoulders start too far down the band. Use a smaller shoulder rise.");
        }

        var outward = new Vector3d(Math.Sin(start), 0, Math.Cos(start));
        var foot = Point3d.Origin + outward * (ring.InsideDiameter() / 2 + ring.ThicknessAt(start) - sink);
        var along = top - foot;
        along.Unitize();
        var thickness = Math.Min(ring.shoulderThickness, ring.ThicknessAt(start) - sink - 0.1);

        // The inside of the slab grows when the outside stays, so a pattern on the sides never ends in the same plane.
        var high = -outward * inset.outer;
        var low = -outward * (thickness + Math.Min(0, inset.inner) * -1);
        var end = top + along * (thickness + 1.5);
        var slabOutline = new Polyline([foot + high, end + high, end + low, foot + low, foot + high]).ToPolylineCurve();
        var depth = ring.shoulderSpread + 3;
        slabOutline.Translate(0, -depth, 0);
        var slab = Extrude(slabOutline, Vector3d.YAxis * (depth * 2));
        var plan = CreatePlan(foot.X + 0.1, ring.WidthAt(start) / 2 - sink - inset.side);
        var column = Extrude(plan, Vector3d.ZAxis * (distance + 5));

        foreach (var tolerance in new[] { 1e-3, 1e-4, 1e-2 })
        {
            var pieces = Brep.CreateBooleanIntersection([slab], [column], tolerance);

            if (pieces is { Length: 1 } && pieces[0].IsValid && pieces[0].IsSolid)
            {
                return SolidTools.FaceOutward(pieces[0]);
            }
        }

        throw new InvalidOperationException("The shoulders could not be built. Try another spread or arm width.");
    }

    /// <summary>Outline of the right shoulder in the top view, with the split between the two arms.</summary>
    private Curve CreatePlan(double baseX, double baseHalf)
    {
        var headX = ring.shoulderReach;
        var length = baseX - headX;

        if (length < 1)
        {
            throw new ArgumentException("There is no room for shoulders. Use a larger shoulder rise or a smaller reach.");
        }

        var spread = ring.shoulderSpread - inset.side;

        // The split gets smaller with the same step, so a pattern does not cut into it.
        var notch = ring.shoulderSpread - ring.shoulderWidth + Math.Min(0, inset.inner);
        var outline = new List<Curve> { Bend(baseX, baseHalf, headX, spread, 1) };

        if (notch > 0.1)
        {
            var splitX = headX + length * Math.Clamp(ring.shoulderSplit, 0.1, 0.85) + Math.Min(0, inset.inner);
            var inner = new BezierCurve([new Point3d(splitX, 0, 0), new Point3d(splitX - (splitX - headX) * 0.4, notch * 0.25, 0), new Point3d(headX + (splitX - headX) * 0.25, notch * 0.8, 0), new Point3d(headX, notch, 0)]).ToNurbsCurve();
            outline.Add(new LineCurve(new Point3d(headX, spread, 0), new Point3d(headX, notch, 0)));
            outline.Add(inner);
            var mirrored = inner.DuplicateCurve();
            mirrored.Transform(Transform.Mirror(Plane.WorldZX));
            outline.Add(mirrored);
            outline.Add(new LineCurve(new Point3d(headX, -notch, 0), new Point3d(headX, -spread, 0)));
        }
        else
        {
            outline.Add(new LineCurve(new Point3d(headX, spread, 0), new Point3d(headX, -spread, 0)));
        }

        outline.Add(Bend(baseX, baseHalf, headX, spread, -1));
        outline.Add(new LineCurve(new Point3d(baseX, -baseHalf, 0), new Point3d(baseX, baseHalf, 0)));
        var joined = Curve.JoinCurves(outline, 1e-3);

        return joined.Length == 1 && joined[0].IsClosed ? joined[0] : throw new InvalidOperationException("The outline of the shoulders did not close.");
    }

    /// <summary>Outer edge of a shoulder, level with the band at its start.</summary>
    private static Curve Bend(double baseX, double baseHalf, double headX, double spread, int side)
    {
        var length = baseX - headX;
        Point3d At(double x, double y) => new(x, y * side, 0);

        return new BezierCurve([At(baseX, baseHalf), At(baseX - length * 0.5, baseHalf), At(headX + length * 0.3, baseHalf + (spread - baseHalf) * 0.5), At(headX, spread)]).ToNurbsCurve();
    }

    /// <summary>Extrudes a closed flat curve to a solid.</summary>
    private static Brep Extrude(Curve outline, Vector3d direction)
    {
        var flat = Brep.CreatePlanarBreps([outline], 1e-3);
        var solid = flat is { Length: 1 } ? flat[0].Faces[0].CreateExtrusion(new LineCurve(Point3d.Origin, Point3d.Origin + direction), true) : null;

        return solid is { IsSolid: true } ? SolidTools.FaceOutward(solid) : throw new InvalidOperationException("The shoulder outline is not usable. Try another spread or arm width.");
    }

    /// <summary>Edges where the outside of the ring meets its sides, for a line of beads.</summary>
    public static List<int> FindRimEdges(RingSpec ring, Brep body)
    {
        var lowest = ring.InsideDiameter() / 2 + 0.2;
        var found = new List<int>();
        var stop = ring.hasShoulders ? ring.shoulderStop?.ToCurve() : null;

        foreach (var edge in body.Edges.Where(edge => edge.AdjacentFaces().Length == 2))
        {
            var middle = edge.PointAtNormalizedLength(0.5);

            // The ends of the shoulders are inside of the setting.
            if (stop is not null && stop.ClosestPoint(new Point3d(middle.X, middle.Y, 0), out _, 1e-2))
            {
                continue;
            }
            var outward = new Vector3d(middle.X, 0, middle.Z);
            var radius = outward.Length;
            outward.Unitize();
            var normals = EdgeTools.NormalsAt(body, edge, middle);
            var (wall, face) = Math.Abs(normals[0].Y) > Math.Abs(normals[1].Y) ? (normals[0], normals[1]) : (normals[1], normals[0]);

            if (radius > lowest && edge.GetLength() > 0.5 && Math.Abs(wall.Y) > 0.5 && Math.Abs(face.Y) < 0.45 + (ring.profile == RingProfile.HalfRound ? 0.5 : 0) && face * outward > 0.25)
            {
                found.Add(edge.EdgeIndex);
            }
        }

        return found;
    }
}