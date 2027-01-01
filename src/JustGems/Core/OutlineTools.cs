using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Helpers for the flat outlines that rails and bezels are made from.</summary>
public static class OutlineTools
{
    /// <summary>Extrudes the area between two outlines. The given level is the middle of the band.</summary>
    public static Brep BuildBand(Curve outer, Curve inner, double middle, double bandHeight)
    {
        var flat = Brep.CreatePlanarBreps([outer, inner], 1e-3);

        if (flat is null || flat.Length != 1)
        {
            throw new InvalidOperationException("The outline is not usable. Try a smaller width or offset.");
        }

        var band = flat[0].Faces[0].CreateExtrusion(new LineCurve(Point3d.Origin, new Point3d(0, 0, bandHeight)), true);

        if (band is null || !band.IsSolid)
        {
            throw new InvalidOperationException("The band did not close into a solid.");
        }

        band.Translate(0, 0, middle - bandHeight / 2);

        return SolidTools.FaceOutward(band);
    }

    /// <summary>Offsets an outline, outward for a positive value.</summary>
    public static Curve Offset(Curve outline, double value)
    {
        if (Math.Abs(value) < 1e-6)
        {
            return outline.DuplicateCurve();
        }

        // A counter-clockwise curve is offset to its right, which is outward.
        var pieces = outline.Offset(Plane.WorldXY, value, 1e-4, CurveOffsetCornerStyle.Sharp);
        var joined = pieces is null ? [] : Curve.JoinCurves(pieces, 1e-3);
        var sourceArea = AreaOf(outline);
        var result = joined.Where(curve => curve.IsClosed).OrderByDescending(AreaOf).FirstOrDefault();

        if (result is null || (AreaOf(result) > sourceArea) != (value > 0))
        {
            throw new InvalidOperationException("The metal could not follow the girdle. Try a smaller width or offset.");
        }

        return result;
    }

    /// <summary>Area inside a closed flat curve.</summary>
    private static double AreaOf(Curve curve)
    {
        return AreaMassProperties.Compute(curve)?.Area ?? 0;
    }
}
