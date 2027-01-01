using System.Drawing;
using Grasshopper.Kernel;
using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Nodes;

/// <summary>Creates a gem by shape and size.</summary>
public sealed class GemComponent() : JewelComponent("Gem", "Gem", "Creates a gem by shape and size in millimeters")
{
    public override Guid ComponentGuid => new("5B0E6B7A-8C0D-4C55-9C1E-3F5B7C2A1D01");

    protected override Bitmap Icon => NodeIcons.Gem();

    protected override void RegisterInputParams(GH_InputParamManager inputs)
    {
        inputs.AddPlaneParameter("Plane", "P", "Position of the girdle. The table faces the Z axis", GH_ParamAccess.item, Plane.WorldXY);
        AddChoice(inputs, "Shape", "S", "Gem shape", GemShape.Round);
        inputs.AddNumberParameter("Width X", "X", "Size along X in mm", GH_ParamAccess.item, 5);
        inputs.AddNumberParameter("Length Y", "Y", "Size along Y in mm", GH_ParamAccess.item, 5);
        inputs.AddNumberParameter("Height Z", "Z", "Total height in mm", GH_ParamAccess.item, 3);
        inputs.AddNumberParameter("Rotation", "R", "Rotation in degrees", GH_ParamAccess.item, 0);
        inputs.AddBooleanParameter("Flip", "F", "Turns the gem upside down", GH_ParamAccess.item, false);
    }

    protected override void RegisterOutputParams(GH_OutputParamManager outputs)
    {
        outputs.AddGenericParameter("Gem", "G", "Gem for the Prongs and Gallery Rails components", GH_ParamAccess.item);
        outputs.AddBrepParameter("Solid", "B", "Gem as a solid", GH_ParamAccess.item);
    }

    /// <summary>Builds the gem.</summary>
    protected override void Solve(IGH_DataAccess access)
    {
        var plane = Read(access, 0, Plane.WorldXY);
        var gem = new GemSpec
        {
            shape = ReadChoice<GemShape>(access, 1, "Shape"),
            sizeX = Read(access, 2, 0.0),
            sizeY = Read(access, 3, 0.0),
            sizeZ = Read(access, 4, 0.0),
            angle = Read(access, 5, 0.0),
            flip = Read(access, 6, false)
        };
        var solid = Build(gem, plane)[0];
        access.SetData(0, new PartGoo(gem, plane));
        access.SetData(1, solid);
    }
}
