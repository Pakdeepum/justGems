using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Tests;

/// <summary>Checks that every part builds into valid closed solids with the requested size.</summary>
public static class GeometryChecks
{
    private static int failures;
    private static List<GemShape> shapes = [];

    /// <summary>Runs one part of the checks and returns the number of failures. The shapes are divided over the parts.</summary>
    public static int Run(int part, int parts)
    {
        shapes = Enum.GetValues<GemShape>().Where((_, i) => i % parts == part).ToList();

        foreach (var shape in shapes)
        {
            CheckGem(new GemSpec { shape = shape, sizeX = 5.55, sizeY = 7, sizeZ = 4 });
            CheckGem(new GemSpec { shape = shape, sizeX = 1, sizeY = 1, sizeZ = 0.6 });
            CheckGem(new GemSpec { shape = shape, sizeX = 12, sizeY = 4, sizeZ = 3, angle = 30, flip = true });
        }

        CheckRings();
        CheckSeats();
        CheckBases();

        if (part == 0)
        {
            ClusterChecks.Run(Check, RequireSolid);
        }

        if (part == parts - 1)
        {
            DecorationChecks.Run(Check, RequireSolid);
        }

        CheckWrongValues();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");

        return failures;
    }

    /// <summary>Checks a gem together with its default prongs and rails.</summary>
    private static void CheckGem(GemSpec gem)
    {
        var label = $"{gem.shape} {gem.sizeX}x{gem.sizeY}x{gem.sizeZ}";
        Check(label, () =>
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var brep = gem.Build()[0];
            var time = timer.ElapsedMilliseconds;
            RequireSolid(brep);

            // The size is measured before the rotation and flip.
            gem.LocalTransform().TryGetInverse(out var inverse);
            brep.Transform(inverse);
            var box = brep.GetBoundingBox(true).Diagonal;
            RequireNear(box.X, gem.sizeX, 0.002, "X");
            RequireNear(box.Y, gem.sizeY, 0.002, "Y");
            RequireNear(box.Z, gem.sizeZ, 0.002, "Z");

            return $"{brep.Faces.Count} faces, {time} ms";
        });
        Check($"  prongs {label}", () =>
        {
            var spec = ProngSpec.CreateFor(gem);
            var prongs = spec.Build();
            prongs.ForEach(RequireSolid);
            RequireNear(prongs.Count, spec.angles.Count, 0, "count");

            return string.Join(", ", spec.angles);
        });
        DecorationChecks.CheckBezels(gem, Check, RequireSolid);
        Check($"  rails {label}", () =>
        {
            var rails = RailSpec.CreateFor(gem).Build();
            rails.ForEach(RequireSolid);
            RequireNear(rails.Count, 2, 0, "count");

            return "";
        });
    }

    /// <summary>Checks ring sizes in both systems, uniform and changing from top to bottom.</summary>
    private static void CheckRings()
    {
        foreach (var profile in Enum.GetValues<RingProfile>())
        {
            foreach (var bottom in new[] { 3.0, 2.0 })
            {
                foreach (var (system, size, expected) in new[] { (RingSizeSystem.US, 7.0, 17.32), (RingSizeSystem.Millimeters, 16.5, 16.5) })
                {
                    Check($"Ring {profile} {system} {size} bottom {bottom}", () =>
                    {
                        var ring = new RingSpec { profile = profile, system = system, size = size, widthBottom = bottom, thicknessBottom = bottom * 0.6 };
                        var brep = ring.Build()[0];
                        RequireSolid(brep);

                        // A line through the finger hole hits the inside wall at both ends of the diameter.
                        var line = new LineCurve(new Point3d(-20, 0, 0), new Point3d(20, 0, 0));
                        Rhino.Geometry.Intersect.Intersection.CurveBrep(line, brep, 1e-4, out _, out var points);
                        var inside = points.Select(point => Math.Abs(point.X)).Min() * 2;
                        RequireNear(inside, expected, 0.006, "inside diameter");

                        return $"inside {inside:0.000} mm";
                    });
                }
            }
        }
    }

    /// <summary>Checks that the setting touches the ring, clears the finger and that the rails join the prongs.</summary>
    private static void CheckSeats()
    {
        foreach (var shape in shapes)
        {
            foreach (var flip in new[] { false, true })
            {
                Check($"Seat {shape} flip {flip}", () =>
                {
                    var spec = new SolitaireSpec { gem = new GemSpec { shape = shape, sizeX = 5.55, sizeY = 7, sizeZ = 4, angle = 20, flip = flip } };
                    var (seat, prongs, rails) = spec.CreateSetting();
                    var ring = spec.ring.Build()[0];
                    var up = Transform.Translation(0, 0, seat.girdleHeight);
                    var gem = spec.gem.Build()[0];
                    gem.Transform(up);
                    var lowestRail = rails.Build()[^1];
                    lowestRail.Transform(up);
                    var prong = prongs.Build()[0];
                    prong.Transform(up);
                    RequireSolid(lowestRail);
                    RequireSolid(prong);
                    RequireNear(gem.GetBoundingBox(true).Min.Z - spec.ring.OutsideRadius(), spec.lift, 0.005, "culet gap");
                    RequireTouch(lowestRail, ring, "rail and ring");
                    RequireTouch(prong, lowestRail, "prong and rail");

                    return $"girdle {seat.girdleHeight:0.00}";
                });
            }
        }

        Check("Gem wider than the ring is refused", () =>
        {
            try
            {
                RingSeat.Create(new RingSpec(), new GemSpec { sizeX = 25, sizeY = 25, sizeZ = 5 });
            }
            catch (ArgumentException error)
            {
                return error.Message;
            }

            throw new InvalidOperationException("no error was raised");
        });
    }

    /// <summary>Checks that the base rail fits the gem and that prongs bend into the base and into gallery rails.</summary>
    private static void CheckBases()
    {
        foreach (var shape in shapes)
        {
            foreach (var gem in new[]
            {
                new GemSpec { shape = shape, sizeX = 5.55, sizeY = 7, sizeZ = 4, angle = 20 },
                new GemSpec { shape = shape, sizeX = 2, sizeY = 2, sizeZ = 1.2 },
                new GemSpec { shape = shape, sizeX = 12, sizeY = 5, sizeZ = 4, flip = true }
            })
            {
                var label = $"{shape} {gem.sizeX}x{gem.sizeY}x{gem.sizeZ}";
                Check($"Base {label}", () =>
                {
                    var rails = RailSpec.CreateFor(gem);
                    rails.hasBase = true;
                    var bands = rails.Build();
                    bands.ForEach(RequireSolid);
                    RequireNear(bands.Count, 3, 0, "count");

                    return RequireSeat(gem.Build()[0], bands[^1], rails.BaseTop());
                });

                foreach (var number in new[] { 0, 1, 2 })
                {
                    Check($"  prongs into rail {number} {label}", () =>
                    {
                        var rails = RailSpec.CreateFor(gem);
                        rails.hasBase = true;
                        var prongs = ProngSpec.CreateFor(gem);
                        var body = gem.Build()[0];

                        // The straight prongs pass the whole gem, so both kinds can be compared at every height.
                        prongs.below = gem.DepthBelow() + 1;
                        var straight = prongs.Build().Select(prong => LowestContact(prong, body)).ToList();
                        prongs.connectTo = number;
                        prongs.rails = rails;
                        var bent = prongs.Build();
                        var bands = rails.Build();
                        var target = number == 0 ? bands[^1] : bands[number - 1];
                        bent.ForEach(RequireSolid);
                        bent.ForEach(prong => RequireTouch(prong, target, "prong and rail"));
                        var deepest = bent.Select((prong, i) => straight[i] - LowestContact(prong, body)).Max();

                        // A prong that runs along the gem has the gem cut out of it, so nothing may overlap.
                        var overlap = deepest > 0.03 ? bent.Max(prong => OverlapOf(prong, body, straight.Min() - 0.05)) : 0;

                        if (overlap > 0.005)
                        {
                            throw new InvalidOperationException($"the bend runs into the gem by {overlap:0.000} mm3");
                        }

                        return "";
                    });
                }
            }
        }
    }

    /// <summary>Volume shared by a prong and the gem below a height.</summary>
    private static double OverlapOf(Brep prong, Brep gem, double top)
    {
        var shared = Brep.CreateBooleanIntersection([prong], [gem], 1e-3) ?? [];
        var lower = new Plane(new Point3d(0, 0, top), -Vector3d.ZAxis);

        return shared.SelectMany(piece => piece.GetBoundingBox(true).Min.Z > top ? [] : piece.Trim(lower, 1e-3) is { Length: > 0 } parts ? parts : [piece])
            .Sum(piece => Math.Abs((piece.CapPlanarHoles(1e-3) ?? piece).GetVolume()));
    }

    /// <summary>Lowest height where a prong meets the gem.</summary>
    private static double LowestContact(Brep prong, Brep gem)
    {
        Rhino.Geometry.Intersect.Intersection.BrepBrep(prong, gem, 1e-3, out var curves, out _);

        return curves is null || curves.Length == 0 ? 0 : curves.Min(curve => curve.GetBoundingBox(true).Min.Z);
    }

    /// <summary>Checks that the metal lies against the gem just below the top of the base rail and does not enter it.</summary>
    private static string RequireSeat(Brep gem, Brep band, double top)
    {
        var plane = Plane.WorldXY;
        plane.OriginZ = top - 0.02;
        Rhino.Geometry.Intersect.Intersection.BrepPlane(gem, plane, 1e-4, out var curves, out _);
        var widest = 0.0;

        foreach (var point in curves.SelectMany(curve => curve.DivideByCount(24, true).Select(curve.PointAt)))
        {
            widest = Math.Max(widest, point.DistanceTo(band.ClosestPoint(point)));
        }

        if (widest > 0.01)
        {
            throw new InvalidOperationException($"gap of {widest:0.000} mm between gem and metal");
        }

        var overlap = Brep.CreateBooleanIntersection([gem], [band], 1e-3)?.Sum(piece => Math.Abs(piece.GetVolume())) ?? 0;
        RequireNear(overlap, 0, 0.005, "overlap");

        return $"gap {widest:0.0000}, {band.Faces.Count} faces";
    }

    /// <summary>Fails when two solids do not overlap.</summary>
    private static void RequireTouch(Brep a, Brep b, string label)
    {
        Rhino.Geometry.Intersect.Intersection.BrepBrep(a, b, 1e-3, out var curves, out _);

        if (curves is null || curves.Length == 0)
        {
            throw new InvalidOperationException($"{label} do not touch");
        }
    }

    /// <summary>Checks that wrong values are refused.</summary>
    private static void CheckWrongValues()
    {
        Check("Wrong size is refused", () =>
        {
            try
            {
                new GemSpec { sizeX = 0 }.Build();
            }
            catch (ArgumentException error)
            {
                return error.Message;
            }

            throw new InvalidOperationException("no error was raised");
        });
    }

    /// <summary>Runs one check and prints the result.</summary>
    private static void Check(string label, Func<string> body)
    {
        try
        {
            Console.WriteLine($"ok    {label}: {body()}");
        }
        catch (Exception error)
        {
            failures++;
            Console.WriteLine($"FAIL  {label}: {error.Message}");
        }
    }

    /// <summary>Fails when a brep is not a valid, closed, outward solid.</summary>
    private static void RequireSolid(Brep brep)
    {
        if (!brep.IsValidWithLog(out var log))
        {
            throw new InvalidOperationException("invalid: " + log);
        }

        if (!brep.IsSolid || brep.SolidOrientation != BrepSolidOrientation.Outward)
        {
            throw new InvalidOperationException($"not an outward solid: {brep.SolidOrientation}");
        }
    }

    /// <summary>Fails when a value is not close to the expected one.</summary>
    private static void RequireNear(double actual, double expected, double tolerance, string label)
    {
        if (Math.Abs(actual - expected) > tolerance)
        {
            throw new InvalidOperationException($"{label} is {actual:0.####}, expected {expected:0.####}");
        }
    }
}
