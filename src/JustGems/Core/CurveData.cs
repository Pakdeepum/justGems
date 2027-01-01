using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>A curve that can be stored with the parameters of a part.</summary>
public sealed class CurveData
{
    public int degree { get; set; }
    public List<double> knots { get; set; } = [];

    /// <summary>Control points as X, Y, Z and weight.</summary>
    public List<double[]> points { get; set; } = [];

    /// <summary>Stores a curve.</summary>
    public static CurveData From(Curve curve)
    {
        var nurbs = curve.ToNurbsCurve() ?? throw new ArgumentException("This curve cannot be used.");

        return new CurveData
        {
            degree = nurbs.Degree,
            knots = nurbs.Knots.Select(knot => Math.Round(knot, 9)).ToList(),
            points = nurbs.Points.Select(point => new[] { Math.Round(point.Location.X, 6), Math.Round(point.Location.Y, 6), Math.Round(point.Location.Z, 6), point.Weight }).ToList()
        };
    }

    /// <summary>Returns the stored curve.</summary>
    public Curve ToCurve()
    {
        var curve = new NurbsCurve(3, true, degree + 1, points.Count);

        for (var i = 0; i < knots.Count; i++)
        {
            curve.Knots[i] = knots[i];
        }

        for (var i = 0; i < points.Count; i++)
        {
            curve.Points.SetPoint(i, new Point3d(points[i][0], points[i][1], points[i][2]), points[i][3]);
        }

        return curve.IsValid ? curve : throw new InvalidOperationException("A stored curve is damaged.");
    }
}