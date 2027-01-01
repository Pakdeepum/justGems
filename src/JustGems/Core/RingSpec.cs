using System.Text.Json.Serialization;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>How the ring size is given.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RingSizeSystem
{
    US,
    Millimeters
}

/// <summary>Cross-section of the ring.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RingProfile
{
    Flat,
    HalfRound
}

/// <summary>Converts ring sizes to the inside diameter.</summary>
public static class RingSize
{
    private const double usBase = 36.5367;
    private const double usStep = 2.5535;

    /// <summary>Returns the inside diameter in millimeters.</summary>
    public static double ToDiameter(RingSizeSystem system, double size)
    {
        return system == RingSizeSystem.US ? (usBase + usStep * size) / Math.PI : size;
    }

    /// <summary>Returns the size that gives an inside diameter.</summary>
    public static double FromDiameter(RingSizeSystem system, double diameter)
    {
        return system == RingSizeSystem.US ? (diameter * Math.PI - usBase) / usStep : diameter;
    }
}

/// <summary>Parameters of a solid ring. The finger runs along Y and the top of the ring faces +Z.</summary>
public sealed class RingSpec : JewelSpec
{
    public RingSizeSystem system { get; set; } = RingSizeSystem.US;
    public double size { get; set; } = 7;
    public double widthTop { get; set; } = 3;
    public double widthBottom { get; set; } = 3;
    public double thicknessTop { get; set; } = 1.8;
    public double thicknessBottom { get; set; } = 1.8;
    public RingProfile profile { get; set; } = RingProfile.HalfRound;

    /// <summary>Angle in degrees that is cut out of the top of the band. Zero gives a full circle.</summary>
    public double opening { get; set; }

    /// <summary>Keeps the opening as wide as the gems on the ring.</summary>
    public bool openingFollowsGems { get; set; }

    /// <summary>Adds shoulders that rise from the band to the setting and split into two arms.</summary>
    public bool hasShoulders { get; set; }

    /// <summary>Keeps the shoulders fitted to the gem in the middle.</summary>
    public bool shouldersFollowGem { get; set; } = true;

    /// <summary>Distance from the middle of the ring to the end of the shoulders.</summary>
    public double shoulderReach { get; set; } = 3;

    /// <summary>Height of the shoulders above the top of the band.</summary>
    public double shoulderRise { get; set; } = 2.5;

    /// <summary>Distance from the middle to the outside of an arm, along the finger.</summary>
    public double shoulderSpread { get; set; } = 2.5;

    /// <summary>Width of one arm at the setting.</summary>
    public double shoulderWidth { get; set; } = 0.9;

    public double shoulderThickness { get; set; } = 1;

    /// <summary>Outline around the gem that the shoulders end at, so they touch settings of every shape.</summary>
    public CurveData? shoulderStop { get; set; }

    /// <summary>Length of the split as a share of the shoulder.</summary>
    public double shoulderSplit { get; set; } = 0.55;

    /// <summary>Patterns that are cut into the metal.</summary>
    public List<EngravingSpec> engravings { get; set; } = [];

    /// <summary>Gems that are cut out of the metal, with their place on this ring.</summary>
    public List<GemSpec> seats { get; set; } = [];

    public override string LayerName() => "Ring";

    /// <summary>Inside diameter in millimeters.</summary>
    public double InsideDiameter()
    {
        return RingSize.ToDiameter(system, size);
    }

    /// <summary>Distance from the center of the finger to the top of the ring.</summary>
    public double OutsideRadius()
    {
        return InsideDiameter() / 2 + thicknessTop;
    }

    /// <summary>Builds the ring.</summary>
    public override List<Brep> Build()
    {
        RequirePositive(InsideDiameter(), "Inside diameter");
        RequirePositive(widthTop, "Top width");
        RequirePositive(widthBottom, "Bottom width");
        RequirePositive(thicknessTop, "Top thickness");
        RequirePositive(thicknessBottom, "Bottom thickness");

        if (!double.IsFinite(opening) || opening is < 0 or > 300)
        {
            throw new ArgumentException("Opening must be between 0 and 300 degrees.");
        }

        if (hasShoulders)
        {
            RequireShoulders();
        }

        engravings.ForEach(engraving => engraving.RequireUsable(this));

        // Gems are cut out first. That takes much longer on metal that has a pattern.
        var body = BuildSeated();

        foreach (var engraving in engravings)
        {
            body = Engrave(body, engraving);
        }

        return [SolidTools.FaceOutward(body)];
    }

    /// <summary>Builds the metal without gems and patterns.</summary>
    public Brep BuildBody()
    {
        return new RingBody(this).Build();
    }

    /// <summary>Builds the metal and cuts the gems out of it.</summary>
    private Brep BuildSeated()
    {
        var body = BuildBody();

        foreach (var cutter in PlaceSeats())
        {
            body = SolidTools.CutGem(body, cutter).MaxBy(piece => Math.Abs(piece.GetVolume()))!;
        }

        return body;
    }

