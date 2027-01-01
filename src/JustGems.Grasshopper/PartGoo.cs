using GH_IO.Serialization;
using Grasshopper.Kernel.Types;
using JustGems.Core;
using Rhino.Geometry;

namespace JustGems.Nodes;

/// <summary>A gem or rails on a wire. It carries the parameters and the position, so other components can build on it.</summary>
public sealed class PartGoo : GH_Goo<JewelSpec>
{
    private static readonly string[] planeNames = ["ox", "oy", "oz", "xx", "xy", "xz", "yx", "yy", "yz"];

    /// <summary>Needed by Grasshopper to read stored data.</summary>
    public PartGoo()
    {
    }

    public PartGoo(JewelSpec spec, Plane plane)
    {
        Value = spec;
        this.plane = plane;
    }

    public Plane plane { get; private set; } = Plane.WorldXY;

    public override bool IsValid => Value is not null;

    public override string TypeName => "JustGems part";

    public override string TypeDescription => "Parameters and position of a JustGems part";

    /// <summary>Returns an independent copy.</summary>
    public override IGH_Goo Duplicate()
    {
        return Value is null ? new PartGoo() : new PartGoo(Value.Copy<JewelSpec>(), plane);
    }

    /// <summary>Text shown in Grasshopper panels.</summary>
    public override string ToString()
    {
        return Value switch
        {
            GemSpec gem => $"{gem.shape} {gem.sizeX:0.##} x {gem.sizeY:0.##} x {gem.sizeZ:0.##} mm",
            RailSpec rails => $"{rails.count} rails{(rails.hasBase ? " and a base rail" : "")}",
            _ => "Empty JustGems part"
        };
    }

    /// <summary>Stores the part when the data is internalised in a file.</summary>
    public override bool Write(GH_IWriter writer)
    {
        if (Value is null)
        {
            return true;
        }

        writer.SetString("json", Value.ToJson());
        double[] numbers =
        [
            plane.OriginX, plane.OriginY, plane.OriginZ,
            plane.XAxis.X, plane.XAxis.Y, plane.XAxis.Z,
            plane.YAxis.X, plane.YAxis.Y, plane.YAxis.Z
        ];

        for (var i = 0; i < numbers.Length; i++)
        {
            writer.SetDouble(planeNames[i], numbers[i]);
        }

        return true;
    }

    /// <summary>Reads a stored part.</summary>
    public override bool Read(GH_IReader reader)
    {
        if (!reader.ItemExists("json"))
        {
            return true;
        }

        if (JewelSpec.FromJson(reader.GetString("json")) is not { } spec)
        {
            return false;
        }

        Value = spec;
        var numbers = planeNames.Select(name => reader.GetDouble(name)).ToList();
        plane = new Plane(
            new Point3d(numbers[0], numbers[1], numbers[2]),
            new Vector3d(numbers[3], numbers[4], numbers[5]),
            new Vector3d(numbers[6], numbers[7], numbers[8]));

        return true;
    }
}
