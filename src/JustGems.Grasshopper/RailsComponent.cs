using System.Drawing;
using Grasshopper.Kernel;
using JustGems.Core;

namespace JustGems.Nodes;

/// <summary>Creates gallery rails and the base rail under a gem.</summary>
public sealed class RailsComponent() : JewelComponent("Gallery Rails", "Rails", "Creates gallery rails under a gem, with an optional base rail that is cut to the gem")
{
    public override Guid ComponentGuid => new("5B0E6B7A-8C0D-4C55-9C1E-3F5B7C2A1D03");

    protected override Bitmap Icon => NodeIcons.Rails();

    protected override void RegisterInputParams(GH_InputParamManager inputs)
    {
        inputs.AddGenericParameter("Gem", "G", "Gem output of the Gem component", GH_ParamAccess.item);
        inputs.AddIntegerParameter("Count", "N", "Number of gallery rails. 0 is allowed together with a base rail", GH_ParamAccess.item, 2);
        AddOptionalNumber(inputs, "Distance", "D", "Distance from the girdle to the first rail in mm");
        AddOptionalNumber(inputs, "Spacing", "S", "Distance between the rails in mm");
        AddOptionalNumber(inputs, "Width", "W", "Rail width in mm");
        AddOptionalNumber(inputs, "Height", "H", "Rail height in mm");
        inputs.AddNumberParameter("Offset", "O", "Moves the rails outward from the girdle in mm", GH_ParamAccess.item, 0);
        inputs.AddBooleanParameter("Base rail", "B", "Adds a small rail near the lowest point of the gem", GH_ParamAccess.item, false);
        AddOptionalNumber(inputs, "Base top", "BT", "Height of the top of the base rail above the lowest point of the gem in mm");
        AddOptionalNumber(inputs, "Base wall", "BW", "Metal outside of the gem at the top of the base rail in mm");
        AddOptionalNumber(inputs, "Base height", "BH", "Height of the base rail in mm");
        inputs.AddNumberParameter("Clearance", "C", "Gap between the gem and the metal in mm", GH_ParamAccess.item, 0);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager outputs)
    {
        outputs.AddGenericParameter("Rails", "R", "Rails for the Prongs component", GH_ParamAccess.item);
        outputs.AddBrepParameter("Solids", "B", "Rails as solids, from the top down. The base rail is the last one", GH_ParamAccess.list);
    }

    /// <summary>Builds the rails.</summary>
    protected override void Solve(IGH_DataAccess access)
    {
        if (ReadPart<GemSpec>(access, 0, "Gem") is not { } source)
        {
            return;
        }

        var rails = RailSpec.CreateFor((GemSpec)source.Value);
        rails.count = Read(access, 1, rails.count);
        rails.distance = Read(access, 2, rails.distance);
        rails.spacing = Read(access, 3, rails.spacing);
        rails.width = Read(access, 4, rails.width);
        rails.height = Read(access, 5, rails.height);
        rails.offset = Read(access, 6, 0.0);
        rails.hasBase = Read(access, 7, false);
        rails.baseRise = Read(access, 8, rails.baseRise);
        rails.baseWidth = Read(access, 9, rails.baseWidth);
        rails.baseHeight = Read(access, 10, rails.baseHeight);
        rails.clearance = Read(access, 11, 0.0);
        var solids = Build(rails, source.plane);
        access.SetData(0, new PartGoo(rails, source.plane));
        access.SetDataList(1, solids);
    }
}
