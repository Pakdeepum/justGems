using System.Text.Json.Serialization;
using Rhino;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Classic gemstone shapes and cuts.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GemShape
{
    Marquise,
    Round,
    Trilliant,
    Oval,
    Pear,
    Square,
    Octagon,
    EmeraldCut,
    Baguette,
    TaperedBaguette,
    AntiqueCushion,
    HeartShape,
    Briolette,
    Cabochon,
    PrincessCut
}

/// <summary>Parameters of a gem. The girdle lies on the local XY plane and the table faces +Z.</summary>
public sealed class GemSpec : JewelSpec
{
    public GemShape shape { get; set; } = GemShape.Round;
    public double sizeX { get; set; } = 5;
    public double sizeY { get; set; } = 5;
    public double sizeZ { get; set; } = 3;
    public double angle { get; set; }
    public bool flip { get; set; }

    /// <summary>Color as #RRGGBB, or empty for the color of the layer.</summary>
    public string color { get; set; } = "";

    /// <summary>Part id of the ring the gem is placed on, or empty when the gem stands on its own.</summary>
    public Guid ringId { get; set; }

    /// <summary>Position around the finger in degrees from the top of the ring.</summary>
    public double around { get; set; }

    /// <summary>Position along the finger in millimeters.</summary>
    public double along { get; set; }

    /// <summary>Height of the girdle above the finger.</summary>
    public double seatHeight { get; set; }

    /// <summary>Extra lean around the finger in degrees, for gems on a sloped part of the ring.</summary>
    public double tilt { get; set; }

    /// <summary>Keeps the gem on the metal below it. Height and lean then follow the ring.</summary>
    public bool onSurface { get; set; }

    /// <summary>Metal of a bezel beside the gem, which neighbors have to keep free.</summary>
    public double wall { get; set; }

    public override string LayerName() => "Gems";

    public override GemSpec? BaseGem() => this;

    /// <summary>Height of the gem above the girdle plane.</summary>
    public double CrownHeight()
    {
        return sizeZ * CrownRatio();
    }

    /// <summary>Depth of the gem below the girdle plane.</summary>
    public double PavilionDepth()
    {
        return sizeZ - CrownHeight();
    }

    /// <summary>Depth of the gem under the girdle as it is placed, with the flip taken into account.</summary>
    public double DepthBelow()
    {
        return flip ? CrownHeight() : PavilionDepth();
    }

    /// <summary>Rotation and flip applied on top of the base shape.</summary>
    public Transform LocalTransform()
    {
        var rotation = Transform.Rotation(RhinoMath.ToRadians(angle), Vector3d.ZAxis, Point3d.Origin);

        if (!flip)
        {
            return rotation;
        }

        return rotation * Transform.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin);
    }

    /// <summary>Builds the faceted gem.</summary>
    public override List<Brep> Build()
    {
        RequireValid();
        var brep = GemBuilder.Build(this);
        brep.Transform(LocalTransform());

        return [brep];
    }

    /// <summary>Builds the gem with a gap around it, to cut it out of metal.</summary>
    public Brep CreateCutter(double clearance)
    {
        var cutter = Copy<GemSpec>();
        cutter.sizeX += clearance * 2;
        cutter.sizeY += clearance * 2;
        cutter.sizeZ += clearance * 2;

        return cutter.Build()[0];
    }

    /// <summary>Checks the sizes before any geometry is made.</summary>
    public void RequireValid()
    {
        RequirePositive(sizeX, "Width X");
        RequirePositive(sizeY, "Length Y");
        RequirePositive(sizeZ, "Height Z");

        if (color.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$"))
        {
            throw new ArgumentException("Color must look like #FFD700.");
        }
    }

    /// <summary>Share of the total height that sits above the girdle.</summary>
    private double CrownRatio()
    {
        return shape switch
        {
            GemShape.Cabochon => 0.9,
            GemShape.Briolette => 0.62,
            _ => 0.28
        };
    }
}