    /// <summary>Gems at their place on this ring.</summary>
    private List<Brep> PlaceSeats()
    {
        return seats.Select(gem =>
        {
            var solid = gem.Build()[0];
            solid.Transform(Transform.PlaneToPlane(Plane.WorldXY, ClusterLayout.PlaneOf(this, gem)));

            return SolidTools.FaceOutward(solid);
        }).ToList();
    }

    /// <summary>Lines of beads where the outside of the ring meets its sides.</summary>
    public List<BeadPath> CreateRim()
    {
        var body = BuildBody();
        var paths = EdgeTools.CreatePaths(body, RingBody.FindRimEdges(this, body));

        // No bead may stand where a gem takes the metal away.
        foreach (var gem in PlaceSeats())
        {
            paths = paths.SelectMany(path => path.CutOut(gem)).ToList();
        }

        return paths;
    }

    /// <summary>Width of the band at an angle from the top, in radians.</summary>
    public double WidthAt(double angle)
    {
        return widthBottom + (widthTop - widthBottom) * (1 + Math.Cos(angle)) / 2;
    }

    /// <summary>Thickness of the band at an angle from the top, in radians.</summary>
    public double ThicknessAt(double angle)
    {
        return thicknessBottom + (thicknessTop - thicknessBottom) * (1 + Math.Cos(angle)) / 2;
    }

    /// <summary>Height of the side walls. A half round ring keeps a low wall, so its edge is not sharp.</summary>
    public double WallAt(double angle)
    {
        return ThicknessAt(angle) * (profile == RingProfile.HalfRound ? 0.4 : 1);
    }

    /// <summary>Fits the shoulders to the setting of a gem in the middle of the ring.</summary>
    /// <param name="gem">Gem of the setting.</param>
    /// <param name="girdle">Height of the girdle above the finger.</param>
    /// <param name="wall">Metal beside the gem that the shoulders end in.</param>
    public void FitShoulders(GemSpec gem, double girdle, double wall)
    {
        var outline = OutlineTools.Offset(GemOutline.Create(gem).curve, wall * 0.35);
        outline.Transform(gem.LocalTransform());
        var box = outline.GetBoundingBox(true);
        var widest = Math.Min(box.Max.X, -box.Min.X);
        var share = 0.85;

        // The arms move toward the middle on shapes that get narrow at their ends.
        while (share > 0.4 && HalfWidthAt(outline, box.Max.Y * share) < widest * 0.6)
        {
            share -= 0.05;
        }

        shoulderStop = CurveData.From(outline);
        shoulderRise = Math.Round(girdle - thicknessTop - 0.1, 3);
        shoulderSpread = Math.Round(Math.Max(box.Max.Y * share, widthTop / 2), 3);
        shoulderWidth = Math.Round(Math.Clamp(shoulderSpread * 0.35, 0.6, 1.5), 2);
        shoulderReach = Math.Round(Math.Max(0.5, HalfWidthAt(outline, shoulderSpread)) - 0.02, 3);
    }

    /// <summary>Distance from the middle to the closer side of an outline at a height in the top view.</summary>
    private static double HalfWidthAt(Curve outline, double along)
    {
        return new[] { along, -along }.Select(y =>
        {
            var line = new Line(new Point3d(-100, y, 0), new Point3d(100, y, 0));
            var hits = Rhino.Geometry.Intersect.Intersection.CurveLine(outline, line, 1e-4, 1e-4);

            return hits is { Count: > 0 } ? hits.Min(hit => Math.Abs(hit.PointA.X)) : 0;
        }).Min();
    }

    /// <summary>Checks the values of the shoulders.</summary>
    private void RequireShoulders()
    {
        RequirePositive(shoulderReach, "Shoulder reach");
        RequirePositive(shoulderRise, "Shoulder rise");
        RequirePositive(shoulderSpread, "Shoulder spread");
        RequirePositive(shoulderWidth, "Shoulder arm width");
        RequirePositive(shoulderThickness, "Shoulder thickness");

        if (profile != RingProfile.Flat || opening > 0)
        {
            throw new ArgumentException("Shoulders need the Flat profile and a ring that is not cut open.");
        }
    }

    /// <summary>Cuts a pattern into the ring. The floor of the pattern follows a ring whose surface lies deeper.</summary>
    private Brep Engrave(Brep body, EngravingSpec engraving)
    {
        const double free = 0.07;
        var inset = engraving.surface == EngravingSurface.Outside
            ? new BodyInset(engraving.depth, -free, -free)
            : new BodyInset(-free, engraving.depth, -free);
        var floor = new RingBody(this, inset).Build();

        // The copies do not depend on each other, so they are trimmed at the same time.
        var cutters = engraving.BuildCutters(this).AsParallel().AsOrdered().WithDegreeOfParallelism(4)
            .SelectMany(cutter => SolidTools.Subtract([cutter], [floor.DuplicateBrep()])).ToList();
        var pieces = SolidTools.Subtract([body], cutters);

        return pieces.MaxBy(piece => Math.Abs(piece.GetVolume())) ?? throw new InvalidOperationException("The engraving removes the whole ring.");
    }
}