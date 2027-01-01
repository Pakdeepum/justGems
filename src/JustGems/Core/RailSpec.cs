using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace JustGems.Core;

/// <summary>Place on a rail where prongs can end. All heights are measured from the girdle.</summary>
/// <param name="center">Flat curve through the middle of the rail, drawn at height 0.</param>
/// <param name="height">Height where the end of the prong is placed.</param>
/// <param name="top">Top of the rail.</param>
public readonly record struct RailTarget(Curve center, double height, double top);

/// <summary>
/// Parameters of the gallery rails that carry one gem and tie its prongs together.
/// An optional base rail holds the gem near its lowest point.
/// </summary>
public sealed class RailSpec : JewelSpec
{
    public GemSpec gem { get; set; } = new();
    public int count { get; set; } = 2;
    public double distance { get; set; } = 1;
    public double spacing { get; set; } = 1;
    public double width { get; set; } = 0.8;
    public double height { get; set; } = 0.6;
    public double offset { get; set; }

    /// <summary>Adds the small base rail.</summary>
    public bool hasBase { get; set; }

    /// <summary>Distance from the lowest point of the gem up to the top of the base rail.</summary>
    public double baseRise { get; set; } = 0.8;

    /// <summary>Metal outside of the gem at the top of the base rail.</summary>
    public double baseWidth { get; set; } = 0.6;

    public double baseHeight { get; set; } = 1;

    /// <summary>Gap between the gem and the metal that is cut for it.</summary>
    public double clearance { get; set; }

    public override string LayerName() => "Rails";

    public override GemSpec? BaseGem() => gem;

    /// <summary>Starting values that suit the size of a gem.</summary>
    public static RailSpec CreateFor(GemSpec gem)
    {
        var width = ProngSpec.CreateFor(gem).diameter;
        var step = Math.Round(gem.PavilionDepth() * 0.4, 2);

        return new RailSpec
        {
            gem = gem.Copy<GemSpec>(),
            distance = step,
            spacing = step,
            width = width,
            height = Math.Round(width * 0.75, 2),
            baseRise = Math.Round(gem.DepthBelow() * 0.35, 3),
            baseWidth = Math.Round(width * 0.7, 2),
            baseHeight = Math.Round(width * 1.2, 2)
        };
    }

    /// <summary>Builds one closed band per rail, from the top down. The base rail is the last one.</summary>
    public override List<Brep> Build()
    {
        RequireUsable();
        var bands = new List<Brep>();

        if (count > 0)
        {
            var outer = CreateRailOutline(offset + width / 2);
            var inner = CreateRailOutline(offset - width / 2);
            bands.AddRange(Enumerable.Range(1, count).Select(i => OutlineTools.BuildBand(outer, inner, RailMiddle(i), height)));
        }

        if (hasBase)
        {
            var (outer, inner) = CreateBaseOutlines();
            bands.Add(OutlineTools.BuildBand(outer, inner, BaseTop() - baseHeight / 2, baseHeight));
        }

        var cutter = gem.CreateCutter(clearance);

        return bands.SelectMany(band => SolidTools.CutGem(band, cutter)).ToList();
    }

    /// <summary>Returns where prongs of a radius end on a rail. Number 0 is the base rail, 1 is the top rail.</summary>
    public RailTarget TargetOf(int number, double radius)
    {
        RequireUsable();

        if (number == 0 && hasBase)
        {
            var center = OutlineTools.Offset(CreateSection(BaseTop()), baseWidth / 2);
            center.Transform(gem.LocalTransform());

            // The end stays inside the base rail when the rail is high enough for it.
            return new RailTarget(center, BaseTop() - Math.Min(radius * 1.1, baseHeight * 0.6), BaseTop());
        }

        if (number < 1 || number > count)
        {
            throw new ArgumentException(number == 0 ? "The rails have no base rail to connect to." : $"There is no rail {number} to connect to.");
        }

        return new RailTarget(CreateRailOutline(offset), RailMiddle(number), RailMiddle(number) + height / 2);
    }

    /// <summary>Lowest point of the rails that sit above a height, or 0 when there are none.</summary>
    public double LowestRailAbove(double limit)
    {
        return Enumerable.Range(1, count).Select(i => RailMiddle(i) - height / 2).Where(bottom => bottom > limit).Append(0).Min();
    }

