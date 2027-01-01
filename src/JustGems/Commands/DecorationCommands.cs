using JustGems.Core;
using JustGems.Model;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;

namespace JustGems.Commands;

/// <summary>Shared steps of the commands that add details to a part.</summary>
public abstract class DecorationCommand : Command
{
    /// <summary>Runs a change, selects the result and reports wrong values.</summary>
    protected static Result Run(RhinoDoc doc, Func<List<Guid>> change)
    {
        try
        {
            var ids = change();
            doc.Objects.UnselectAll();
            doc.Objects.Select(ids);
            doc.Views.Redraw();

            return Result.Success;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine($"JustGems: {error.Message}");

            return Result.Failure;
        }
    }

    /// <summary>Asks for one part of a type. A document with only one of them needs no pick.</summary>
    protected static RhinoObject? PickPart(RhinoDoc doc, string prompt, Func<JewelSpec?, bool> isWanted, bool takesOnlyOne)
    {
        var parts = JewelDocument.FindParts(doc).Where(item => isWanted(JewelData.From(item.Geometry)?.ReadSpec())).ToList();

        if (takesOnlyOne && parts.Count == 1)
        {
            return parts[0];
        }

        using var getter = new GetObject();
        getter.SetCommandPrompt(prompt);
        getter.GeometryFilter = ObjectType.Brep;
        getter.SubObjectSelect = false;
        getter.EnablePreSelect(!takesOnlyOne, true);
        getter.SetCustomGeometryFilter((_, geometry, _) => isWanted(JewelData.From(geometry)?.ReadSpec()));
        getter.Get();

        return getter.CommandResult() == Result.Success ? getter.Object(0).Object() : null;
    }
}

/// <summary>Adds a full or half bezel around a gem.</summary>
public sealed class JGBezel : DecorationCommand
{
    public override string EnglishName => "JGBezel";

    /// <summary>Asks for the gem and the bezel values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var item = PickPart(doc, "Select a JustGems gem", spec => spec is GemSpec, false);

        if (JewelData.From(item?.Geometry)?.ReadSpec() is not GemSpec gem)
        {
            return Result.Cancel;
        }

        var spec = BezelSpec.CreateFor(gem, false);
        var replaces = true;
        var isAccepted = OptionBinder.AskOptions("Bezel options. Press Enter to accept", binder =>
        {
            binder.AddToggle("HalfBezel", spec.isHalf, value => spec.isHalf = value);
            binder.AddNumber("Thickness", spec.thickness, value => spec.thickness = value);
            binder.AddNumber("Overlap", spec.overlap, value => spec.overlap = value);
            binder.AddNumber("Above", spec.above, value => spec.above = value);
            binder.AddNumber("Below", spec.below, value => spec.below = value);
            binder.AddNumber("OpenWidth", spec.openWidth, value => spec.openWidth = value);
            binder.AddNumber("OpenDepth", spec.openDepth, value => spec.openDepth = value);
            binder.AddNumber("OpenAngle", spec.openAngle, value => spec.openAngle = value);
            binder.AddToggle("ReplaceSetting", replaces, value => replaces = value);
        });

        return isAccepted ? Run(doc, () => BezelAssembly.Add(doc, item!, spec, replaces)) : Result.Cancel;
    }
}

/// <summary>Cuts a drawn pattern into a ring.</summary>
public sealed class JGEngrave : DecorationCommand
{
    public override string EnglishName => "JGEngrave";

    /// <summary>Asks for the curves, the ring and the values of the pattern.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        using var getter = new GetObject();
        getter.SetCommandPrompt("Select the flat curves of the pattern");
        getter.GeometryFilter = ObjectType.Curve;
        getter.SubObjectSelect = false;
        getter.GetMultiple(1, 0);

        if (getter.CommandResult() != Result.Success)
        {
            return getter.CommandResult();
        }

        var curves = getter.Objects().Select(reference => reference.Curve()).ToList();
        var drawingPlane = doc.Views.ActiveView.ActiveViewport.ConstructionPlane();
        var ring = PickPart(doc, "Select a JustGems ring", spec => spec is RingSpec, true);

        if (ring is null)
        {
            return Result.Cancel;
        }

