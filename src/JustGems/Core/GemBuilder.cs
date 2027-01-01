using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Cuts gems from their girdle outline.</summary>
public static class GemBuilder
{
    private const double girdleRatio = 0.02;
    private const double tableRatio = 0.56;
    private const double starTip = 0.55;
    private const double lowerTip = 0.75;

    /// <summary>Builds the gem at the origin without rotation or flip.</summary>
    public static Brep Build(GemSpec spec)
    {
        switch (spec.shape)
        {
            case GemShape.Cabochon:
                return BuildCabochon(spec);

            case GemShape.Briolette:
                return Finish(CutBriolette(), spec);

            case GemShape.PrincessCut:
                return Finish(CutPrincess(), spec);

            case GemShape.Square:
            case GemShape.Octagon:
                return Finish(CutSteps(spec, 2, 3), spec);

            case GemShape.EmeraldCut:
                return Finish(CutSteps(spec, 3, 3), spec);

            case GemShape.Baguette:
            case GemShape.TaperedBaguette:
                return Finish(CutSteps(spec, 1, 2), spec);

            default:
                return Finish(CutBrilliant(spec), spec);
        }
    }

    /// <summary>Applies the exact size and converts to a polysurface.</summary>
    private static Brep Finish(ConvexSolid solid, GemSpec spec)
    {
        solid.Fit(spec.sizeX, spec.sizeY, spec.CrownHeight(), spec.PavilionDepth());

        return solid.ToBrep();
    }

    /// <summary>Brilliant cut with a table, stars, mains and halves that follow the outline.</summary>
    private static ConvexSolid CutBrilliant(GemSpec spec)
    {
        var outline = GemOutline.Create(spec);
        var solid = new ConvexSolid((spec.sizeX + spec.sizeY + spec.sizeZ) * 2);
        var girdle = spec.sizeZ * girdleRatio;

        // The heart has four mains on its right half. The other outlines are divided all the way around.
        var mains = spec.shape switch
        {
            GemShape.HeartShape => 4,
            GemShape.Trilliant => 6,
            _ => 8
        };
        var girdleSides = mains * 8;

        for (var i = 0; i <= girdleSides; i++)
        {
            var station = Recenter(outline.StationAt(i / (double)girdleSides), outline.focus);
            var normal = new Vector3d(station.normal.X, station.normal.Y, 0);
            solid.Cut(new Facet(normal, station.normal.X * station.point.X + station.normal.Y * station.point.Y));
        }

        if (outline.isHalf)
        {
            solid.Cut(new Facet(-Vector3d.XAxis, 0));
        }

        solid.Cut(new Facet(Vector3d.ZAxis, spec.CrownHeight()));
        CutBrilliantSide(solid, outline, mains, girdle, spec.CrownHeight(), tableRatio, starTip);
        CutBrilliantSide(solid, outline, mains, -girdle, -spec.PavilionDepth(), 0, lowerTip);

        if (outline.isHalf)
        {
            solid.MirrorAcrossX();
        }

        return solid;
    }

    /// <summary>
    /// Cuts the crown or the pavilion. Each main touches the girdle and aims at the table edge or the culet.
    /// Two neighboring mains meet in a ridge; the halves and the star run through one tip on that ridge.
    /// </summary>
    private static void CutBrilliantSide(ConvexSolid solid, GemOutline outline, int mains, double girdleZ, double endZ, double endRatio, double tipRatio)
    {
        var tipZ = girdleZ + (endZ - girdleZ) * tipRatio;

        for (var i = 0; i < mains; i++)
        {
            var first = Recenter(outline.StationAt(i / (double)mains), outline.focus);
            var second = Recenter(outline.StationAt((i + 1) / (double)mains), outline.focus);
            var firstEnd = new Point3d(first.point.X * endRatio, first.point.Y * endRatio, endZ);
            var secondEnd = new Point3d(second.point.X * endRatio, second.point.Y * endRatio, endZ);
            var firstMain = TangentFacet(first, girdleZ, firstEnd);
            var secondMain = TangentFacet(second, girdleZ, secondEnd);
            solid.Cut(firstMain);
            solid.Cut(secondMain);

            if (firstMain is not { } a || secondMain is not { } b || Meet(a, b, tipZ) is not { } tip)
            {
                continue;
            }

            foreach (var position in new[] { 0.25, 0.75 })
            {
                var half = Recenter(outline.StationAt((i + position) / mains), outline.focus);
                solid.Cut(TangentFacet(half, girdleZ, tip));
            }

            if (endRatio > 0)
            {
                solid.Cut(Facet.Through(tip, firstEnd, secondEnd));
            }
        }
    }

