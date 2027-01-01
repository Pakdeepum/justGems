using Rhino.Geometry;
using Rhino.Geometry.Intersect;

namespace JustGems.Core;

/// <summary>Shared helpers that turn profiles and faces into closed solids.</summary>
public static class SolidTools
{
    /// <summary>Revolves a profile in the XZ plane around the Z axis.</summary>
    public static Brep Revolve(Curve profile)
    {
        var faces = new List<Brep>();

        foreach (var segment in profile.DuplicateSegments())
        {
            var surface = RevSurface.Create(segment, new Line(Point3d.Origin, Vector3d.ZAxis, 1));
            faces.Add(Brep.CreateFromRevSurface(surface, false, false));
        }

        return JoinSolid(faces, "revolved profile");
    }

    /// <summary>Joins faces and makes sure the result is closed and faces outward.</summary>
    public static Brep JoinSolid(IEnumerable<Brep> faces, string label)
    {
        var joined = Brep.JoinBreps(faces, 1e-3);

        if (joined is null || joined.Length != 1 || !joined[0].IsSolid)
        {
            throw new InvalidOperationException($"The {label} did not close into a solid.");
        }

        return FaceOutward(joined[0]);
    }

    /// <summary>Cuts a gem out of a metal part. A part that does not reach the gem stays as it is.</summary>
    public static List<Brep> CutGem(Brep metal, Brep gem)
    {
        Intersection.BrepBrep(metal, gem, 1e-3, out var touching, out _);

        if (touching is null || touching.Length == 0)
        {
            return [metal];
        }

        // Facets that almost meet an edge of the metal can need another tolerance.
        foreach (var tolerance in new[] { 1e-3, 1e-4, 1e-2 })
        {
            var pieces = Brep.CreateBooleanDifference([metal], [gem], tolerance);

            if (pieces is null || pieces.Length == 0 || pieces.Any(piece => !piece.IsValid || !piece.IsSolid))
            {
                continue;
            }

            // Thin chips that the gem cuts loose are not part of the setting.
            var volumes = pieces.Select(piece => Math.Abs(piece.GetVolume())).ToList();

            return pieces.Where((_, i) => volumes[i] > volumes.Max() * 0.01).Select(FaceOutward).ToList();
        }

        throw new InvalidOperationException("The gem could not be cut out of the metal. Try a slightly different position or width.");
    }

    /// <summary>Removes solids from other solids. Solids that do not touch stay as they are.</summary>
    public static List<Brep> Subtract(List<Brep> solids, List<Brep> cutters)
    {
        foreach (var tolerance in new[] { 1e-3, 1e-4, 1e-2 })
        {
            var pieces = Brep.CreateBooleanDifference(solids, cutters, tolerance);

            if (pieces is not null && pieces.Length > 0 && pieces.All(piece => piece.IsValid && piece.IsSolid))
            {
                return pieces.Select(FaceOutward).ToList();
            }
        }

        throw new InvalidOperationException("The cut did not work at this place. Try a slightly different size, depth or position.");
    }

    /// <summary>Flips a solid whose normals point inward.</summary>
    public static Brep FaceOutward(Brep brep)
    {
        if (brep.SolidOrientation == BrepSolidOrientation.Inward)
        {
            brep.Flip();
        }

        return brep;
    }
}
