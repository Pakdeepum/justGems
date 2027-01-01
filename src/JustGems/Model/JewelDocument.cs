using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>Adds JustGems parts to a Rhino document and rebuilds them when their parameters change.</summary>
public static class JewelDocument
{
    /// <summary>True while JustGems itself is replacing objects.</summary>
    public static bool isUpdating { get; private set; }

    /// <summary>Adds a new part and returns the ids of its objects.</summary>
    public static List<Guid> Add(RhinoDoc doc, JewelSpec spec, Plane plane)
    {
        LinkRails(doc, spec, plane);

        return Insert(doc, spec, BuildInDocument(doc, spec, plane, Guid.NewGuid()));
    }

    /// <summary>Puts the finished solids of a new part into the document.</summary>
    internal static List<Guid> Insert(RhinoDoc doc, JewelSpec spec, List<Brep> breps)
    {
        var attributes = new ObjectAttributes { LayerIndex = FindLayer(doc, spec.LayerName()), Name = spec.LayerName() };
        ApplyColor(attributes, spec);
        var ids = breps.Select(brep => doc.Objects.AddBrep(brep, attributes)).ToList();
        GroupObjects(doc, ids);

        return ids;
    }

    /// <summary>
    /// Rebuilds a part with new parameters. When the part is a gem, the prongs and rails that sit on it
    /// are rebuilt as well. When it is a ring, the setting on top of it moves with the new size.
    /// </summary>
    public static List<Guid> Update(RhinoDoc doc, RhinoObject member, JewelSpec spec)
    {
        var undo = doc.BeginUndoRecord("JustGems edit");

        try
        {
            var ids = Change(doc, member, spec);
            MilgrainAssembly.Follow(doc);

            return ids;
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }

    /// <summary>Rebuilds a part and the parts that depend on it.</summary>
    private static List<Guid> Change(RhinoDoc doc, RhinoObject member, JewelSpec spec)
    {
        var data = JewelData.From(member.Geometry) ?? throw new ArgumentException("This object was not made by JustGems.");

        if (UpdateCluster(doc, member, data, spec) is { } changed)
        {
            return changed;
        }

        var oldSpec = data.ReadSpec();
        var plane = data.plane;

        if (oldSpec is RingSpec before && spec is RingSpec { hasShoulders: true, shouldersFollowGem: true } after)
        {
            RingAssembly.FitToGem(doc, plane, before, after);
        }

        var ids = Rebuild(doc, member, spec, plane);

        if (oldSpec is GemSpec oldGem && spec is GemSpec newGem)
        {
            UpdateFollowers(doc, oldGem, plane, newGem, plane);
        }

        if (spec is RailSpec)
        {
            UpdateConnectedProngs(doc, data.partId);
        }

        if (oldSpec is RingSpec oldRing && spec is RingSpec newRing)
        {
            RingAssembly.FollowRing(doc, plane, oldRing, newRing);
        }

        return ids;
    }

    /// <summary>Changes a part of a ring with several gems. Returns null for any other part.</summary>
    private static List<Guid>? UpdateCluster(RhinoDoc doc, RhinoObject member, JewelData data, JewelSpec spec)
    {
        switch (spec)
        {
            case GemSpec gem when ClusterAssembly.FindRing(doc, gem, data.plane) is { } ring:
                return ClusterAssembly.UpdateGem(doc, ring, member, gem);

            case ProngSpec or BezelSpec when ClusterAssembly.FindRing(doc, spec.BaseGem()!, data.plane) is { } ring:
                return ClusterAssembly.UpdateHolder(doc, ring, member, spec);

            case RingSpec newRing when ClusterAssembly.HasGems(doc, member):
                return ClusterAssembly.UpdateRing(doc, member, newRing);

            default:
                return null;
        }
    }

    /// <summary>Rebuilds prongs and rails that were sitting on a gem before it changed.</summary>
    public static void UpdateFollowers(RhinoDoc doc, GemSpec oldGem, Plane oldPlane, GemSpec newGem, Plane newPlane)
    {
        foreach (var (item, spec) in FindFollowers(doc, oldGem, oldPlane))
        {
            try
            {
                Rebuild(doc, item, Follow(spec, oldGem, newGem), newPlane);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                RhinoApp.WriteLine($"JustGems: {spec.LayerName()} could not follow the gem. {error.Message}");
            }
        }
    }

    /// <summary>Returns one object and the parameters of every prong and rail part that sits on a gem.</summary>
    public static List<(RhinoObject item, JewelSpec spec)> FindFollowers(RhinoDoc doc, GemSpec gem, Plane plane)
    {
        var gemJson = gem.ToJson();
        var doneParts = new HashSet<Guid>();
        var followers = new List<(RhinoObject, JewelSpec)>();

        foreach (var item in FindParts(doc))
        {
            var data = JewelData.From(item.Geometry)!;
            var spec = data.ReadSpec();

            if (spec is null or GemSpec || spec.BaseGem()?.ToJson() != gemJson || !IsSamePlane(doc, data.plane, plane) || !doneParts.Add(data.partId))
            {
                continue;
            }

            followers.Add((item, spec));
        }

        // Prongs can be connected to rails, so the rails are rebuilt first.
        return followers.OrderBy(follower => follower.Item2 is ProngSpec).ToList();
    }

    /// <summary>Returns the rails that belong to prongs, or null when the gem has none.</summary>
    public static JewelData? FindRails(RhinoDoc doc, ProngSpec prongs, Plane plane)
    {
        var all = FindParts(doc).Select(item => JewelData.From(item.Geometry)!).Where(data => data.ReadSpec() is RailSpec).ToList();
        var linked = all.Where(data => data.partId == prongs.railId).ToList();

        if (linked.Count == 0)
        {
            var gemJson = prongs.gem.ToJson();

            return all.FirstOrDefault(data => IsSamePlane(doc, data.plane, plane) && data.ReadSpec()!.BaseGem()!.ToJson() == gemJson);
        }

        // Copied rails keep their part id, so the ones closest to the expected place are used.
        var expected = plane.PointAt(prongs.railShift[0] * UnitScale(doc), prongs.railShift[1] * UnitScale(doc), prongs.railShift[2] * UnitScale(doc));

        return linked.MinBy(data => data.plane.Origin.DistanceTo(expected));
    }

    /// <summary>Gives connected prongs the current values and position of their rails.</summary>
    private static void LinkRails(RhinoDoc doc, JewelSpec spec, Plane plane)
    {
        if (spec is not ProngSpec prongs || prongs.connectTo == ProngSpec.noRail || FindRails(doc, prongs, plane) is not { } data)
        {
            return;
        }

        prongs.rails = (RailSpec)data.ReadSpec()!;
        prongs.railId = data.partId;
        plane.RemapToPlaneSpace(data.plane.Origin, out var shift);
        prongs.railShift = new[] { shift.X, shift.Y, shift.Z }.Select(value => Math.Round(value / UnitScale(doc), 6)).ToArray();
    }

    /// <summary>Rebuilds the prongs that are connected to rails which were edited or moved.</summary>
    public static void UpdateConnectedProngs(RhinoDoc doc, Guid railId)
    {
        var doneObjects = new HashSet<Guid>();

        foreach (var item in FindParts(doc))
        {
            var data = JewelData.From(item.Geometry)!;

            if (doneObjects.Contains(item.Id) || data.ReadSpec() is not ProngSpec prongs || prongs.connectTo == ProngSpec.noRail || prongs.railId != railId)
            {
                continue;
            }

            var members = FindMembers(doc, item);
            doneObjects.UnionWith(members.Select(member => member.Id));
            LinkRails(doc, prongs, data.plane);

            if (prongs.ToJson() == data.json)
            {
                continue;
            }

            if (members.Any(IsEditedByHand))
            {
                RhinoApp.WriteLine("JustGems: prongs that were changed by hand did not follow their rails.");
                continue;
            }

            try
            {
                doneObjects.UnionWith(Rebuild(doc, item, prongs, data.plane));
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                RhinoApp.WriteLine($"JustGems: the prongs could not follow their rails. {error.Message}");
            }
        }
    }

    /// <summary>Returns all objects in the document that JustGems made.</summary>
    public static List<RhinoObject> FindParts(RhinoDoc doc)
    {
        return doc.Objects.GetObjectList(ObjectType.Brep).Where(item => JewelData.From(item.Geometry) is not null).ToList();
    }

    /// <summary>Returns every object of the same part, such as all prongs of one gem.</summary>
    public static List<RhinoObject> FindMembers(RhinoDoc doc, RhinoObject member)
    {
        var data = JewelData.From(member.Geometry);

        if (data is null)
        {
            return [];
        }

        // A copied part keeps the part id, so the plane tells the copies apart.
        return FindParts(doc).Where(item =>
        {
            var other = JewelData.From(item.Geometry)!;

            return other.partId == data.partId && IsSamePlane(doc, other.plane, data.plane);
        }).ToList();
    }

    /// <summary>True when the solid was changed by hand after JustGems built it.</summary>
    public static bool IsEditedByHand(RhinoObject member)
    {
        var data = JewelData.From(member.Geometry);

        if (data is null || member.Geometry is not Brep brep)
        {
            return false;
        }

        // A scaled part has no known area. Gems take the scale over as a new size, other parts do not.
        if (data.builtArea <= 0)
        {
            return data.ReadSpec() is not GemSpec;
        }

        return Math.Abs(MeasureArea(brep) - data.builtArea) > data.builtArea * 1e-3;
    }

    /// <summary>Gives prongs and rails the new gem. Untouched default prong angles are refreshed for a new shape.</summary>
    internal static JewelSpec Follow(JewelSpec spec, GemSpec oldGem, GemSpec newGem)
    {
        switch (spec)
        {
            case ProngSpec prongs:

                if (prongs.angles.SequenceEqual(ProngSpec.DefaultAngles(oldGem)))
                {
                    prongs.angles = ProngSpec.DefaultAngles(newGem);
                }

                prongs.gem = newGem.Copy<GemSpec>();
                break;

            case BezelSpec bezel:
                bezel.gem = newGem.Copy<GemSpec>();
                break;

            case RailSpec rails:
                rails.gem = newGem.Copy<GemSpec>();
                break;
        }

        return spec;
    }

    /// <summary>Replaces the objects of a part, adding or removing members when their number changes.</summary>
    internal static List<Guid> Rebuild(RhinoDoc doc, RhinoObject member, JewelSpec spec, Plane plane)
    {
        LinkRails(doc, spec, plane);

        // The geometry is built first, so a wrong value leaves the document as it was.
        var breps = BuildInDocument(doc, spec, plane, JewelData.From(member.Geometry)!.partId);

        return Replace(doc, member, FindMembers(doc, member), spec, breps);
    }

    /// <summary>Puts finished solids in the place of the members of a part.</summary>
    internal static List<Guid> Replace(RhinoDoc doc, RhinoObject member, List<RhinoObject> members, JewelSpec spec, List<Brep> breps)
    {
        var attributes = member.Attributes.Duplicate();
        var hasNewColor = spec is GemSpec gem && gem.color != (JewelData.From(member.Geometry)?.ReadSpec() as GemSpec)?.color;
        var ids = new List<Guid>();
        isUpdating = true;

        try
        {
            for (var i = 0; i < breps.Count; i++)
            {
                if (i < members.Count)
                {
                    doc.Objects.Replace(members[i].Id, breps[i]);
                    ids.Add(members[i].Id);
                    continue;
                }

                attributes.ObjectId = Guid.Empty;
                ids.Add(doc.Objects.AddBrep(breps[i], attributes));
            }

            foreach (var extra in members.Skip(breps.Count))
            {
                doc.Objects.Delete(extra.Id, true);
            }

            if (hasNewColor)
            {
                ApplyColor(attributes, spec);
                ids.ForEach(id => doc.Objects.ModifyAttributes(id, attributes, true));
            }

            if (members.Count == 1 && ids.Count > 1)
            {
                GroupObjects(doc, ids);
            }
        }
        finally
        {
            isUpdating = false;
        }

        return ids;
    }

    /// <summary>Builds a part, moves it to its plane in document units and attaches the parameters.</summary>
    internal static List<Brep> BuildInDocument(RhinoDoc doc, JewelSpec spec, Plane plane, Guid partId)
    {
        var placement = Transform.PlaneToPlane(Plane.WorldXY, plane) * Transform.Scale(Point3d.Origin, UnitScale(doc));
        var json = spec.ToJson();
        var breps = spec.Build();

        foreach (var brep in breps)
        {
            brep.Transform(placement);
            brep.UserData.Add(new JewelData { json = json, plane = plane, partId = partId, builtArea = MeasureArea(brep) });
        }

        return breps;
    }

    /// <summary>Copies the solids of a part to another plane without building them again.</summary>
    internal static List<Brep> MoveInDocument(List<RhinoObject> members, string json, Plane plane)
    {
        return members.Select(member =>
        {
            var brep = ((Brep)member.Geometry).DuplicateBrep();
            brep.Transform(Transform.PlaneToPlane(JewelData.From(brep)!.plane, plane));
            var data = JewelData.From(brep)!;
            data.json = json;
            data.plane = plane;

            return brep;
        }).ToList();
    }

    /// <summary>Gives a gem its own color. Without one it has the color of the layer.</summary>
    private static void ApplyColor(ObjectAttributes attributes, JewelSpec spec)
    {
        if (spec is not GemSpec gem)
        {
            return;
        }

        attributes.ColorSource = gem.color.Length > 0 ? ObjectColorSource.ColorFromObject : ObjectColorSource.ColorFromLayer;

        if (gem.color.Length > 0)
        {
            attributes.ObjectColor = System.Drawing.ColorTranslator.FromHtml(gem.color);
        }
    }

    /// <summary>Document units per millimeter.</summary>
    public static double UnitScale(RhinoDoc doc)
    {
        return RhinoMath.UnitScale(UnitSystem.Millimeters, doc.ModelUnitSystem);
    }

    /// <summary>Surface area of a solid.</summary>
    private static double MeasureArea(Brep brep)
    {
        return AreaMassProperties.Compute(brep, true, false, false, false)?.Area ?? 0;
    }

    /// <summary>Compares two planes within a small tolerance.</summary>
    internal static bool IsSamePlane(RhinoDoc doc, Plane a, Plane b)
    {
        return a.Origin.DistanceTo(b.Origin) < 1e-4 * UnitScale(doc) && a.ZAxis.IsParallelTo(b.ZAxis, 1e-4) == 1 && a.XAxis.IsParallelTo(b.XAxis, 1e-4) == 1;
    }

    /// <summary>Groups the members of a part so they are picked together.</summary>
    private static void GroupObjects(RhinoDoc doc, List<Guid> ids)
    {
        if (ids.Count > 1)
        {
            doc.Groups.Add(ids);
        }
    }

    /// <summary>Returns the layer of a part type and creates it when it is missing.</summary>
    private static int FindLayer(RhinoDoc doc, string name)
    {
        var index = doc.Layers.FindByFullPath($"JustGems::{name}", -1);

        if (index >= 0)
        {
            return index;
        }

        var parentIndex = doc.Layers.FindByFullPath("JustGems", -1);

        if (parentIndex < 0)
        {
            parentIndex = doc.Layers.Add("JustGems", System.Drawing.Color.Black);
        }

        var color = name == "Gems" ? System.Drawing.Color.DeepSkyBlue : System.Drawing.Color.Goldenrod;

        return doc.Layers.Add(new Layer { Name = name, Color = color, ParentLayerId = doc.Layers[parentIndex].Id });
    }
}
