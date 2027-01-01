using Grasshopper.Kernel;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;
using JustGems.Core;
using Rhino;
using Rhino.Geometry;

namespace JustGems.Nodes;

/// <summary>Shared steps of the JustGems components.</summary>
public abstract class JewelComponent(string name, string nickname, string description) : GH_Component(name, nickname, description, "JustGems", "Jewelry")
{
    /// <summary>Calculates the outputs. Wrong values are reported on the component.</summary>
    protected sealed override void SolveInstance(IGH_DataAccess access)
    {
        try
        {
            Solve(access);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            AddRuntimeMessage(GH_RuntimeMessageLevel.Error, error.Message);
        }
    }

    /// <summary>Reads the inputs, builds the part and sets the outputs.</summary>
    protected abstract void Solve(IGH_DataAccess access);

    /// <summary>Adds a number input that may stay empty. An empty input uses a value that suits the gem.</summary>
    protected static void AddOptionalNumber(GH_InputParamManager inputs, string name, string nickname, string description)
    {
        var index = inputs.AddNumberParameter(name, nickname, $"{description}. Leave empty for a value that suits the gem", GH_ParamAccess.item);
        inputs[index].Optional = true;
    }

    /// <summary>Adds an input that lists the names of an enum in its right-click menu.</summary>
    protected static void AddChoice<T>(GH_InputParamManager inputs, string name, string nickname, string description, T value) where T : struct, Enum
    {
        var names = Enum.GetNames<T>();
        var texts = names.Select((item, i) => $"{i} = {item}");
        var index = inputs.AddIntegerParameter(name, nickname, $"{description}: {string.Join(", ", texts)}", GH_ParamAccess.item, Convert.ToInt32(value));
        var parameter = (Param_Integer)inputs[index];

        for (var i = 0; i < names.Length; i++)
        {
            parameter.AddNamedValue(names[i], i);
        }
    }

    /// <summary>Returns the value of an input, or the fallback when it is empty.</summary>
    protected static T Read<T>(IGH_DataAccess access, int index, T fallback)
    {
        var value = fallback;

        return access.GetData(index, ref value) ? value : fallback;
    }

    /// <summary>Returns the picked name of an enum.</summary>
    protected static T ReadChoice<T>(IGH_DataAccess access, int index, string name) where T : struct, Enum
    {
        var number = Read(access, index, 0);
        var values = Enum.GetValues<T>();

        if (number < 0 || number >= values.Length)
        {
            throw new ArgumentException($"{name} must be between 0 and {values.Length - 1}.");
        }

        return values[number];
    }

    /// <summary>Returns the JustGems part on an input, or null when the input is empty.</summary>
    protected static PartGoo? ReadPart<T>(IGH_DataAccess access, int index, string source) where T : JewelSpec
    {
        IGH_Goo? data = null;

        if (!access.GetData(index, ref data) || data is null)
        {
            return null;
        }

        if (data is not PartGoo { Value: T } part)
        {
            throw new ArgumentException($"Connect the {source} output of a JustGems component.");
        }

        return part;
    }

    /// <summary>Builds a part and places it in the units of the Rhino document.</summary>
    protected static List<Brep> Build(JewelSpec spec, Plane plane)
    {
        var breps = spec.Build();
        var placement = Transform.PlaneToPlane(Plane.WorldXY, plane) * Transform.Scale(Point3d.Origin, UnitScale());
        breps.ForEach(brep => brep.Transform(placement));

        return breps;
    }

    /// <summary>Document units per millimeter.</summary>
    protected static double UnitScale()
    {
        return RhinoDoc.ActiveDoc is { } doc ? RhinoMath.UnitScale(UnitSystem.Millimeters, doc.ModelUnitSystem) : 1;
    }
}
