using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>Cuts patterns from the document into a ring.</summary>
public static class EngravingAssembly
{
    /// <summary>Adds a pattern to a ring.</summary>
    public static List<Guid> Add(RhinoDoc doc, RhinoObject ringItem, EngravingSpec engraving)
    {
        if (JewelData.From(ringItem.Geometry)?.ReadSpec() is not RingSpec ring)
        {
            throw new ArgumentException("Select one JustGems ring.");
        }

        ring.engravings.Add(engraving);

        return JewelDocument.Update(doc, ringItem, ring);
    }

    /// <summary>Lays drawn curves flat in millimeters. The plane they were drawn on is found from the curves.</summary>
    public static List<Curve> Flatten(RhinoDoc doc, IReadOnlyList<Curve> curves, Plane drawingPlane)
    {
        const double flat = 0.01;
        var scale = JewelDocument.UnitScale(doc);

        foreach (var plane in new[] { drawingPlane, Plane.WorldXY, new Plane(Point3d.Origin, Vector3d.XAxis, Vector3d.ZAxis), new Plane(Point3d.Origin, Vector3d.YAxis, Vector3d.ZAxis) })
        {
            var copies = curves.Select(curve =>
            {
                var copy = curve.DuplicateCurve();
                copy.Transform(Transform.Scale(Point3d.Origin, 1 / scale) * Transform.PlaneToPlane(plane, Plane.WorldXY));

                return copy;
            }).ToList();
            var box = BoundingBox.Empty;
            copies.ForEach(copy => box.Union(copy.GetBoundingBox(true)));

            if (box.Max.Z - box.Min.Z < flat)
            {
                return copies.Select(copy => Curve.ProjectToPlane(copy, Plane.WorldXY)).ToList();
            }
        }

        throw new ArgumentException("The pattern curves must lie in one flat plane, such as the Top or Front view.");
    }
}