    /// <summary>Half of the width of the base rail along the band of the ring.</summary>
    public double BaseHalfWidth()
    {
        RequireUsable();
        var box = CreateBaseOutlines().outer.GetBoundingBox(true);

        return Math.Max(Math.Abs(box.Min.X), Math.Abs(box.Max.X));
    }

    /// <summary>Height of the top of the base rail, measured from the girdle.</summary>
    public double BaseTop()
    {
        return baseRise - gem.DepthBelow();
    }

    /// <summary>Height of the middle of a gallery rail, measured from the girdle.</summary>
    private double RailMiddle(int number)
    {
        return -distance - spacing * (number - 1);
    }

    /// <summary>Checks the values before any geometry is made.</summary>
    private void RequireUsable()
    {
        gem.RequireValid();

        if (count < 0 || (count == 0 && !hasBase))
        {
            throw new ArgumentException("Rail count must be 1 or more, or 0 together with a base rail.");
        }

        if (count > 0)
        {
            RequirePositive(width, "Rail width");
            RequirePositive(height, "Rail height");
        }

        if (count > 1)
        {
            RequirePositive(spacing, "Rail spacing");
        }

        if (!double.IsFinite(clearance) || clearance < 0)
        {
            throw new ArgumentException("Gem clearance must be 0 or more.");
        }

        if (!hasBase)
        {
            return;
        }

        RequirePositive(baseRise, "Base rail position");
        RequirePositive(baseWidth, "Base rail width");
        RequirePositive(baseHeight, "Base rail height");

        if (baseRise >= gem.DepthBelow())
        {
            throw new ArgumentException($"The base rail must stay below the girdle. Use a position under {gem.DepthBelow():0.##} mm.");
        }
    }

    /// <summary>Girdle outline moved outward by a distance, with the rotation of the gem.</summary>
    private Curve CreateRailOutline(double value)
    {
        var outline = OutlineTools.Offset(GemOutline.Create(gem).curve, value);
        outline.Transform(gem.LocalTransform());

        return outline;
    }

    /// <summary>
    /// Outlines of the base rail before the gem is cut out of it. The hole starts smaller than the gem,
    /// so the gem itself shapes the seat. A gem with a flat bottom keeps a ledge to rest on.
    /// </summary>
    private (Curve outer, Curve inner) CreateBaseOutlines()
    {
        var section = CreateSection(BaseTop());
        var outer = OutlineTools.Offset(section, baseWidth);
        var size = ShorterSide(section);
        var isFlat = ShorterSide(CreateSection(-gem.DepthBelow() * 0.98)) > size * 0.5;
        var ratio = isFlat ? Math.Max(0.5, 1 - 2 * baseWidth / size) : 0.5;
        var inner = section.DuplicateCurve();
        inner.Transform(Transform.Scale(section.GetBoundingBox(true).Center, ratio));
        var local = gem.LocalTransform();
        outer.Transform(local);
        inner.Transform(local);

        return (outer, inner);
    }

    /// <summary>Girdle outline shrunk to the size the gem has at a height, before the rotation of the gem.</summary>
    private Curve CreateSection(double level)
    {
        var body = GemBuilder.Build(gem);
        var plane = Plane.WorldXY;
        plane.OriginZ = gem.flip ? -level : level;
        Intersection.BrepPlane(body, plane, 1e-4, out var curves, out _);
        var target = BoundingBox.Empty;
        curves?.ToList().ForEach(curve => target.Union(curve.GetBoundingBox(true)));

        if (!target.IsValid)
        {
            throw new InvalidOperationException("The gem is too thin where the base rail holds it. Try a higher position.");
        }

        var outline = GemOutline.Create(gem).curve;
        var source = outline.GetBoundingBox(true);
        outline.Transform(Transform.Translation(target.Center.X, target.Center.Y, 0)
            * Transform.Scale(Plane.WorldXY, (target.Max.X - target.Min.X) / (source.Max.X - source.Min.X), (target.Max.Y - target.Min.Y) / (source.Max.Y - source.Min.Y), 1)
            * Transform.Translation(-source.Center.X, -source.Center.Y, 0));

        return outline;
    }

    /// <summary>Shorter side of the box around a flat curve.</summary>
    private static double ShorterSide(Curve curve)
    {
        var box = curve.GetBoundingBox(true);

        return Math.Min(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y);
    }

}
