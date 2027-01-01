using JustGems.Core;
using Rhino;
using Rhino.DocObjects;

namespace JustGems.Model;

/// <summary>Puts a bezel on a gem that is already in the document.</summary>
public static class BezelAssembly
{
    /// <summary>
    /// Adds a bezel to a gem. When it replaces the old setting, the prongs, rails and bezels of this gem are removed in the same undo step.
    /// </summary>
    public static List<Guid> Add(RhinoDoc doc, RhinoObject gemItem, BezelSpec bezel, bool replaces)
    {
        var data = JewelData.From(gemItem.Geometry);

        if (data?.ReadSpec() is not GemSpec gem)
        {
            throw new ArgumentException("Select one JustGems gem.");
        }

        bezel.gem = gem.Copy<GemSpec>();
        var ringItem = ClusterAssembly.FindRing(doc, gem, data.plane);

        if (ringItem is not null)
        {
            ClusterLayout.FitSetting((RingSpec)JewelData.From(ringItem.Geometry)!.ReadSpec()!, gem, bezel);
        }

        // A wrong value stops here, before anything is removed.
        bezel.Build();
        var undo = doc.BeginUndoRecord("JustGems bezel");

        try
        {
            var followers = replaces ? JewelDocument.FindFollowers(doc, gem, data.plane) : [];
            var oldBezel = followers.FirstOrDefault(part => part.spec is BezelSpec).item;

            foreach (var (item, _) in followers.Where(part => part.item != oldBezel))
            {
                JewelDocument.FindMembers(doc, item).ForEach(member => doc.Objects.Delete(member.Id, true));
            }

            // A bezel that is there is changed in place, so the beads on it stay.
            if (oldBezel is not null)
            {
                return JewelDocument.Update(doc, oldBezel, bezel);
            }

            var ids = JewelDocument.Add(doc, bezel, data.plane);

            // On a ring with several gems the neighbors make room for the wall.
            return ringItem is null ? ids : ClusterAssembly.UpdateHolder(doc, ringItem, doc.Objects.FindId(ids[0]), bezel);
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }
}