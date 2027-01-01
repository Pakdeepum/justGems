using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Tests;

/// <summary>Checks bezels, shoulders, engraved patterns and beads.</summary>
public static class DecorationChecks
{
    /// <summary>Checks both kinds of bezel for one gem.</summary>
    public static void CheckBezels(GemSpec gem, Action<string, Func<string>> check, Action<Brep> requireSolid)
    {
        foreach (var isHalf in new[] { false, true })
        {
            check($"  {(isHalf ? "half" : "full")} bezel {gem.shape} {gem.sizeX}x{gem.sizeY}", () =>
            {
                var spec = BezelSpec.CreateFor(gem, isHalf);
                var walls = spec.Build();
                walls.ForEach(requireSolid);
                Require(walls.Count == 1, $"{walls.Count} pieces");
                var body = gem.Build()[0];
                var volume = walls[0].GetVolume();
                var common = Brep.CreateBooleanIntersection(walls, [body], 1e-3);
                Require(common is null || common.Sum(piece => Math.Abs(piece.GetVolume())) < volume * 0.01, "the bezel stands in the gem");

                // The lip has to cover the girdle, so the gem cannot fall out upward.
                var girdle = GemOutline.Create(gem).curve;
                girdle.Transform(gem.LocalTransform());
                var held = girdle.DivideByCount(80, true).Count(parameter =>
                {
                    var point = girdle.PointAt(parameter);
                    var ray = new LineCurve(point + Vector3d.ZAxis * 1e-2, point + Vector3d.ZAxis * 10);
                    Rhino.Geometry.Intersect.Intersection.CurveBrep(ray, walls[0], 1e-3, out var overlaps, out var points);

                    return overlaps.Length + points.Length > 0;
                });
                Require(isHalf ? held is > 15 and < 75 : held > 76, $"the lip covers {held} of 80 places");

                return $"lip over {held} of 80";
            });
        }
    }

    /// <summary>Runs the checks that do not depend on a gem shape.</summary>
    public static void Run(Action<string, Func<string>> check, Action<Brep> requireSolid)
    {
        check("Half bezel that is open to the foot", () =>
        {
            var spec = BezelSpec.CreateFor(new GemSpec { shape = GemShape.EmeraldCut, sizeX = 5.55, sizeY = 7.1, sizeZ = 3.85 }, true);
            spec.openDepth = 20;
            var walls = spec.Build();
            walls.ForEach(requireSolid);
            Require(walls.Count == 2, $"{walls.Count} walls");

            return "two walls";
        });

        foreach (var bottom in new[] { 2.2, 1.6 })
        {
            check($"Shoulders bottom {bottom}", () =>
            {
                var ring = CreateShoulderRing(bottom);
                var body = ring.Build()[0];
                requireSolid(body);
                var box = body.GetBoundingBox(true);

                // The gem outline cuts the arms slightly before they reach their full spread.
                var missing = ring.shoulderSpread - box.Max.Y;
                Require(missing is > -0.02 and < 0.2 && box.Max.Z > ring.OutsideRadius() + 1, $"shoulders reach y {box.Max.Y:0.00} of {ring.shoulderSpread:0.00}, z {box.Max.Z:0.00}");
                var rim = EdgeTools.CreatePaths(body, RingBody.FindRimEdges(ring, body));
                Require(rim.Count > 0, "no rim was found");

                return $"{body.Faces.Count} faces, {rim.Count} rim lines, {missing:0.00} mm below the spread, {rim.Sum(path => path.curve.ToCurve().GetLength()):0} mm";
            });
        }

        foreach (var shape in Enum.GetValues<GemShape>())
        {
            check($"Shoulders touch the bezel of {shape}", () =>
            {
                var gem = new GemSpec { shape = shape, sizeX = 5, sizeY = 7, sizeZ = 3.2 };
                var ring = new RingSpec { profile = RingProfile.Flat, widthTop = 2.4, widthBottom = 2, thicknessTop = 1.4, thicknessBottom = 1.5, hasShoulders = true };
                var girdle = ring.thicknessTop + gem.DepthBelow() + 0.2;
                var bezel = BezelSpec.CreateFor(gem, true);
                ring.FitShoulders(gem, girdle, bezel.thickness);
                var body = ring.Build()[0];
                requireSolid(body);
                var walls = bezel.Build();
                walls.ForEach(wall => wall.Translate(0, 0, ring.InsideDiameter() / 2 + girdle));
                var common = Brep.CreateBooleanIntersection(walls, [body], 1e-3) ?? [];

                // Each of the four arms has to stand in the wall.
                var arms = new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }.Count(side => common.Any(piece => piece.GetBoundingBox(true).Center is var center && center.X * side.Item1 > 0.1 && center.Y * side.Item2 > 0.1));
                Require(arms == 4, $"{arms} of 4 arms touch");

                return "4 arms";
            });
        }