    /// <summary>Step cut: rows of facets parallel to the sides of the polygon.</summary>
    private static ConvexSolid CutSteps(GemSpec spec, int crownSteps, int pavilionSteps)
    {
        var polygon = GemOutline.CreatePolygon(spec);
        var solid = new ConvexSolid((spec.sizeX + spec.sizeY + spec.sizeZ) * 2);
        var girdle = spec.sizeZ * girdleRatio;
        var reach = Math.Min(spec.sizeX, spec.sizeY) / 2;
        solid.Cut(new Facet(Vector3d.ZAxis, spec.CrownHeight()));

        for (var i = 0; i < polygon.Count; i++)
        {
            var start = polygon[i];
            var side = polygon[(i + 1) % polygon.Count] - start;
            side.Unitize();
            var normal = new Vector2d(side.Y, -side.X);
            var offset = normal.X * start.X + normal.Y * start.Y;
            solid.Cut(new Facet(new Vector3d(normal.X, normal.Y, 0), offset));
            CutStepRow(solid, normal, offset, girdle, spec.CrownHeight(), reach * 0.4, crownSteps);
            CutStepRow(solid, normal, offset, -girdle, -spec.PavilionDepth(), reach, pavilionSteps);
        }

        return solid;
    }

    /// <summary>Cuts the steps of one side, steep at the girdle and flatter toward the end.</summary>
    private static void CutStepRow(ConvexSolid solid, Vector2d normal, double offset, double girdleZ, double endZ, double inset, int steps)
    {
        Point3d PointAt(int step)
        {
            var ratio = step / (double)steps;
            var distance = offset - inset * ratio;

            return new Point3d(normal.X * distance, normal.Y * distance, girdleZ + (endZ - girdleZ) * (1 - Math.Pow(1 - ratio, 1.5)));
        }

        var along = new Vector3d(-normal.Y, normal.X, 0);

        for (var step = 0; step < steps; step++)
        {
            var start = PointAt(step);
            solid.Cut(FacetAlong(start, along, PointAt(step + 1), new Vector3d(normal.X, normal.Y, 0)));
        }
    }

    /// <summary>Princess cut on a 2 x 2 square with chevron facets that fan out from the corners.</summary>
    private static ConvexSolid CutPrincess()
    {
        const double girdle = 0.03;
        const double crown = 0.4;
        const double depth = 1.05;
        var solid = new ConvexSolid(10);
        solid.Cut(new Facet(Vector3d.ZAxis, crown));

        // Each pair is the turn away from the side normal and how far the facet aims below the culet.
        var chevrons = new[] { (0.0, 1.9), (15.0, 1.45), (26.0, 1.18), (36.0, 1.0) };

        for (var side = 0; side < 4; side++)
        {
            var normal = Direction(side * 90);
            var along = Direction(side * 90 + 90);
            solid.Cut(new Facet(normal, 1));
            var girdlePoint = (Point3d)normal + Vector3d.ZAxis * girdle;
            var stepPoint = (Point3d)(normal * 0.84) + Vector3d.ZAxis * (crown * 0.65);
            var tablePoint = (Point3d)(normal * 0.68) + Vector3d.ZAxis * crown;
            solid.Cut(FacetAlong(girdlePoint, along, stepPoint, normal));
            solid.Cut(FacetAlong(stepPoint, along, tablePoint, normal));

            // Star facet over the corner ridge.
            var diagonal = Direction(side * 90 + 45);
            var acrossDiagonal = Direction(side * 90 + 135);
            var ridgePoint = (Point3d)(diagonal * (Math.Sqrt(2) * 0.9)) + Vector3d.ZAxis * (girdle + (crown * 0.65 - girdle) * 0.625);
            var starEnd = (Point3d)(diagonal * (Math.Sqrt(2) * 0.68 * 0.82)) + Vector3d.ZAxis * crown;
            solid.Cut(FacetAlong(ridgePoint, acrossDiagonal, starEnd, diagonal));

            foreach (var (turn, reach) in chevrons)
            {
                foreach (var sign in new[] { -1, 1 })
                {
                    var chevronNormal = Direction(side * 90 + sign * turn);
                    var corner = (Point3d)(normal + along * sign) - Vector3d.ZAxis * girdle;
                    var chevronAlong = Vector3d.CrossProduct(Vector3d.ZAxis, chevronNormal);
                    var apex = new Point3d(0, 0, -girdle - depth * reach);
                    solid.Cut(FacetAlong(corner, chevronAlong, apex, chevronNormal));
                }
            }
        }

        return solid;
    }

