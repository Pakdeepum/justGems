using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Line of beads with the directions that point out of the metal.</summary>
public sealed class BeadPath
{
    public CurveData curve { get; set; } = new();

    /// <summary>Directions at even distances along the curve.</summary>
    public List<double[]> normals { get; set; } = [];

    /// <summary>Edges of the decorated part that the line follows.</summary>
    public List<int> edges { get; set; } = [];

    /// <summary>Stores a curve and asks for the direction at even distances.</summary>
    public static BeadPath Create(Curve curve, Func<Point3d, Vector3d> normalAt, List<int>? edges = null)
    {
        var count = Math.Clamp((int)(curve.GetLength() / 0.3), 2, 400);
        var normals = Enumerable.Range(0, count + 1).Select(i =>
        {
            var normal = normalAt(curve.PointAtNormalizedLength(i / (double)count));
            normal.Unitize();

            return new[] { Math.Round(normal.X, 4), Math.Round(normal.Y, 4), Math.Round(normal.Z, 4) };
        }).ToList();

        return new BeadPath { curve = CurveData.From(curve), normals = normals, edges = edges ?? [] };
    }

    /// <summary>Returns the parts of the line that are outside of a solid.</summary>
    public List<BeadPath> CutOut(Brep solid)
    {
        const double shortest = 0.05;
        var line = curve.ToCurve();
        Rhino.Geometry.Intersect.Intersection.CurveBrep(line, solid, 1e-3, out _, out var points);
        var places = (points ?? []).Select(point =>
        {
            line.ClosestPoint(point, out var parameter);

            return parameter;
        }).ToList();
        bool IsOutside(Curve piece) => !solid.IsPointInside(piece.PointAtNormalizedLength(0.5), 1e-3, true);

        if (places.Count == 0)
        {
            return IsOutside(line) ? [this] : [];
        }

        var length = line.GetLength();

        return line.Split(places).Where(piece => piece.GetLength() > shortest && IsOutside(piece)).Select(piece => Create(piece, point =>
        {
            line.ClosestPoint(point, out var parameter);

            return NormalAt(parameter <= line.Domain.Min ? 0 : line.GetLength(new Interval(line.Domain.Min, parameter)) / length);
        }, edges)).ToList();
    }

    /// <summary>Direction at a share of the length.</summary>
    public Vector3d NormalAt(double share)
    {
        var place = Math.Clamp(share, 0, 1) * (normals.Count - 1);
        var index = Math.Min((int)place, normals.Count - 2);
        var ratio = place - index;
        Vector3d Read(int i) => new(normals[i][0], normals[i][1], normals[i][2]);
        var normal = Read(index) * (1 - ratio) + Read(index + 1) * ratio;
        normal.Unitize();

        return normal;
    }
}

/// <summary>Parameters of a row of small raised beads along lines.</summary>
public sealed class MilgrainSpec : JewelSpec
{
    public double beadSize { get; set; } = 0.3;

    /// <summary>How deep a bead sits in the metal.</summary>
    public double depth { get; set; } = 0.15;

    /// <summary>Distance between the middles of two beads.</summary>
    public double spacing { get; set; } = 0.3;

    public List<BeadPath> paths { get; set; } = [];

    /// <summary>Part id of the JustGems part the beads follow, or empty when they stand on their own.</summary>
    public Guid hostId { get; set; }

    /// <summary>Number of the solid inside the decorated part.</summary>
    public int hostMember { get; set; }

    /// <summary>Follows the rim of a ring or bezel instead of chosen edges.</summary>
    public bool followsRim { get; set; }

    /// <summary>Number of edges of the decorated solid, to notice when its edges are not the same any more.</summary>
    public int hostEdges { get; set; }

    /// <summary>Values and place of the decorated part when the lines were read.</summary>
    public string hostState { get; set; } = "";

    public override string LayerName() => "Milgrain";

    /// <summary>Builds one solid with all beads of each line.</summary>
    public override List<Brep> Build()
    {
        RequirePositive(beadSize, "Bead size");
        RequirePositive(spacing, "Spacing");

        if (!(depth > 0) || depth >= beadSize)
        {
            throw new ArgumentException("The bead depth must be more than 0 and less than the bead size.");
        }

        if (paths.Count == 0)
        {
            throw new ArgumentException("The beads need at least one line.");
        }

        const int mostBeads = 4000;
        var centers = CreateCenters();
        var total = centers.Sum(line => line.Count);

        if (total > mostBeads)
        {
            throw new ArgumentException($"These values give {total} beads. Use a larger spacing or fewer lines, with at most {mostBeads} beads.");
        }

        return centers.Where(line => line.Count > 0).Select(line =>
        {
            // The spheres are put in one object without joining them, because beads that touch have no common edge.
            var beads = new Brep();
            line.ForEach(center => beads.Append(new Sphere(center, beadSize / 2).ToBrep()));
            beads.Compact();

            return beads;
        }).ToList();
    }

    /// <summary>Places the beads at an even distance that ends exactly at the end of each line.</summary>
    private List<List<Point3d>> CreateCenters()
    {
        var taken = new Dictionary<(int, int, int), List<Point3d>>();
        var lines = new List<List<Point3d>>();

        foreach (var path in paths)
        {
            var curve = path.curve.ToCurve();
            var count = Math.Max(1, (int)Math.Round(curve.GetLength() / spacing));
            var line = new List<Point3d>();
            var last = curve.IsClosed ? count - 1 : count;
            var parameters = curve.DivideByCount(count, true);

            for (var i = 0; i <= last; i++)
            {
                var point = i < parameters.Length ? curve.PointAt(parameters[i]) : curve.PointAtEnd;
                var center = point + path.NormalAt(i / (double)count) * (beadSize / 2 - depth);

                if (IsFree(center))
                {
                    line.Add(center);
                }
            }

            lines.Add(line);
        }

        return lines;

        // Lines that meet share the bead in their corner.
        bool IsFree(Point3d center)
        {
            var cell = (X: (int)Math.Floor(center.X / beadSize), Y: (int)Math.Floor(center.Y / beadSize), Z: (int)Math.Floor(center.Z / beadSize));

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        if (taken.TryGetValue((cell.X + x, cell.Y + y, cell.Z + z), out var near) && near.Any(other => other.DistanceTo(center) < Math.Min(beadSize, spacing) * 0.7))
                        {
                            return false;
                        }
                    }
                }
            }

            if (!taken.TryGetValue(cell, out var list))
            {
                taken[cell] = list = [];
            }

            list.Add(center);

            return true;
        }
    }
}