        foreach (var profile in Enum.GetValues<RingProfile>())
        {
            foreach (var surface in Enum.GetValues<EngravingSurface>())
            {
                check($"Engraving {profile} {surface}", () =>
                {
                    var ring = new RingSpec { profile = profile, widthTop = 3, widthBottom = 2.4, thicknessTop = 2, thicknessBottom = 1.8 };
                    var plain = ring.Build()[0];
                    var engraving = CreateScroll(profile == RingProfile.HalfRound && surface != EngravingSurface.Outside ? 0.25 : 0.7);
                    engraving.surface = surface;
                    engraving.count = 3;
                    ring.engravings = [engraving];
                    var body = ring.Build()[0];
                    requireSolid(body);
                    var removed = plain.GetVolume() - body.GetVolume();
                    Require(removed > 0.05, $"removed {removed:0.000} mm3");

                    return $"{body.Faces.Count} faces, removed {removed:0.000} mm3, depth {DeepestPoint(plain, body):0.000}";
                });
            }
        }

        check("Filled pattern with a hole, mirrored", () =>
        {
            var ring = new RingSpec { profile = RingProfile.Flat };
            var engraving = new EngravingSpec { isFilled = true, position = 90, isMirrored = true };
            engraving.SetCurves([new Circle(1).ToNurbsCurve(), new Circle(0.5).ToNurbsCurve()]);
            ring.engravings = [engraving];
            var body = ring.Build()[0];
            requireSolid(body);
            var removed = new RingSpec { profile = RingProfile.Flat }.Build()[0].GetVolume() - body.GetVolume();
            Require(Math.Abs(removed - 2 * Math.PI * 0.75 * 0.2) < 0.06, $"removed {removed:0.000} mm3");

            return $"removed {removed:0.000} mm3";
        });

        check("Engraving on a ring with shoulders", () =>
        {
            var ring = CreateShoulderRing(2);
            var engraving = CreateScroll(0.6);
            engraving.surface = EngravingSurface.BothSides;
            engraving.position = 90;
            engraving.count = 3;
            engraving.step = 25;
            engraving.isMirrored = true;
            ring.engravings = [engraving];
            var body = ring.Build()[0];
            requireSolid(body);

            return $"{body.Faces.Count} faces";
        });

        check("Engraving that is too deep is refused", () =>
        {
            try
            {
                new RingSpec { engravings = [CreateScroll(0.5, 3)] }.Build();
            }
            catch (ArgumentException error)
            {
                return error.Message;
            }

            throw new InvalidOperationException("no error was raised");
        });

        check("Beads on a ring", () =>
        {
            var ring = CreateShoulderRing(2);
            var body = ring.Build()[0];
            var spec = new MilgrainSpec { paths = EdgeTools.CreatePaths(body, RingBody.FindRimEdges(ring, body)) };
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var beads = spec.Build();
            var time = timer.ElapsedMilliseconds;
            var broken = beads.Where(line => !line.IsValid || !line.IsSolid).ToList();
            Require(broken.Count == 0, $"{broken.Count} of {beads.Count} lines are not solid: {string.Join(", ", broken.Select(line => $"{line.Faces.Count} beads {line.SolidOrientation} {(line.IsValidWithLog(out var log) ? "valid" : log[..Math.Min(200, log.Length)])}"))}");
            var count = beads.Sum(line => line.Faces.Count);

            // Half of each bead is in the metal, so every center lies on an edge.
            var worst = beads.SelectMany(line => line.Faces).Max(face => face.GetBoundingBox(true).Center is var center ? center.DistanceTo(body.ClosestPoint(center)) : 0);
            Require(worst < 0.01, $"a bead is {worst:0.000} mm away");

            return $"{count} beads, {time} ms";
        });

