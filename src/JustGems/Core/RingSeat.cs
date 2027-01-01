using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>
/// Position of a gem on top of a ring. Heights are measured from the center of the finger.
/// The lowest rail sinks halfway into the band, so the setting and the ring touch.
/// </summary>
/// <param name="girdleHeight">Height of the gem girdle.</param>
/// <param name="railDepth">Distance from the girdle down to the middle of the lowest rail.</param>
/// <param name="ringRadius">Distance from the center of the finger to the top of the ring.</param>
/// <param name="sink">How deep a base rail goes into the band.</param>
public sealed record RingSeat(double girdleHeight, double railDepth, double ringRadius, double sink)
{
    public const double defaultLift = 0.2;

    /// <summary>Calculates the seat. The lift is the gap between the culet and the band.</summary>
    public static RingSeat Create(RingSpec ring, GemSpec gem, double lift = defaultLift)
    {
        gem.RequireValid();
        var top = ring.OutsideRadius();
        var reach = HalfWidthAcross(gem);

        if (reach > top * 0.9)
        {
            throw new ArgumentException("The gem is too wide for this ring.");
        }

        // The band curves away under the gem, so the rail has to reach lower than the top of the ring.
        var girdleHeight = top + gem.DepthBelow() + lift;
        var touchHeight = Math.Sqrt(top * top - reach * reach);

        return new RingSeat(girdleHeight, girdleHeight - touchHeight, top, Math.Min(0.3, ring.thicknessTop * 0.25));
    }

    /// <summary>Stretches the rails so the lowest one reaches the band. A base rail does that in place of the gallery rails.</summary>
    public void Apply(RailSpec rails)
    {
        if (rails.hasBase)
        {
            var reach = rails.BaseHalfWidth();

            if (reach > ringRadius * 0.9)
            {
                throw new ArgumentException("The base rail is too wide for this ring.");
            }

            // The top stays where it holds the gem, and the bottom goes down into the band.
            var bottom = Math.Sqrt(ringRadius * ringRadius - reach * reach) - sink;
            rails.baseHeight = Math.Round(girdleHeight + rails.BaseTop() - bottom, 3);

            return;
        }

        if (rails.count <= 1)
        {
            rails.distance = Math.Round(railDepth, 3);

            return;
        }

        rails.distance = Math.Min(rails.distance, railDepth * 0.5);
        rails.spacing = Math.Round((railDepth - rails.distance) / (rails.count - 1), 3);
    }

    /// <summary>Gives a bezel the depth that ends inside the band.</summary>
    public void Apply(BezelSpec bezel)
    {
        var reach = HalfWidthAcross(bezel.gem) + bezel.thickness;

        if (reach > ringRadius * 0.9)
        {
            throw new ArgumentException("The bezel is too wide for this ring.");
        }

        bezel.below = Math.Round(girdleHeight - Math.Sqrt(ringRadius * ringRadius - reach * reach) + sink, 3);
    }

    /// <summary>Gives the prongs the length that ends at the lowest rail. Connected prongs already end at their rail.</summary>
    public void Apply(ProngSpec prongs, double railHeight)
    {
        if (prongs.connectTo != ProngSpec.noRail)
        {
            return;
        }

        prongs.below = Math.Round(railDepth + railHeight / 2, 3);
    }

    /// <summary>Largest distance from the center to the girdle along the band.</summary>
    private static double HalfWidthAcross(GemSpec gem)
    {
        var girdle = GemOutline.Create(gem).curve;
        girdle.Transform(gem.LocalTransform());
        var box = girdle.GetBoundingBox(true);

        return Math.Max(Math.Abs(box.Min.X), Math.Abs(box.Max.X));
    }
}

/// <summary>All parts of a ring with one gem.</summary>
public sealed class SolitaireSpec
{
    public RingSpec ring { get; set; } = new();
    public GemSpec gem { get; set; } = new();
    public int prongCount { get; set; }
    public int railCount { get; set; } = 1;

    /// <summary>Adds the base rail and bends the prongs into it.</summary>
    public bool hasBase { get; set; } = true;

    public double lift { get; set; } = RingSeat.defaultLift;

    /// <summary>A bezel takes the place of prongs and rails.</summary>
    public GemHolding holding { get; set; } = GemHolding.Prongs;

    /// <summary>Creates the parts that hold the gem, in the order they have to be built.</summary>
    public (RingSeat seat, List<JewelSpec> parts) CreateParts()
    {
        if (holding == GemHolding.Prongs)
        {
            var (prongSeat, prongs, rails) = CreateSetting();

            return (prongSeat, [rails, prongs]);
        }

        var seat = RingSeat.Create(ring, gem, lift);
        var bezel = BezelSpec.CreateFor(gem, holding == GemHolding.HalfBezel);
        seat.Apply(bezel);

        return (seat, [bezel]);
    }

    /// <summary>Creates the prongs and rails that fit the gem and the seat. A prong count of 0 follows the gem shape.</summary>
    public (RingSeat seat, ProngSpec prongs, RailSpec rails) CreateSetting()
    {
        if (prongCount is < 0 or > 60)
        {
            throw new ArgumentException("Prong count must be between 0 and 60.");
        }

        if (railCount > 10)
        {
            throw new ArgumentException("Rail count must be 10 or less.");
        }

        var seat = RingSeat.Create(ring, gem, lift);
        var prongs = ProngSpec.CreateFor(gem);
        var rails = RailSpec.CreateFor(gem);
        rails.count = railCount;
        rails.hasBase = hasBase;

        if (prongCount > 0 && prongCount != prongs.angles.Count)
        {
            prongs.angles = ProngSpec.EvenAngles(prongCount);
        }

        seat.Apply(rails);

        if (hasBase)
        {
            prongs.connectTo = 0;
            prongs.rails = rails.Copy<RailSpec>();
        }

        seat.Apply(prongs, rails.height);

        return (seat, prongs, rails);
    }
}
