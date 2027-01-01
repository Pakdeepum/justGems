using System.Drawing;
using Grasshopper.Kernel;
using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Nodes;

/// <summary>Creates a solid ring by US size or inside diameter.</summary>
public sealed class RingComponent() : JewelComponent("Ring", "Ring", "Creates a solid ring by US size or inside diameter")
{
    public override Guid ComponentGuid => new("5B0E6B7A-8C0D-4C55-9C1E-3F5B7C2A1D04");

    protected override Bitmap Icon => NodeIcons.Ring();

    protected override void RegisterInputParams(GH_InputParamManager inputs)
    {
        inputs.AddPlaneParameter("Plane", "P", "Center of the finger hole. The finger runs along Y and the top of the ring faces Z", GH_ParamAccess.item, Plane.WorldXY);
        AddChoice(inputs, "Size system", "U", "How the size is given", RingSizeSystem.US);
        inputs.AddNumberParameter("Size", "S", "US size, or the inside diameter in mm", GH_ParamAccess.item, 7);
        inputs.AddNumberParameter("Width top", "WT", "Width at the top in mm", GH_ParamAccess.item, 3);
        inputs.AddNumberParameter("Width bottom", "WB", "Width at the bottom in mm", GH_ParamAccess.item, 3);
        inputs.AddNumberParameter("Thickness top", "TT", "Thickness at the top in mm", GH_ParamAccess.item, 1.8);
        inputs.AddNumberParameter("Thickness bottom", "TB", "Thickness at the bottom in mm", GH_ParamAccess.item, 1.8);
        AddChoice(inputs, "Profile", "C", "Cross-section", RingProfile.HalfRound);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager outputs)
    {
        outputs.AddBrepParameter("Solid", "B", "Ring as a solid", GH_ParamAccess.item);
        outputs.AddNumberParameter("Inside diameter", "D", "Inside diameter in mm", GH_ParamAccess.item);
    }

    /// <summary>Builds the ring.</summary>
    protected override void Solve(IGH_DataAccess access)
    {
        var ring = new RingSpec
        {
            system = ReadChoice<RingSizeSystem>(access, 1, "Size system"),
            size = Read(access, 2, 0.0),
            widthTop = Read(access, 3, 0.0),
            widthBottom = Read(access, 4, 0.0),
            thicknessTop = Read(access, 5, 0.0),
            thicknessBottom = Read(access, 6, 0.0),
            profile = ReadChoice<RingProfile>(access, 7, "Profile")
        };
        access.SetData(0, Build(ring, Read(access, 0, Plane.WorldXY))[0]);
        access.SetData(1, ring.InsideDiameter());
    }
}
