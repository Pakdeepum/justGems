using JustGems.Core;
using JustGems.Model;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.Input.Custom;

namespace JustGems.Commands;

/// <summary>Adds a ring with one gem, prongs and rails in one step.</summary>
public sealed class JGSolitaire : Command
{
    public override string EnglishName => "JGSolitaire";

    /// <summary>Asks for the gem and ring values.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var spec = new SolitaireSpec();
        var isAccepted = OptionBinder.AskOptions("Solitaire options. Press Enter to accept", binder =>
        {
            binder.AddChoice("Shape", spec.gem.shape, value => spec.gem.shape = value);
            binder.AddNumber("X", spec.gem.sizeX, value => spec.gem.sizeX = value);
            binder.AddNumber("Y", spec.gem.sizeY, value => spec.gem.sizeY = value);
            binder.AddNumber("Z", spec.gem.sizeZ, value => spec.gem.sizeZ = value);
            binder.AddChoice("System", spec.ring.system, value =>
            {
                // The ring keeps its real size when the unit of the size changes.
                spec.ring.size = Math.Round(RingSize.FromDiameter(value, spec.ring.InsideDiameter()), 2);
                spec.ring.system = value;
            });
            binder.AddNumber("Size", spec.ring.size, value => spec.ring.size = value);
            binder.AddNumber("WidthTop", spec.ring.widthTop, value => spec.ring.widthTop = value);
            binder.AddNumber("WidthBottom", spec.ring.widthBottom, value => spec.ring.widthBottom = value);
            binder.AddNumber("ThicknessTop", spec.ring.thicknessTop, value => spec.ring.thicknessTop = value);
            binder.AddNumber("ThicknessBottom", spec.ring.thicknessBottom, value => spec.ring.thicknessBottom = value);
            binder.AddChoice("Profile", spec.ring.profile, value => spec.ring.profile = value);
            binder.AddChoice("Setting", spec.holding, value => spec.holding = value);
            binder.AddNumber("Prongs", spec.prongCount, value => spec.prongCount = (int)value);
            binder.AddNumber("Rails", spec.railCount, value => spec.railCount = (int)value);
            binder.AddToggle("BaseRail", spec.hasBase, value => spec.hasBase = value);
        });

        if (!isAccepted)
        {
            return Result.Cancel;
        }

        try
        {
            RingAssembly.AddSolitaire(doc, spec);

            return Result.Success;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine($"JustGems: {error.Message}");

            return Result.Failure;
        }
    }
}

/// <summary>Moves a gem with its prongs and rails to the top of a ring.</summary>
public sealed class JGSeat : Command
{
    public override string EnglishName => "JGSeat";

    /// <summary>Asks for the gem and the ring. A document with only one ring needs no second pick.</summary>
    protected override Result RunCommand(RhinoDoc doc, RunMode mode)
    {
        var gem = Pick<GemSpec>("Select a JustGems gem", true);

        if (gem is null)
        {
            return Result.Cancel;
        }

        var rings = JewelDocument.FindParts(doc).Where(item => JewelData.From(item.Geometry)?.ReadSpec() is RingSpec).ToList();
        var ring = rings.Count == 1 ? rings[0] : Pick<RingSpec>("Select a JustGems ring", false);

        if (ring is null)
        {
            return Result.Cancel;
        }

        try
        {
            RingAssembly.SeatGem(doc, gem, ring, RingSeat.defaultLift);

            return Result.Success;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            RhinoApp.WriteLine($"JustGems: {error.Message}");

            return Result.Failure;
        }
    }

    /// <summary>Asks for one part of a type.</summary>
    private static RhinoObject? Pick<T>(string prompt, bool usePreselected) where T : JewelSpec
    {
        using var getter = new GetObject();
        getter.SetCommandPrompt(prompt);
        getter.GeometryFilter = ObjectType.Brep;
        getter.SubObjectSelect = false;
        getter.EnablePreSelect(usePreselected, true);
        getter.SetCustomGeometryFilter((_, geometry, _) => JewelData.From(geometry)?.ReadSpec() is T);
        getter.Get();

        return getter.CommandResult() == Result.Success ? getter.Object(0).Object() : null;
    }
}
