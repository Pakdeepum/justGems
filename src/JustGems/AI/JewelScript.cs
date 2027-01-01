using System.Runtime.InteropServices;
using System.Text.Json;
using Rhino;

namespace JustGems.AI;

/// <summary>
/// Script access to the JustGems tools, for assistants outside of Rhino such as Claude Code.
/// Scripts get it with RhinoApp.GetPlugInObject("JustGems").
/// </summary>
[ComVisible(true)]
public sealed class JewelScript
{
    /// <summary>Runs a tool with a JSON object of arguments and returns JSON, or a text that starts with "Error:".</summary>
    public string Call(string tool, string arguments)
    {
        var doc = RhinoDoc.ActiveDoc;

        if (doc is null)
        {
            return "Error: no Rhino document is open.";
        }

        Func<RhinoDoc, ToolInput, string>? run = tool switch
        {
            "create_solitaire_ring" => JewelTools.CreateSolitaire,
            "create_cluster_ring" => JewelTools.CreateCluster,
            "set_bezel" => JewelTools.SetBezel,
            "engrave_ring" => JewelTools.EngraveRing,
            "add_milgrain" => JewelTools.AddMilgrain,
            "list_parts" => JewelTools.ListParts,
            "update_part" => JewelTools.UpdatePart,
            "seat_gem" => JewelTools.SeatGem,
            _ => null
        };

        if (run is null)
        {
            return $"Error: there is no tool named '{tool}'.";
        }

        try
        {
            return run(doc, new ToolInput(ReadArguments(arguments)));
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or JsonException)
        {
            return $"Error: {error.Message}";
        }
    }

    /// <summary>Reads the arguments. A nested object, such as the changes of update_part, is kept as JSON text.</summary>
    private static Dictionary<string, object> ReadArguments(string arguments)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(arguments))
        {
            return values;
        }

        using var json = JsonDocument.Parse(arguments);

        foreach (var item in json.RootElement.EnumerateObject())
        {
            values[item.Name] = item.Value.ValueKind switch
            {
                JsonValueKind.Number => item.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => item.Value.GetString()!,
                _ => item.Value.GetRawText()
            };
        }

        return values;
    }
}
