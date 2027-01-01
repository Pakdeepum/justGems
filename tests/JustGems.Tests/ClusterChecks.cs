using JustGems.Core;
using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace JustGems.Tests;

/// <summary>Checks rings that are cut open and carry several gems.</summary>
public static class ClusterChecks
{
    /// <summary>Runs the checks with the reporter of the other geometry checks.</summary>
    public static void Run(Action<string, Func<string>> check, Action<Brep> requireSolid)
    {
        foreach (var profile in Enum.GetValues<RingProfile>())
        {
            foreach (var bottom in new[] { 3.0, 2.0 })
            {
                check($"Open ring {profile} bottom {bottom}", () =>
                {
                    var ring = new RingSpec { profile = profile, widthBottom = bottom, opening = 100 };
                    var brep = ring.Build()[0];
                    requireSolid(brep);
                    Require(brep.ClosestPoint(new Point3d(0, 0, ring.OutsideRadius())).Z < ring.OutsideRadius() * 0.7, "the top is not cut");
                    Require(Math.Abs(brep.GetBoundingBox(true).Min.Z + ring.InsideDiameter() / 2 + ring.thicknessBottom) < 0.01, "the bottom is missing");

                    return "";
                });
            }
        }

        check("Cluster is packed, shared and joined", () =>
        {
            var (ring, gems) = CreateRow();
            ClusterLayout.Pack(ring, gems);
            Require(ClusterLayout.FindProblems(ring, gems).Count == 0, string.Join(" ", ClusterLayout.FindProblems(ring, gems)));
            var settings = gems.Select(gem => CreateProngs(ring, gem)).ToList();
            ClusterLayout.ShareProngs(ring, settings);
            Require(settings.Sum(item => item.hiddenAngles.Count) > 0, "no prong is shared");

            Require(ClusterLayout.FindProngProblems(ring, settings).Count == 0, string.Join(" ", ClusterLayout.FindProngProblems(ring, settings)));

            // Rails and prongs of all gems and the band have to form one piece of metal.
            ring.opening = ClusterLayout.OpeningFor(ring, gems);
            var metal = new List<List<Brep>> { ring.Build() };

            for (var i = 0; i < gems.Count; i++)
            {
                var rails = RailSpec.CreateFor(gems[i]);
                ClusterLayout.FitSetting(ring, gems[i], rails);
                var placement = Transform.PlaneToPlane(Plane.WorldXY, ClusterLayout.PlaneOf(ring, gems[i]));
                var parts = rails.Build().Concat(settings[i].Build()).ToList();
                parts.ForEach(part => part.Transform(placement));
                metal.Add(parts);
                var body = gems[i].Build();
                body[0].Transform(placement);
                Require(!Touches(body, metal[0]), "the band cuts a gem");
            }

            var joined = new HashSet<int> { 0 };

            while (Enumerable.Range(0, metal.Count).FirstOrDefault(i => !joined.Contains(i) && joined.Any(j => Touches(metal[i], metal[j])), -1) is var next and >= 0)
            {
                joined.Add(next);
            }

            Require(joined.Count == metal.Count, $"only {joined.Count} of {metal.Count} pieces are joined");
            var lowest = metal.Skip(1).SelectMany(parts => parts).Min(part => new LineCurve(new Point3d(0, -20, 0), new Point3d(0, 20, 0)) is var axis && axis.ClosestPoints(part.Curves3D.ToArray<GeometryBase>(), out var a, out var b, out _) ? a.DistanceTo(b) : 99);
            Require(lowest > ring.InsideDiameter() / 2 - 0.01, $"metal reaches {ring.InsideDiameter() / 2 - lowest:0.00} mm into the finger");

            return $"opening {ring.opening}, {settings.Sum(item => item.hiddenAngles.Count)} prongs shared";
        });

        check("Neighbors make room for a larger gem", () =>
        {
            var (ring, gems) = CreateRow();
            ClusterLayout.Pack(ring, gems);
            var changed = gems.Select(gem => gem.Copy<GemSpec>()).ToList();
            changed[0].sizeX += 1;
            ClusterLayout.MakeRoom(ring, ring, gems, changed);
            Require(ClusterLayout.FindProblems(ring, changed).Count == 0, string.Join(" ", ClusterLayout.FindProblems(ring, changed)));
            Require(changed[0].around == gems[0].around, "the larger gem moved");
            Require(changed.Zip(gems).Skip(1).All(pair => Math.Abs(pair.First.around) > Math.Abs(pair.Second.around) + 1), "a neighbor did not move");
            changed[0].sizeX -= 1;
            var back = changed.Select(gem => gem.Copy<GemSpec>()).ToList();
            changed[0].sizeX += 1;
            ClusterLayout.MakeRoom(ring, ring, changed, back);
            Require(back.Zip(gems).All(pair => Math.Abs(pair.First.around - pair.Second.around) < 0.05), "the old size does not give the old layout");

            return string.Join(", ", changed.Select(gem => gem.around));
        });

        check("Another ring size keeps the gaps", () =>
        {
            var (ring, gems) = CreateRow();
            gems[0].seatHeight = 3;
            ClusterLayout.Pack(ring, gems);
            var larger = new RingSpec { size = 11 };
            var changed = gems.Select(gem => gem.Copy<GemSpec>()).ToList();
            ClusterLayout.MakeRoom(ring, larger, gems, changed);
            var repacked = changed.Select(gem => gem.Copy<GemSpec>()).ToList();
            ClusterLayout.Pack(larger, repacked);
            Require(changed.Zip(repacked).All(pair => Math.Abs(pair.First.around - pair.Second.around) < 0.05), "the gaps changed");
            Require(Math.Abs(changed[3].around) < Math.Abs(gems[3].around), "the angles did not shrink");

            return string.Join(", ", changed.Select(gem => gem.around));
        });

        check("Gem that reaches the finger is refused", () =>
        {
            try
            {
                ClusterLayout.PlaneOf(new RingSpec(), new GemSpec { seatHeight = 0.5 });
            }
            catch (ArgumentException error)
            {
                return error.Message;
            }

            throw new InvalidOperationException("no error was raised");
        });
    }

