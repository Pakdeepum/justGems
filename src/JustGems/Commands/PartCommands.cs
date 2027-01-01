using JustGems.Core;
using JustGems.Model;
using JustGems.UI;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Input;
using Rhino.Input.Custom;
using Rhino.UI;

namespace JustGems.Commands;

/// <summary>Shared steps of the commands that add a part.</summary>
public abstract class PartCommand : Command
{
    /// <summary>Adds the part, selects it so the panel shows its values, and reports wrong values.</summary>
    protected static Result AddPart(RhinoDoc doc, JewelSpec spec, Plane plane)
    {
        try
        {
            var ids = JewelDocument.Add(doc, spec, plane);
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

    /// <summary>Asks for a gem, or uses the one that is already selected.</summary>
    protected static JewelData? PickGem()
    {
        using var getter = new GetObject();
        getter.SetCommandPrompt("Select a JustGems gem");
        getter.GeometryFilter = ObjectType.Brep;
        getter.SubObjectSelect = false;
        getter.SetCustomGeometryFilter((_, geometry, _) => JewelData.From(geometry)?.ReadSpec() is GemSpec);
        getter.Get();

        return getter.CommandResult() == Result.Success ? JewelData.From(getter.Object(0).Object()?.Geometry) : null;
    }
}

/// <summary>Adds a gem with a chosen shape and size.</summary>
public sealed class JGGem : PartCommand
{
    private static GemSpec lastGem = new();

    public override string EnglishName => "JGGem";

    /// <summary>Asks for the position while the shape and size can be changed as options.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var spec = lastGem.Copy<GemSpec>();

        while (true)
        {
            using var getter = new GetPoint();
            getter.SetCommandPrompt("Gem position. Press Enter for the origin");
            getter.AcceptNothing(true);
            var binder = new OptionBinder(getter);
            binder.AddChoice("Shape", spec.shape, value => spec.shape = value);
            binder.AddNumber("X", spec.sizeX, value => spec.sizeX = value);
            binder.AddNumber("Y", spec.sizeY, value => spec.sizeY = value);
            binder.AddNumber("Z", spec.sizeZ, value => spec.sizeZ = value);
            var preview = BuildPreview(doc, spec);
            getter.DynamicDraw += (_, e) =>
            {
                var plane = e.Viewport.ConstructionPlane();
                plane.Origin = e.CurrentPoint;
                e.Display.PushModelTransform(Transform.PlaneToPlane(Plane.WorldXY, plane));
                preview.ForEach(brep => e.Display.DrawBrepWires(brep, System.Drawing.Color.DeepSkyBlue));
                e.Display.PopModelTransform();
            };
            var result = getter.Get();

            if (result == GetResult.Option)
            {
                binder.Read();
                continue;
            }

            if (result is not (GetResult.Point or GetResult.Nothing))
            {
                return Result.Cancel;
            }

            var target = result == GetResult.Point ? getter.View().ActiveViewport.ConstructionPlane() : Plane.WorldXY;

            if (result == GetResult.Point)
            {
                target.Origin = getter.Point();
            }

            lastGem = spec;

            return AddPart(doc, spec, target);
        }
    }

    /// <summary>Builds the gem for the preview, or nothing when a size is wrong.</summary>
    private static List<Brep> BuildPreview(RhinoDoc doc, GemSpec spec)
    {
        try
        {
            var breps = spec.Build();
            breps.ForEach(brep => brep.Scale(JewelDocument.UnitScale(doc)));

            return breps;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine($"JustGems: {error.Message}");

            return [];
        }
    }
}

/// <summary>Adds prongs around a gem.</summary>
public sealed class JGProngs : PartCommand
{
    public override string EnglishName => "JGProngs";

    /// <summary>Asks for the gem and the prong values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var data = PickGem();

        if (data?.ReadSpec() is not GemSpec gem)
        {
            return Result.Cancel;
        }

