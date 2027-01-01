using System.Drawing;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Nodes;

/// <summary>Creates prongs around a gem. They can bend into a rail.</summary>
public sealed class ProngsComponent() : JewelComponent("Prongs", "Prongs", "Creates prongs around a gem, straight or bent into a rail")
{
    public override Guid ComponentGuid => new("5B0E6B7A-8C0D-4C55-9C1E-3F5B7C2A1D02");

    protected override Bitmap Icon => NodeIcons.Prongs();

    protected override void RegisterInputParams(GH_InputParamManager inputs)
    {
        inputs.AddGenericParameter("Gem", "G", "Gem output of the Gem component", GH_ParamAccess.item);
        var rails = inputs.AddGenericParameter("Rails", "R", "Rails output of the Gallery Rails component. Only needed to connect the prongs", GH_ParamAccess.item);
        inputs[rails].Optional = true;
        var connect = inputs.AddIntegerParameter("Connect to", "To", "Rail the prongs bend into: -1 = none, 0 = base rail, 1 = top rail, 2 = next rail", GH_ParamAccess.item, ProngSpec.noRail);
        var choice = (Param_Integer)inputs[connect];
        choice.AddNamedValue("None", ProngSpec.noRail);
        choice.AddNamedValue("Base rail", 0);
        choice.AddNamedValue("Rail 1", 1);
        choice.AddNamedValue("Rail 2", 2);
        inputs.AddNumberParameter("Bend start", "BS", "Distance from the girdle down to the bend in mm. 0 picks a place by itself", GH_ParamAccess.item, 0);
        var count = inputs.AddIntegerParameter("Count", "N", "Number of evenly spaced prongs. Leave empty to follow the gem shape", GH_ParamAccess.item);
        inputs[count].Optional = true;
        var angles = inputs.AddNumberParameter("Angles", "A", "Angle of each prong in degrees. Used in place of the count", GH_ParamAccess.list);
        inputs[angles].Optional = true;
        AddOptionalNumber(inputs, "Diameter", "D", "Prong diameter in mm");
        AddOptionalNumber(inputs, "Above girdle", "U", "Length above the girdle in mm");
        AddOptionalNumber(inputs, "Below girdle", "L", "Length below the girdle in mm. Not used by connected prongs");
        AddOptionalNumber(inputs, "Depth", "I", "How far the prong goes into the gem in mm");
        inputs.AddNumberParameter("Foot taper", "T", "Narrows the foot, from 0 to 0.9", GH_ParamAccess.item, 0);
        AddChoice(inputs, "Cap", "C", "Shape of the top", ProngCap.Round);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager outputs)
    {
        outputs.AddBrepParameter("Solids", "B", "One solid per prong", GH_ParamAccess.list);
    }

    /// <summary>Builds the prongs.</summary>
    protected override void Solve(IGH_DataAccess access)
    {
        if (ReadPart<GemSpec>(access, 0, "Gem") is not { } source)
        {
            return;
        }

        var prongs = ProngSpec.CreateFor((GemSpec)source.Value);
        prongs.connectTo = Read(access, 2, ProngSpec.noRail);
        prongs.bendStart = Read(access, 3, 0.0);
        prongs.angles = ReadAngles(access, prongs.angles);
        prongs.diameter = Read(access, 6, prongs.diameter);
        prongs.above = Read(access, 7, prongs.above);
        prongs.below = Read(access, 8, prongs.below);
        prongs.depth = Read(access, 9, prongs.depth);
        prongs.taper = Read(access, 10, 0.0);
        prongs.cap = ReadChoice<ProngCap>(access, 11, "Cap");

        if (ReadPart<RailSpec>(access, 1, "Rails") is { } carrier)
        {
            source.plane.RemapToPlaneSpace(carrier.plane.Origin, out var shift);
            prongs.rails = carrier.Value.Copy<RailSpec>();
            prongs.railShift = [shift.X / UnitScale(), shift.Y / UnitScale(), shift.Z / UnitScale()];
        }

        access.SetDataList(0, Build(prongs, source.plane));
    }

    /// <summary>Returns the given angles, an even spread for a count, or the angles that suit the shape.</summary>
    private static List<double> ReadAngles(IGH_DataAccess access, List<double> fallback)
    {
        var angles = new List<double>();

        if (access.GetDataList(5, angles) && angles.Count > 0)
        {
            return angles;
        }

        var count = Read(access, 4, 0);

        if (count is < 0 or > 60)
        {
            throw new ArgumentException("Count must be between 1 and 60.");
        }

        return count == 0 ? fallback : ProngSpec.EvenAngles(count);
    }
}
