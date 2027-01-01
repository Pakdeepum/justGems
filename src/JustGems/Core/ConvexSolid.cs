using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Facet plane. Material is kept where normal · point is not greater than offset.</summary>
public readonly record struct Facet(Vector3d normal, double offset)
{
    /// <summary>Plane through three points with the origin on the inner side.</summary>
    public static Facet? Through(Point3d a, Point3d b, Point3d c)
    {
        var normal = Vector3d.CrossProduct(b - a, c - a);

        if (!normal.Unitize())
        {
            return null;
        }

        var offset = normal * (Vector3d)a;

        return offset < 0 ? new Facet(-normal, -offset) : new Facet(normal, offset);
    }
}

/// <summary>Convex polyhedron that is cut facet by facet, the same way a gem is ground.</summary>
public sealed class ConvexSolid
{
    private const double epsilon = 1e-7;

    private List<List<Point3d>> faces = [];

    /// <summary>Starts from a cube that is larger than the gem.</summary>
    public ConvexSolid(double halfSize)
    {
        var box = new Box(Plane.WorldXY, new Interval(-halfSize, halfSize), new Interval(-halfSize, halfSize), new Interval(-halfSize, halfSize));
        var c = box.GetCorners();
        faces.Add([c[0], c[3], c[2], c[1]]);
        faces.Add([c[4], c[5], c[6], c[7]]);
        faces.Add([c[0], c[1], c[5], c[4]]);
        faces.Add([c[1], c[2], c[6], c[5]]);
        faces.Add([c[2], c[3], c[7], c[6]]);
        faces.Add([c[3], c[0], c[4], c[7]]);
    }

    /// <summary>Removes everything outside of a facet plane and closes the cut with a new face.</summary>
    public void Cut(Facet? facet)
    {
        if (facet is not { } plane || !faces.Any(face => face.Any(p => Distance(plane, p) > epsilon)))
        {
            return;
        }

        var kept = new List<List<Point3d>>();
        var rim = new List<Point3d>();

        foreach (var face in faces)
        {
            var clipped = ClipFace(face, plane);

            if (clipped.Count < 3)
            {
                continue;
            }

            kept.Add(clipped);
            clipped.Where(p => Math.Abs(Distance(plane, p)) <= epsilon * 2).ToList().ForEach(p => AddUnique(rim, p));
        }

        if (rim.Count >= 3)
        {
            kept.Add(SortAround(rim, plane.normal));
        }

        faces = kept;
    }

    /// <summary>Removes the faces that lie on X = 0 and adds the mirrored half.</summary>
    public void MirrorAcrossX()
    {
        var half = faces.Where(face => face.Any(p => Math.Abs(p.X) > epsilon * 10)).ToList();
        var mirrored = half.Select(face => Enumerable.Reverse(face).Select(p => new Point3d(-p.X, p.Y, p.Z)).ToList());
        faces = [.. half, .. mirrored];
    }

    /// <summary>
    /// Stretches the solid to the exact size. The parts above and below the girdle are scaled separately,
    /// which keeps every facet flat because only vertical faces cross the girdle plane.
    /// </summary>
    public void Fit(double sizeX, double sizeY, double above, double below)
    {
        var box = new BoundingBox(faces.SelectMany(face => face));
        Point3d Map(Point3d p)
        {
            return new Point3d(
                (p.X - box.Center.X) * sizeX / (box.Max.X - box.Min.X),
                (p.Y - box.Center.Y) * sizeY / (box.Max.Y - box.Min.Y),
                p.Z > 0 ? p.Z * above / box.Max.Z : p.Z * below / -box.Min.Z);
        }

        faces = faces.Select(face => face.Select(Map).ToList()).ToList();
    }

    /// <summary>Joins the facets into one closed polysurface.</summary>
    public Brep ToBrep()
    {
        var parts = new List<Brep>();

        foreach (var face in faces)
        {
            var polyline = new Polyline(face) { face[0] };
            Plane.FitPlaneToPoints(face, out var plane);
            var part = Brep.CreateTrimmedPlane(plane, polyline.ToPolylineCurve());

            if (part is not null)
            {
                parts.Add(part);
            }
        }

        var joined = Brep.JoinBreps(parts, 1e-4);

        if (joined is null || joined.Length != 1)
        {
            throw new InvalidOperationException("The gem facets could not be joined.");
        }

        var brep = joined[0];
        brep.MergeCoplanarFaces(1e-5, 1e-4);

        if (brep.SolidOrientation == BrepSolidOrientation.Inward)
        {
            brep.Flip();
        }

        return brep;
    }

    /// <summary>Signed distance, positive on the side that is removed.</summary>
    private static double Distance(Facet facet, Point3d point)
    {
        return facet.normal * (Vector3d)point - facet.offset;
    }

    /// <summary>Clips one polygon. Points that already lie on the plane are kept as they are.</summary>
    private static List<Point3d> ClipFace(List<Point3d> face, Facet facet)
    {
        var result = new List<Point3d>();

        for (var i = 0; i < face.Count; i++)
        {
            var current = face[i];
            var next = face[(i + 1) % face.Count];
            var currentDistance = Distance(facet, current);
            var nextDistance = Distance(facet, next);

            if (currentDistance <= epsilon)
            {
                AddUnique(result, current);
            }

            var crosses = (currentDistance > epsilon && nextDistance < -epsilon) || (currentDistance < -epsilon && nextDistance > epsilon);

            if (crosses)
            {
                AddUnique(result, current + (next - current) * (currentDistance / (currentDistance - nextDistance)));
            }
        }

        // A face that only touches the plane along an edge or a corner is gone.
        return result.All(p => Math.Abs(Distance(facet, p)) <= epsilon * 2) ? [] : result;
    }

    /// <summary>Adds a point unless the same point is already there.</summary>
    private static void AddUnique(List<Point3d> points, Point3d point)
    {
        if (!points.Any(p => p.DistanceTo(point) < epsilon * 10))
        {
            points.Add(point);
        }
    }

    /// <summary>Orders the points of a convex face around its center.</summary>
    private static List<Point3d> SortAround(List<Point3d> points, Vector3d normal)
    {
        var center = points.Aggregate(Point3d.Origin, (sum, p) => sum + p) / points.Count;
        var plane = new Plane(center, normal);

        return points.OrderBy(p => Math.Atan2((p - center) * plane.YAxis, (p - center) * plane.XAxis)).ToList();
    }
}