        var spec = new EngravingSpec();
        var isAccepted = OptionBinder.AskOptions("Engraving options. Press Enter to accept", binder =>
        {
            binder.AddChoice("Surface", spec.surface, value => spec.surface = value);
            binder.AddNumber("Depth", spec.depth, value => spec.depth = value);
            binder.AddNumber("LineWidth", spec.lineWidth, value => spec.lineWidth = value);
            binder.AddToggle("FillArea", spec.isFilled, value => spec.isFilled = value);
            binder.AddNumber("Scale", spec.scale, value => spec.scale = value);
            binder.AddNumber("Position", spec.position, value => spec.position = value);
            binder.AddNumber("Shift", spec.shift, value => spec.shift = value);
            binder.AddNumber("Count", spec.count, value => spec.count = (int)value);
            binder.AddNumber("Step", spec.step, value => spec.step = value);
            binder.AddToggle("Mirror", spec.isMirrored, value => spec.isMirrored = value);
        });

        if (!isAccepted)
        {
            return Result.Cancel;
        }

        return Run(doc, () =>
        {
            spec.SetCurves(EngravingAssembly.Flatten(doc, curves, drawingPlane));

            return EngravingAssembly.Add(doc, ring, spec);
        });
    }
}

/// <summary>Adds a row of small beads along edges, mesh edges or curves.</summary>
public sealed class JGMilgrain : DecorationCommand
{
    private static MilgrainSpec lastBeads = new();

    public override string EnglishName => "JGMilgrain";

    /// <summary>Asks for the lines and the bead values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        using var getter = new GetObject();
        getter.SetCommandPrompt("Select edges, mesh edges or curves");
        getter.GeometryFilter = ObjectType.Curve | ObjectType.EdgeFilter | ObjectType.MeshEdge;
        getter.SubObjectSelect = true;
        getter.GroupSelect = false;
        var rimOption = getter.AddOption("WholeRim");
        var result = getter.GetMultiple(1, 0);
        RhinoObject? host = null;

        if (result == GetResult.Option && getter.OptionIndex() == rimOption)
        {
            host = PickPart(doc, "Select a JustGems ring or bezel", spec => spec is RingSpec or BezelSpec, false);

            if (host is null)
            {
                return Result.Cancel;
            }
        }
        else if (getter.CommandResult() != Result.Success)
        {
            return getter.CommandResult();
        }

        var spec = new MilgrainSpec { beadSize = lastBeads.beadSize, depth = lastBeads.depth, spacing = lastBeads.spacing };
        var isAccepted = OptionBinder.AskOptions("Bead options. Press Enter to accept", binder =>
        {
            binder.AddNumber("BeadSize", spec.beadSize, value => spec.beadSize = value);
            binder.AddNumber("Depth", spec.depth, value => spec.depth = value);
            binder.AddNumber("Spacing", spec.spacing, value => spec.spacing = value);
        });

        if (!isAccepted)
        {
            return Result.Cancel;
        }

        lastBeads = spec;

        return Run(doc, () => host is null ? AddOnPicks(doc, getter.Objects(), spec) : MilgrainAssembly.AddOnRim(doc, host, spec));
    }

    /// <summary>Adds one part of beads for every solid or mesh, and one for all free curves.</summary>
    private static List<Guid> AddOnPicks(RhinoDoc doc, ObjRef[] picks, MilgrainSpec spec)
    {
        MilgrainSpec Values() => new() { beadSize = spec.beadSize, depth = spec.depth, spacing = spec.spacing };
        var ids = new List<Guid>();
        var curves = new List<Curve>();

        foreach (var group in picks.GroupBy(pick => pick.ObjectId))
        {
            var item = group.First().Object();
            var indices = group.Select(pick => pick.GeometryComponentIndex).ToList();

            if (item.Geometry is Mesh mesh)
            {
                ids.AddRange(MilgrainAssembly.AddOnMesh(doc, mesh, indices.Where(index => index.ComponentIndexType == ComponentIndexType.MeshTopologyEdge).Select(index => index.Index), Values()));
                continue;
            }

            if (item.Geometry is Curve curve)
            {
                curves.Add(curve);
                continue;
            }

            ids.AddRange(MilgrainAssembly.AddOnEdges(doc, item, indices.Where(index => index.ComponentIndexType == ComponentIndexType.BrepEdge).Select(index => index.Index), Values()));
        }

        if (curves.Count > 0)
        {
            ids.AddRange(MilgrainAssembly.AddOnCurves(doc, curves, Values()));
        }

        return ids;
    }
}