        check("Beads leave out the place of a gem", () =>
        {
            var ring = new RingSpec { profile = RingProfile.Flat, widthTop = 2, widthBottom = 2, thicknessTop = 2, thicknessBottom = 2 };
            var whole = ring.CreateRim();
            ring.seats = [new GemSpec { sizeX = 4, sizeY = 4, sizeZ = 2.4, seatHeight = 2.1 }];
            var cut = ring.CreateRim();
            Require(whole.Count == 2 && cut.Count is 2 or 4, $"{whole.Count} lines became {cut.Count}");
            var body = ring.Build()[0];
            var centers = new MilgrainSpec { paths = cut }.Build().SelectMany(line => line.Faces).Select(face => face.GetBoundingBox(true).Center).ToList();
            var worst = centers.Max(center => center.DistanceTo(body.ClosestPoint(center)));
            Require(worst < 0.01, $"a bead is {worst:0.000} mm away");
            Require(centers.Count < new MilgrainSpec { paths = whole }.Build().Sum(line => line.Faces.Count), "no bead was left out");

            return $"{centers.Count} beads";
        });

        check("Bead depth and spacing", () =>
        {
            var line = new LineCurve(Point3d.Origin, new Point3d(10, 0, 0));
            var spec = new MilgrainSpec { beadSize = 0.4, depth = 0.1, spacing = 0.5, paths = [EdgeTools.CreatePath(line, null)] };
            var beads = spec.Build()[0];
            Require(beads.Faces.Count == 21, $"{beads.Faces.Count} beads");
            var box = beads.GetBoundingBox(true);
            Require(Math.Abs(box.Min.Z + 0.1) < 0.005 && Math.Abs(box.Max.Z - 0.3) < 0.005, $"z {box.Min.Z:0.000}..{box.Max.Z:0.000}");

            return "21 beads";
        });

        check("Beads along a mesh edge", () =>
        {
            var mesh = Mesh.CreateFromCylinder(new Cylinder(new Circle(3), 2), 1, 48);
            mesh.Vertices.CombineIdentical(true, true);
            mesh.FaceNormals.ComputeFaceNormals();
            var edge = Enumerable.Range(0, mesh.TopologyEdges.Count).First(i => Math.Abs(mesh.TopologyEdges.EdgeLine(i).FromZ - 2) < 1e-6 && Math.Abs(mesh.TopologyEdges.EdgeLine(i).ToZ - 2) < 1e-6 && mesh.TopologyEdges.EdgeLine(i).Length < 1);
            var path = EdgeTools.FollowMeshEdge(mesh, edge);
            var curve = path.curve.ToCurve();
            Require(curve.IsClosed && Math.Abs(curve.GetLength() - Math.PI * 6) < 0.05, $"length {curve.GetLength():0.00}, closed {curve.IsClosed}");
            var beads = new MilgrainSpec { paths = [path] }.Build()[0];

            return $"{beads.Faces.Count} beads";
        });
    }

    /// <summary>Ring with split shoulders for a gem of 5.55 x 7.1 mm.</summary>
    private static RingSpec CreateShoulderRing(double bottom)
    {
        var ring = new RingSpec { size = 8.25, profile = RingProfile.Flat, widthTop = 2.2, widthBottom = bottom, thicknessTop = 1.4, thicknessBottom = 1.7, hasShoulders = true };
        ring.FitShoulders(new GemSpec { shape = GemShape.EmeraldCut, sizeX = 5.55, sizeY = 7.1, sizeZ = 3.85 }, 4.4, 0.67);

        return ring;
    }

    /// <summary>S shaped line with a curl at both ends.</summary>
    private static EngravingSpec CreateScroll(double half, double depth = 0.2)
    {
        var points = new List<Point3d>();

        for (var i = 0; i <= 24; i++)
        {
            var turn = i / 24.0 * Math.PI * 2.5;
            var radius = half * (0.35 + 0.65 * i / 24.0) * 0.75;
            points.Add(new Point3d(-half * 1.2 + Math.Cos(turn) * radius, Math.Sin(turn) * radius, 0));
        }

        var curl = Curve.CreateInterpolatedCurve(points, 3);
        var branch = Curve.CreateInterpolatedCurve([points[^6], new Point3d(half, half * 0.3, 0), new Point3d(half * 2, half * 0.8, 0)], 3);
        var engraving = new EngravingSpec { depth = depth, lineWidth = 0.15 };
        engraving.SetCurves([curl, branch]);

        return engraving;
    }

    /// <summary>Largest distance from the engraved ring into the plain one.</summary>
    private static double DeepestPoint(Brep plain, Brep engraved)
    {
        return engraved.Vertices.Max(vertex => vertex.Location.DistanceTo(plain.ClosestPoint(vertex.Location)));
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