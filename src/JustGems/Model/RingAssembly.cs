using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>Object ids of a finished ring with one gem.</summary>
public sealed record SolitaireParts(Guid ring, Guid gem, List<Guid> settings);

/// <summary>Puts gems and their settings on rings.</summary>
public static class RingAssembly
{
    /// <summary>Adds a ring with a gem and its setting. It is placed beside the parts that are already there.</summary>
    public static SolitaireParts AddSolitaire(RhinoDoc doc, SolitaireSpec spec)
    {
        var (seat, settings) = spec.CreateParts();

        // Everything is built once before the document changes, so a wrong value leaves nothing half done.
        foreach (var part in settings.Concat([spec.ring, spec.gem]))
        {
            part.Build().ForEach(brep => brep.Dispose());
        }

        var ringPlane = FindFreePlane(doc, spec.ring);
        var gemPlane = Raise(doc, ringPlane, seat.girdleHeight);
        var undo = doc.BeginUndoRecord("JustGems solitaire");

        try
        {
            var ring = JewelDocument.Add(doc, spec.ring, ringPlane)[0];
            var gem = JewelDocument.Add(doc, spec.gem, gemPlane)[0];

            return new SolitaireParts(ring, gem, settings.Select(part => JewelDocument.Add(doc, part, gemPlane)[0]).ToList());
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }

    /// <summary>Moves a gem with its prongs and rails to the top of a ring and fits their length to the band.</summary>
    public static void SeatGem(RhinoDoc doc, RhinoObject gemObject, RhinoObject ringObject, double lift)
    {
        var gemData = JewelData.From(gemObject.Geometry);
        var ringData = JewelData.From(ringObject.Geometry);

        if (gemData?.ReadSpec() is not GemSpec gem || ringData?.ReadSpec() is not RingSpec ring)
        {
            throw new ArgumentException("Select one JustGems gem and one JustGems ring.");
        }

        if (gem.ringId != Guid.Empty)
        {
            throw new ArgumentException("This gem is part of a ring with several gems. Change its position in the panel.");
        }

        var seat = RingSeat.Create(ring, gem, lift);
        var plane = Raise(doc, ringData.plane, seat.girdleHeight);
        var followers = JewelDocument.FindFollowers(doc, gem, gemData.plane);
        var rails = followers.Select(follower => follower.spec).OfType<RailSpec>().FirstOrDefault();
        var undo = doc.BeginUndoRecord("JustGems seat gem");

        try
        {
            JewelDocument.Rebuild(doc, gemObject, gem, plane);

            if (ring.hasShoulders && ring.shouldersFollowGem)
            {
                var wall = followers.Select(follower => follower.spec).OfType<BezelSpec>().FirstOrDefault()?.thickness ?? 0.5;
                ring.FitShoulders(gem, seat.girdleHeight - ring.InsideDiameter() / 2, wall);
                JewelDocument.Rebuild(doc, ringObject, ring, ringData.plane);
            }

            foreach (var (item, spec) in followers)
            {
                if (spec is RailSpec railSpec)
                {
                    seat.Apply(railSpec);
                }

                if (spec is BezelSpec bezel)
                {
                    seat.Apply(bezel);
                }

                if (spec is ProngSpec prongSpec)
                {
                    seat.Apply(prongSpec, rails?.height ?? 0);
                }

                JewelDocument.Rebuild(doc, item, spec, plane);
            }

            MilgrainAssembly.Follow(doc);
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }

    /// <summary>Fits the shoulders of a ring to the gem that stands on it.</summary>
    internal static void FitToGem(RhinoDoc doc, Plane ringPlane, RingSpec oldRing, RingSpec newRing)
    {
        foreach (var data in JewelDocument.FindParts(doc).Select(item => JewelData.From(item.Geometry)!))
        {
            if (data.ReadSpec() is not GemSpec gem || gem.ringId != Guid.Empty || !IsOnTop(doc, ringPlane, data.plane))
            {
                continue;
            }

            // The setting moves with the outside of the ring.
            var height = (data.plane.Origin - ringPlane.Origin) * ringPlane.ZAxis / JewelDocument.UnitScale(doc);
            var girdle = height + newRing.OutsideRadius() - oldRing.OutsideRadius() - newRing.InsideDiameter() / 2;
            var wall = JewelDocument.FindFollowers(doc, gem, data.plane).Select(follower => follower.spec).OfType<BezelSpec>().FirstOrDefault()?.thickness ?? 0.5;
            newRing.FitShoulders(gem, girdle, wall);

            return;
        }
    }

    /// <summary>Keeps the setting on top of a ring whose size or thickness changed.</summary>
    internal static void FollowRing(RhinoDoc doc, Plane ringPlane, RingSpec oldRing, RingSpec newRing)
    {
        var change = newRing.OutsideRadius() - oldRing.OutsideRadius();

        if (Math.Abs(change) < 1e-9)
        {
            return;
        }

        var doneObjects = new HashSet<Guid>();

        // Connected prongs are measured against their rails, so the rails move first.
        foreach (var item in JewelDocument.FindParts(doc).OrderBy(part => JewelData.From(part.Geometry)!.ReadSpec() is ProngSpec))
        {
            var data = JewelData.From(item.Geometry)!;
            var spec = data.ReadSpec();

            if (spec?.BaseGem() is null || !IsOnTop(doc, ringPlane, data.plane) || doneObjects.Contains(item.Id))
            {
                continue;
            }

            doneObjects.UnionWith(JewelDocument.FindMembers(doc, item).Select(member => member.Id));
            doneObjects.UnionWith(JewelDocument.Rebuild(doc, item, spec, Raise(doc, data.plane, change)));
        }
    }

    /// <summary>True when a part stands upright on the top axis of a ring.</summary>
    private static bool IsOnTop(RhinoDoc doc, Plane ringPlane, Plane partPlane)
    {
        var offset = partPlane.Origin - ringPlane.Origin;
        var tolerance = 1e-3 * JewelDocument.UnitScale(doc);

        return Math.Abs(offset * ringPlane.XAxis) < tolerance
            && Math.Abs(offset * ringPlane.YAxis) < tolerance
            && offset * ringPlane.ZAxis > 0
            && partPlane.ZAxis.IsParallelTo(ringPlane.ZAxis, 1e-3) == 1;
    }

    /// <summary>Moves a plane along its own Z axis by millimeters.</summary>
    private static Plane Raise(RhinoDoc doc, Plane plane, double height)
    {
        plane.Origin += plane.ZAxis * (height * JewelDocument.UnitScale(doc));

        return plane;
    }

    /// <summary>Returns the world origin, or a spot to the right of the existing parts.</summary>
    internal static Plane FindFreePlane(RhinoDoc doc, RingSpec ring)
    {
        var box = BoundingBox.Empty;
        JewelDocument.FindParts(doc).ForEach(item => box.Union(item.Geometry.GetBoundingBox(true)));
        var plane = Plane.WorldXY;

        if (box.IsValid)
        {
            plane.Origin = new Point3d(box.Max.X + (ring.OutsideRadius() + 5) * JewelDocument.UnitScale(doc), 0, 0);
        }

        return plane;
    }
}