    /// <summary>A center gem with two gems on each side.</summary>
    private static (RingSpec ring, List<GemSpec> gems) CreateRow()
    {
        GemSpec Gem(GemShape shape, double x, double y, double around) => new() { shape = shape, sizeX = x, sizeY = y, sizeZ = Math.Min(x, y) * 0.6, around = around, seatHeight = 2.6 };

        return (new RingSpec { size = 8.25, widthTop = 2, widthBottom = 2, openingFollowsGems = true },
        [
            Gem(GemShape.EmeraldCut, 3, 5, 0),
            Gem(GemShape.Round, 2.5, 2.5, 14), Gem(GemShape.Round, 2.5, 2.5, -14),
            Gem(GemShape.Square, 1.9, 1.9, 28), Gem(GemShape.Square, 1.9, 1.9, -28)
        ]);
    }

    /// <summary>Prongs that reach the finger.</summary>
    private static ProngSpec CreateProngs(RingSpec ring, GemSpec gem)
    {
        var prongs = ProngSpec.CreateFor(gem);
        prongs.diameter = 0.7;
        prongs.depth = 0.2;
        ClusterLayout.FitSetting(ring, gem, prongs);

        return prongs;
    }

    /// <summary>True when any solids of two groups cut each other.</summary>
    private static bool Touches(List<Brep> a, List<Brep> b)
    {
        return a.Any(first => b.Any(second => Intersection.BrepBrep(first, second, 1e-3, out var curves, out _) && curves.Length > 0));
    }

    /// <summary>Fails with a message when a condition does not hold.</summary>
    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}