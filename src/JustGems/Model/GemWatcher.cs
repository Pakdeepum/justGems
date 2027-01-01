using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>
/// Keeps prongs and rails on a gem that is moved, rotated or scaled with the normal Rhino tools,
/// and keeps connected prongs on rails that are moved.
/// </summary>
public static class GemWatcher
{
    private static readonly Dictionary<(uint document, Guid gem), (GemSpec gem, Plane plane)> movedGems = [];
    private static readonly HashSet<(uint document, Guid railId)> movedRails = [];
    private static readonly Dictionary<(uint document, Guid ring), Plane> movedRings = [];
    private static readonly HashSet<uint> changedDocuments = [];

    /// <summary>Starts listening to Rhino.</summary>
    public static void Start()
    {
        RhinoDoc.ReplaceRhinoObject += OnReplace;
        RhinoApp.Idle += OnIdle;
    }

    /// <summary>Remembers where a gem was and which rails changed. The document must not be changed inside this event.</summary>
    private static void OnReplace(object? sender, RhinoReplaceObjectEventArgs e)
    {
        if (JewelDocument.isUpdating || e.Document.UndoActive || e.Document.RedoActive)
        {
            return;
        }

        var data = JewelData.From(e.OldRhinoObject?.Geometry);

        if (data is not null)
        {
            changedDocuments.Add(e.Document.RuntimeSerialNumber);
        }

        switch (data?.ReadSpec())
        {
            case GemSpec gem:
                movedGems.TryAdd((e.Document.RuntimeSerialNumber, e.ObjectId), (gem, data.plane));
                break;

            case RingSpec:
                movedRings.TryAdd((e.Document.RuntimeSerialNumber, e.ObjectId), data.plane);
                break;

            case RailSpec:
                movedRails.Add((e.Document.RuntimeSerialNumber, data.partId));
                break;
        }
    }

    /// <summary>Lets all parts follow once Rhino has finished the command, as one undo step for each document.</summary>
    private static void OnIdle(object? sender, EventArgs e)
    {
        if (changedDocuments.Count == 0 || Rhino.Commands.Command.InCommand())
        {
            return;
        }

        var records = changedDocuments.Select(RhinoDoc.FromRuntimeSerialNumber).OfType<RhinoDoc>()
            .Select(doc => (doc, undo: doc.BeginUndoRecord("JustGems follow"))).ToList();
        changedDocuments.Clear();

        try
        {
            FollowChanges(records.Select(record => record.doc).ToList());
        }
        finally
        {
            records.ForEach(record => record.doc.EndUndoRecord(record.undo));
        }
    }

    /// <summary>Rebuilds the parts of moved rings, gems and rails, and then the beads on them.</summary>
    private static void FollowChanges(List<RhinoDoc> documents)
    {
        var pendingGems = movedGems.ToList();
        var pendingRails = movedRails.ToList();
        var pendingRings = movedRings.ToList();
        movedRings.Clear();
        movedGems.Clear();
        movedRails.Clear();

        foreach (var (key, oldPlane) in pendingRings)
        {
            var doc = RhinoDoc.FromRuntimeSerialNumber(key.document);
            var ring = doc?.Objects.FindId(key.ring);

            if (doc is not null && ring is not null && ClusterAssembly.HasGems(doc, ring))
            {
                RunUndoable(doc, "JustGems follow ring", () => ClusterAssembly.FollowMovedRing(doc, ring, oldPlane));
            }
        }

        foreach (var (key, old) in pendingGems)
        {
            var doc = RhinoDoc.FromRuntimeSerialNumber(key.document);
            var data = JewelData.From(doc?.Objects.FindId(key.gem)?.Geometry);

            if (doc is null || data?.ReadSpec() is not GemSpec gem)
            {
                continue;
            }

            if (ClusterAssembly.FindRing(doc, gem, data.plane) is { } ring)
            {
                RunUndoable(doc, "JustGems follow gem", () => ClusterAssembly.FollowMovedGem(doc, ring, doc.Objects.FindId(key.gem), old.gem, old.plane));
                continue;
            }

            RunUndoable(doc, "JustGems follow gem", () => JewelDocument.UpdateFollowers(doc, old.gem, old.plane, gem, data.plane));
        }

        foreach (var (document, railId) in pendingRails)
        {
            var doc = RhinoDoc.FromRuntimeSerialNumber(document);

            if (doc is not null)
            {
                RunUndoable(doc, "JustGems follow rails", () => JewelDocument.UpdateConnectedProngs(doc, railId));
            }
        }

        // The beads come last, because the parts above can move the metal they sit on.
        foreach (var doc in documents.Where(MilgrainAssembly.HasBeads))
        {
            RunUndoable(doc, "JustGems follow beads", () => MilgrainAssembly.Follow(doc));
        }
    }

    /// <summary>Runs a change as one undo step.</summary>
    private static void RunUndoable(RhinoDoc doc, string name, Action change)
    {
        var undo = doc.BeginUndoRecord(name);

        try
        {
            change();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine($"JustGems: {error.Message}");
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }
}
