using System.Text.Json.Serialization;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>How a gem is held.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GemHolding
{
    Prongs,
    FullBezel,
    HalfBezel
}

/// <summary>Parameters of a metal wall that holds one gem. A half bezel is open on two opposite sides.</summary>
public sealed class BezelSpec : JewelSpec
{
    public GemSpec gem { get; set; } = new();

    /// <summary>Metal outside of the gem.</summary>
    public double thickness { get; set; } = 0.6;

    /// <summary>How far the metal reaches over the edge of the gem.</summary>
    public double overlap { get; set; } = 0.3;

    public double above { get; set; } = 0.6;
    public double below { get; set; } = 2;

    /// <summary>Gap between the gem and the metal that is cut for it.</summary>
    public double clearance { get; set; }

    /// <summary>Opens the wall on two opposite sides.</summary>
    public bool isHalf { get; set; }

    /// <summary>Direction of the openings in degrees, measured from the width of the gem.</summary>
    public double openAngle { get; set; }

    public double openWidth { get; set; } = 3;

    /// <summary>Depth of the openings from the top of the wall. The wall stays closed below.</summary>
    public double openDepth { get; set; } = 1.5;

    public override string LayerName() => "Bezel";

    public override GemSpec? BaseGem() => gem;

    /// <summary>Starting values that suit the size of a gem.</summary>
    public static BezelSpec CreateFor(GemSpec gem, bool isHalf)
    {
        var shorter = Math.Min(gem.sizeX, gem.sizeY);
        var thickness = Math.Round(Math.Clamp(shorter * 0.12, 0.4, 1), 2);
        var overlap = Math.Round(Math.Clamp(shorter * 0.06, 0.1, 0.4), 2);

        // The lip has to end above the crown at the place where it covers the gem.
        var crownShare = Math.Min(1, overlap / (shorter * 0.22) * 1.4);
        var above = Math.Round((gem.flip ? gem.PavilionDepth() : gem.CrownHeight()) * crownShare + thickness * 0.35, 2);
        var isLong = gem.sizeY >= gem.sizeX;

        return new BezelSpec
        {
            gem = gem.Copy<GemSpec>(),
            thickness = thickness,
            overlap = overlap,
            above = above,
            below = Math.Round(gem.DepthBelow(), 2),
            isHalf = isHalf,
            openAngle = isLong ? 0 : 90,
            openWidth = Math.Round((isLong ? gem.sizeY : gem.sizeX) * 0.6, 2),
            openDepth = Math.Round(above + gem.DepthBelow() * 0.6, 2)
        };
    }

    /// <summary>Builds the wall. A half bezel that is open down to its foot has two solids.</summary>
    public override List<Brep> Build()
    {
        gem.RequireValid();
        RequirePositive(thickness, "Bezel thickness");
        RequirePositive(overlap, "Overlap");
        RequirePositive(above, "Height above the girdle");
        RequirePositive(below, "Height below the girdle");

        if (overlap > Math.Min(gem.sizeX, gem.sizeY) * 0.35)
        {
            throw new ArgumentException("The bezel covers too much of the gem. Use a smaller overlap.");
        }

        if (!double.IsFinite(clearance) || clearance < 0)
        {
            throw new ArgumentException("Gem clearance must be 0 or more.");
        }

        var girdle = GemOutline.Create(gem).curve;
        var outer = OutlineTools.Offset(girdle, thickness);
        var inner = OutlineTools.Offset(girdle, -overlap);
        outer.Transform(gem.LocalTransform());
        inner.Transform(gem.LocalTransform());
        var wall = OutlineTools.BuildBand(outer, inner, (above - below) / 2, above + below);
        var walls = SolidTools.CutGem(wall, gem.CreateCutter(clearance));

        return isHalf ? CutOpenings(walls) : walls;
    }

    /// <summary>Lines of beads on the outer rim at the top of the wall.</summary>
    public List<BeadPath> CreateRim()
    {
        var outer = OutlineTools.Offset(GemOutline.Create(gem).curve, thickness);
        outer.Transform(gem.LocalTransform());
        outer.Translate(0, 0, above);

        return Build().SelectMany(wall =>
        {
            var edges = wall.Edges.Where(edge =>
            {
                var middle = edge.PointAtNormalizedLength(0.5);
                outer.ClosestPoint(middle, out var parameter);

                return outer.PointAt(parameter).DistanceTo(middle) < 1e-2 && Math.Abs(edge.PointAtStart.Z - edge.PointAtEnd.Z) < 1e-3;
            });

            return EdgeTools.CreatePaths(wall, edges.Select(edge => edge.EdgeIndex));
        }).ToList();
    }

    /// <summary>Removes the metal on two opposite sides.</summary>
    private List<Brep> CutOpenings(List<Brep> walls)
    {
        RequirePositive(openWidth, "Opening width");
        RequirePositive(openDepth, "Opening depth");
        var reach = gem.sizeX + gem.sizeY + thickness * 4;
        var plane = Plane.WorldXY;
        plane.Rotate(Rhino.RhinoMath.ToRadians(openAngle + gem.angle), Vector3d.ZAxis);

        // The cut ends outside of the wall when the opening goes all the way down.
        var bottom = openDepth >= above + below - 1e-3 ? -below - 1 : above - openDepth;
        var slab = new Box(plane, new Interval(-reach, reach), new Interval(-openWidth / 2, openWidth / 2), new Interval(bottom, above + 1)).ToBrep();
        var pieces = SolidTools.Subtract(walls, [slab]);

        if (pieces.Count == 0)
        {
            throw new ArgumentException("The openings remove the whole bezel. Use a smaller opening width.");
        }

        return pieces;
    }
}