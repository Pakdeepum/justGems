using System.Text.Json;
using System.Text.Json.Serialization;
using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Parameters of one jewelry part. All lengths are millimeters, built around the world origin.</summary>
[JsonDerivedType(typeof(GemSpec), "gem")]
[JsonDerivedType(typeof(ProngSpec), "prongs")]
[JsonDerivedType(typeof(RailSpec), "rails")]
[JsonDerivedType(typeof(RingSpec), "ring")]
[JsonDerivedType(typeof(BezelSpec), "bezel")]
[JsonDerivedType(typeof(MilgrainSpec), "milgrain")]
public abstract class JewelSpec
{
    /// <summary>Layer name the part is placed on.</summary>
    public abstract string LayerName();

    /// <summary>Gem the part depends on, or null when it stands alone.</summary>
    public virtual GemSpec? BaseGem() => null;

    /// <summary>Builds the solids of the part.</summary>
    public abstract List<Brep> Build();

    /// <summary>Serializes the parameters so they can be stored in the Rhino object.</summary>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this);
    }

    /// <summary>Reads parameters back from a Rhino object.</summary>
    public static JewelSpec? FromJson(string json)
    {
        return JsonSerializer.Deserialize<JewelSpec>(json);
    }

    /// <summary>Returns an independent copy.</summary>
    public T Copy<T>() where T : JewelSpec
    {
        return (T)FromJson(ToJson())!;
    }

    /// <summary>Stops the build when a length is not usable.</summary>
    protected static void RequirePositive(double value, string label)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentException($"{label} must be greater than 0.");
        }
    }
}