    /// <summary>Briolette: a drop with staggered rows of facets all around.</summary>
    private static ConvexSolid CutBriolette()
    {
        const int sides = 12;
        var solid = new ConvexSolid(10);

        // Both halves of the profile are arcs that start vertical at the widest point and end in a tip.
        foreach (var (height, rows, sign) in new[] { (1.9, 5, 1), (1.15, 4, -1) })
        {
            var radius = (height * height + 1) / 2;
            var endAngle = Math.Atan2(height, radius - 1);

            for (var row = 0; row <= rows; row++)
            {
                var slope = endAngle * row / rows;
                var profileX = 1 - radius + radius * Math.Cos(slope);
                var profileZ = radius * Math.Sin(slope);

                for (var i = 0; i < sides; i++)
                {
                    var around = Direction(360.0 / sides * (i + row % 2 * 0.5));
                    var normal = around * Math.Cos(slope) + Vector3d.ZAxis * (Math.Sin(slope) * sign);
                    solid.Cut(new Facet(normal, Math.Cos(slope) * profileX + Math.Sin(slope) * profileZ));
                }
            }
        }

        return solid;
    }

    /// <summary>Cabochon: a smooth dome on a low wall with a flat base.</summary>
    private static Brep BuildCabochon(GemSpec spec)
    {
        var profile = new PolyCurve();
        profile.Append(new Line(new Point3d(0, 0, -1), new Point3d(1, 0, -1)));
        profile.Append(new Line(new Point3d(1, 0, -1), new Point3d(1, 0, 0)));
        profile.Append(new Arc(new Point3d(1, 0, 0), Vector3d.ZAxis, new Point3d(0, 0, 1)));
        var brep = SolidTools.Revolve(profile);

        // Only NURBS faces can be stretched unevenly in X and Y.
        // The wall and the dome have different heights, so each vertex row is stretched on its own side of Z = 0.
        var morph = new SplitScaleMorph(spec.sizeX / 2, spec.sizeY / 2, spec.CrownHeight(), spec.PavilionDepth());
        var faces = brep.Faces.Select(face => morph.Scale(Brep.CreateFromSurface(face.ToNurbsSurface()))).ToList();

        return SolidTools.JoinSolid(faces, "cabochon");
    }

    /// <summary>Moves a station so the facets converge on the Z axis.</summary>
    private static Station Recenter(Station station, Point2d focus)
    {
        return new Station(new Point2d(station.point.X - focus.X, station.point.Y - focus.Y), station.normal);
    }

    /// <summary>Facet that touches the girdle at a station and runs through a second point.</summary>
    private static Facet? TangentFacet(Station station, double girdleZ, Point3d through)
    {
        var start = new Point3d(station.point.X, station.point.Y, girdleZ);

        return FacetAlong(start, new Vector3d(-station.normal.Y, station.normal.X, 0), through, new Vector3d(station.normal.X, station.normal.Y, 0));
    }

    /// <summary>Facet that contains a line and a point, facing the given outward direction.</summary>
    private static Facet? FacetAlong(Point3d start, Vector3d along, Point3d through, Vector3d outward)
    {
        var normal = Vector3d.CrossProduct(along, through - start);

        if (!normal.Unitize())
        {
            return null;
        }

        if (normal * outward < 0)
        {
            normal = -normal;
        }

        return new Facet(normal, normal * (Vector3d)start);
    }

    /// <summary>Point where two facets meet at a given height.</summary>
    private static Point3d? Meet(Facet a, Facet b, double z)
    {
        var determinant = a.normal.X * b.normal.Y - a.normal.Y * b.normal.X;

        if (Math.Abs(determinant) < 1e-6)
        {
            return null;
        }

        var aOffset = a.offset - a.normal.Z * z;
        var bOffset = b.offset - b.normal.Z * z;

        return new Point3d((aOffset * b.normal.Y - a.normal.Y * bOffset) / determinant, (a.normal.X * bOffset - aOffset * b.normal.X) / determinant, z);
    }

    /// <summary>Horizontal unit vector at an angle in degrees.</summary>
    private static Vector3d Direction(double degrees)
    {
        var radians = Rhino.RhinoMath.ToRadians(degrees);

        return new Vector3d(Math.Cos(radians), Math.Sin(radians), 0);
    }

    /// <summary>Scales a face that lies fully above or fully below the girdle plane.</summary>
    private sealed record SplitScaleMorph(double x, double y, double above, double below)
    {
        /// <summary>Returns the scaled face.</summary>
        public Brep Scale(Brep face)
        {
            var isAbove = face.GetBoundingBox(true).Center.Z > 0;
            face.Transform(Transform.Scale(Plane.WorldXY, x, y, isAbove ? above : below));

            return face;
        }
    }
}