        var spec = ProngSpec.CreateFor(gem);
        var isAccepted = OptionBinder.AskOptions("Prong options. Press Enter to accept", binder =>
        {
            binder.AddNumber("Count", spec.angles.Count, value => spec.angles = ProngSpec.EvenAngles(Math.Clamp((int)value, 1, 60)));
            binder.AddNumber("Diameter", spec.diameter, value => spec.diameter = value);
            binder.AddNumber("Above", spec.above, value => spec.above = value);
            binder.AddNumber("Below", spec.below, value => spec.below = value);
            binder.AddNumber("Depth", spec.depth, value => spec.depth = value);
            binder.AddNumber("Taper", spec.taper, value => spec.taper = value);
            binder.AddChoice("Cap", spec.cap, value => spec.cap = value);

            // -1 is no rail, 0 is the base rail and 1 is the top rail.
            binder.AddNumber("ConnectToRail", spec.connectTo, value => spec.connectTo = Math.Max((int)value, ProngSpec.noRail));
            binder.AddNumber("BendStart", spec.bendStart, value => spec.bendStart = value);
        });

        return isAccepted ? AddPart(doc, spec, data.plane) : Result.Cancel;
    }
}

/// <summary>Adds gallery rails under a gem.</summary>
public sealed class JGRails : PartCommand
{
    public override string EnglishName => "JGRails";

    /// <summary>Asks for the gem and the rail values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var data = PickGem();

        if (data?.ReadSpec() is not GemSpec gem)
        {
            return Result.Cancel;
        }

        var spec = RailSpec.CreateFor(gem);
        var isAccepted = OptionBinder.AskOptions("Rail options. Press Enter to accept", binder =>
        {
            binder.AddNumber("Count", spec.count, value => spec.count = (int)value);
            binder.AddNumber("Distance", spec.distance, value => spec.distance = value);
            binder.AddNumber("Spacing", spec.spacing, value => spec.spacing = value);
            binder.AddNumber("Width", spec.width, value => spec.width = value);
            binder.AddNumber("Height", spec.height, value => spec.height = value);
            binder.AddNumber("Offset", spec.offset, value => spec.offset = value);
            binder.AddToggle("BaseRail", spec.hasBase, value => spec.hasBase = value);
            binder.AddNumber("BaseTop", spec.baseRise, value => spec.baseRise = value);
            binder.AddNumber("BaseWall", spec.baseWidth, value => spec.baseWidth = value);
            binder.AddNumber("BaseHeight", spec.baseHeight, value => spec.baseHeight = value);
            binder.AddNumber("Clearance", spec.clearance, value => spec.clearance = value);
        });

        return isAccepted ? AddPart(doc, spec, data.plane) : Result.Cancel;
    }
}

/// <summary>Adds a solid ring by US size or inside diameter.</summary>
public sealed class JGRing : PartCommand
{
    private static RingSpec lastRing = new();

    public override string EnglishName => "JGRing";

    /// <summary>Asks for the ring values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var spec = lastRing.Copy<RingSpec>();
        var isAccepted = OptionBinder.AskOptions("Ring options. Press Enter to accept", binder =>
        {
            binder.AddChoice("System", spec.system, value =>
            {
                // The ring keeps its real size when the unit of the size changes.
                spec.size = Math.Round(RingSize.FromDiameter(value, spec.InsideDiameter()), 2);
                spec.system = value;
            });
            binder.AddNumber("Size", spec.size, value => spec.size = value);
            binder.AddNumber("WidthTop", spec.widthTop, value => spec.widthTop = value);
            binder.AddNumber("WidthBottom", spec.widthBottom, value => spec.widthBottom = value);
            binder.AddNumber("ThicknessTop", spec.thicknessTop, value => spec.thicknessTop = value);
            binder.AddNumber("ThicknessBottom", spec.thicknessBottom, value => spec.thicknessBottom = value);
            binder.AddChoice("Profile", spec.profile, value => spec.profile = value);
        });

        if (!isAccepted)
        {
            return Result.Cancel;
        }

        lastRing = spec;

        return AddPart(doc, spec, Plane.WorldXY);
    }
}

/// <summary>Opens the JustGems panel.</summary>
public sealed class JGPanel : Command
{
    public override string EnglishName => "JGPanel";

    /// <summary>Shows the panel.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        Panels.OpenPanel(typeof(JewelPanel).GUID);

        return Result.Success;
    }
}
