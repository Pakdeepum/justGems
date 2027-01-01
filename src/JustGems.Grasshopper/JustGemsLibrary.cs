using System.Drawing;
using Grasshopper.Kernel;

namespace JustGems.Nodes;

/// <summary>Describes the component library to Grasshopper.</summary>
public sealed class JustGemsLibrary : GH_AssemblyInfo
{
    public override string Name => "JustGems";

    public override string Description => "Jewel design components";

    public override Guid Id => new("5B0E6B7A-8C0D-4C55-9C1E-3F5B7C2A1D00");

    public override Bitmap Icon => NodeIcons.Gem();
}
