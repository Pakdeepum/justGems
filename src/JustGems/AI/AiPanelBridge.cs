using System.Runtime.CompilerServices;
using JustGems.Core;
using Rhino;
using Rhino.AI;
using Rhino.AI.PlugIns;

namespace JustGems.AI;

/// <summary>
/// Offers the JustGems tools and the ring-from-photo skill to the AI panel of Rhino 9.
/// Only this file uses the RhinoAI SDK, so JustGems also works when RhinoAI is missing.
/// </summary>
public static class AiPanelBridge
{
    private const string rhinoAiName = "RhinoAI";
    private const string skillFile = "JustGems.AI.RingFromPhoto.md";

    private static bool isStarted;

    /// <summary>Registers with the AI panel once Rhino is idle, because RhinoAI may load after JustGems.</summary>
    public static void Start()
    {
        RhinoApp.Idle += OnFirstIdle;
    }

    /// <summary>Loads RhinoAI and registers the tools. A failure only turns the AI part off.</summary>
    private static void OnFirstIdle(object? sender, EventArgs e)
    {
        RhinoApp.Idle -= OnFirstIdle;

        if (isStarted)
        {
            return;
        }

        isStarted = true;

        try
        {
            var id = Rhino.PlugIns.PlugIn.IdFromName(rhinoAiName);

            if (id == Guid.Empty || !Rhino.PlugIns.PlugIn.LoadPlugIn(id))
            {
                RhinoApp.WriteLine("JustGems: RhinoAI is not available, so the AI tools are off.");

                return;
            }

            Register();
        }
        catch (Exception error)
        {
            RhinoApp.WriteLine($"JustGems: the AI tools are off. {error.Message}");
        }
    }

    /// <summary>Kept apart so the SDK is only loaded after RhinoAI is there.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Register()
    {
        var token = PlugInRegistry.Register() ?? throw new InvalidOperationException("RhinoAI did not accept the plug-in.");
        var mcp = new MemoryMcp("justgems");
        CreateTools().ForEach(tool => mcp.RegisterTool(tool));
        var hasTools = PlugInRegistry.RegisterPanelMcp(token, mcp);
        var hasSkill = PlugInRegistry.RegisterPanelSkill(token, ReadSkill());

        if (!hasTools || !hasSkill)
        {
            RhinoApp.WriteLine("JustGems: the AI panel did not accept the JustGems tools. Check the plug-in permission in AI Settings.");
        }
    }

    /// <summary>Describes every tool for the assistant.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<JewelTool> CreateTools()
    {
        return
        [
            new JewelTool("create_solitaire_ring",
                "Builds an editable ring with one gem, prongs and gallery rails. All lengths are millimeters. Ask the user for the gem size and the ring size first; do not guess them from a photo.",
                false,
                JewelTools.CreateSolitaire,
                Required("gem_shape", $"One of: {Names<GemShape>()}", ToolArgType.String),
                Required("gem_width_x", "Gem size along the band (around the finger)", ToolArgType.Number),
                Required("gem_length_y", "Gem size along the finger", ToolArgType.Number),
                Required("gem_height_z", "Total gem height from table to culet", ToolArgType.Number),
                Required("ring_size", "US size, or inside diameter when ring_size_system is Millimeters", ToolArgType.Number),
                Optional("ring_size_system", $"One of: {Names<RingSizeSystem>()}. Default US", ToolArgType.String),
                Optional("gem_rotation", "Rotation of the gem in degrees. Default 0", ToolArgType.Number),
                Optional("prong_count", "Number of prongs. Leave out to follow the gem shape", ToolArgType.Integer),
                Optional("rail_count", "Number of gallery rails. Default 1 with a base rail, otherwise 2", ToolArgType.Integer),
                Optional("setting", $"One of: {Names<GemHolding>()}. A bezel has no prongs and rails. Default Prongs", ToolArgType.String),
                Optional("base_rail", "Adds a small base rail that is cut to the gem near its culet, with the prongs bent into it. Default true", ToolArgType.Boolean),
                Optional("band_width_top", "Band width at the gem. Default 3", ToolArgType.Number),
                Optional("band_width_bottom", "Band width at the palm side. Default same as top", ToolArgType.Number),
                Optional("band_thickness_top", "Band thickness at the gem. Default 1.8", ToolArgType.Number),
                Optional("band_thickness_bottom", "Band thickness at the palm side. Default same as top", ToolArgType.Number),
                Optional("band_profile", $"One of: {Names<RingProfile>()}. Default HalfRound", ToolArgType.String)),
            new JewelTool("create_cluster_ring",
                "Builds an editable ring with several gems placed around the finger. Each gem gets prongs and gallery rails, and the band is cut open under the gems. Use this for every ring with more than one gem. All lengths are millimeters. Ask the user for the gem sizes and the ring size first. The answer lists the parts and the problems, such as gems that overlap.",
                false,
                JewelTools.CreateCluster,
                Required("gems", $"JSON array as text, one object per gem. Required: shape (one of {Names<GemShape>()}), width_x (around the finger), length_y (along the finger), height_z. Optional: around (degrees from the top of the ring, positive to the right in the front view), along (mm along the finger, positive is up in the top view), rotation (degrees counter-clockwise in the top view), height_on_ring (girdle above the finger; leave out on a closed band to sit in its surface), lean (degrees), setting (one of {Names<GemHolding>()}, default Prongs), color (#RRGGBB)", ToolArgType.String),
                Required("ring_size", "US size, or inside diameter when ring_size_system is Millimeters", ToolArgType.Number),
                Optional("ring_size_system", $"One of: {Names<RingSizeSystem>()}. Default US", ToolArgType.String),
                Optional("cut_band", "Cuts the band open under the gems. Default true, or false with shoulders", ToolArgType.Boolean),
                Optional("shoulders", "Adds shoulders that rise from a closed flat band to the middle gem and split into two arms. Default false", ToolArgType.Boolean),
                Optional("arrange", "Slides the gems together until they sit next to each other, so around only has to be roughly right. Default true, or false with shoulders, where the gems keep their place beside the split", ToolArgType.Boolean),
                Optional("share_prongs", "Lets one prong hold two gems where they meet. Default true", ToolArgType.Boolean),
                Optional("prong_diameter", "Leave out to follow the size of each gem", ToolArgType.Number),
                Optional("rail_count", "Number of gallery rails per gem with prongs. The lowest one reaches the finger. Default 2, and 0 is allowed on a closed band", ToolArgType.Integer),
                Optional("band_width_top", "Band width at the gems. Default 3", ToolArgType.Number),
                Optional("band_width_bottom", "Band width at the palm side. Default same as top", ToolArgType.Number),
                Optional("band_thickness_top", "Band thickness at the gems. Default 1.8", ToolArgType.Number),
                Optional("band_thickness_bottom", "Band thickness at the palm side. Default same as top", ToolArgType.Number),
                Optional("band_profile", $"One of: {Names<RingProfile>()}. Default HalfRound", ToolArgType.String)),
            new JewelTool("set_bezel",
                "Puts a full or half bezel on a gem in place of its prongs and rails. A half bezel has two walls with openings between them.",
                false,
                JewelTools.SetBezel,
                Required("gem_id", "Id of the gem from list_parts", ToolArgType.String),
                Optional("half", "True for a half bezel. Default false", ToolArgType.Boolean),
                Optional("thickness", "Metal beside the gem", ToolArgType.Number),
                Optional("overlap", "Metal over the edge of the gem", ToolArgType.Number),
                Optional("above", "Height above the girdle", ToolArgType.Number),
                Optional("below", "Height below the girdle. On a ring with several gems it is fitted to the ring", ToolArgType.Number),
                Optional("opening_width", "Width of the openings of a half bezel", ToolArgType.Number),
                Optional("opening_depth", "Depth of the openings from the top", ToolArgType.Number),
                Optional("opening_direction", "Degrees from the width of the gem. 0 opens left and right, 90 opens along the finger", ToolArgType.Number)),
            new JewelTool("engrave_ring",
                "Cuts a flat line pattern into a ring with an even depth. Give lines or curve_ids for a new pattern, or the number of an engraving to change or remove it. X of the pattern runs around the ring, Y runs along the finger or, on the sides, away from the finger.",
                false,
                JewelTools.EngraveRing,
                Required("ring_id", "Id of the ring from list_parts", ToolArgType.String),
                Optional("lines", "JSON array as text with one array of [x, y] points in mm for every smooth line. Repeat the first point to close a line", ToolArgType.String),
                Optional("curve_ids", "JSON array as text with ids of flat curves in the document", ToolArgType.String),
                Optional("engraving", "Number of an engraving that is there, starting at 1", ToolArgType.Integer),
                Optional("remove", "True removes that engraving", ToolArgType.Boolean),
                Optional("surface", $"One of: {Names<EngravingSurface>()}. Default Outside", ToolArgType.String),
                Optional("depth", "Default 0.2", ToolArgType.Number),
                Optional("line_width", "Default 0.25", ToolArgType.Number),
                Optional("fill_area", "Cuts the area inside closed lines. Default false", ToolArgType.Boolean),
                Optional("scale", "Default 1", ToolArgType.Number),
                Optional("position", "Degrees from the top of the ring to the middle of the first copy. Default 180, the palm side", ToolArgType.Number),
                Optional("shift", "Moves the pattern along its Y", ToolArgType.Number),
                Optional("count", "Number of copies. Default 1", ToolArgType.Integer),
                Optional("step", "Degrees between copies. 0 spreads them all around. Default 0", ToolArgType.Number),
                Optional("mirror", "Adds the mirrored pattern on the other half of the ring. Default false", ToolArgType.Boolean)),
            new JewelTool("add_milgrain",
                "Adds a row of small raised beads on the rim of a ring or bezel. The beads follow when the part changes.",
                false,
                JewelTools.AddMilgrain,
                Required("part_id", "Id of the ring or bezel from list_parts", ToolArgType.String),
                Optional("bead_size", "Default 0.3", ToolArgType.Number),
                Optional("depth", "How deep a bead sits in the metal. Default half of the bead", ToolArgType.Number),
                Optional("spacing", "Distance between the middles of two beads. Default the bead size", ToolArgType.Number)),
            new JewelTool("list_parts",
                "Lists the gems, prongs, rails and rings that JustGems made, with their ids and current values.",
                true,
                JewelTools.ListParts),
            new JewelTool("update_part",
                "Changes values of one part and rebuilds it. Prongs and rails follow their gem, connected prongs follow their rails, and a setting follows its ring. Prongs bend into a rail with connectTo: -1 none, 0 base rail, 1 top rail. bendStart 0 is automatic. Rails have hasBase, baseRise (base top above the culet), baseWidth, baseHeight and clearance. On a ring with one gem, call seat_gem after changing the size of the gem. On a ring with several gems the neighbors make room by themselves; move a gem with around, along and seatHeight, and do not call seat_gem.",
                false,
                JewelTools.UpdatePart,
                Required("part_id", "Id from list_parts", ToolArgType.String),
                Required("changes", "JSON object as text with only the values to change, using the names shown by list_parts. Example: {\"sizeX\": 6, \"shape\": \"Oval\"}", ToolArgType.String),
                Optional("discard_manual_edits", "True only after the user agreed to lose manual edits", ToolArgType.Boolean)),
            new JewelTool("seat_gem",
                "Puts a gem with its prongs and rails on top of a ring and fits their length to the band.",
                false,
                JewelTools.SeatGem,
                Required("gem_id", "Id of the gem from list_parts", ToolArgType.String),
                Required("ring_id", "Id of the ring from list_parts", ToolArgType.String),
                Optional("culet_gap", "Gap between the culet and the band. Default 0.2", ToolArgType.Number))
        ];
    }

    /// <summary>Reads the skill text that is stored in the plug-in.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Skill ReadSkill()
    {
        using var stream = typeof(AiPanelBridge).Assembly.GetManifestResourceStream(skillFile) ?? throw new InvalidOperationException("The ring skill is missing.");
        using var reader = new StreamReader(stream);

        return new Skill("justgems-ring-from-photo",
            "Use when the user sends ring photos or asks for a ring model. Checks the views, asks for the gem and ring size, then builds an editable ring with the justgems tools.",
            reader.ReadToEnd());
    }

    private static ToolParameter Required(string name, string description, ToolArgType type)
    {
        return new ToolParameter(name, description, type, true);
    }

    private static ToolParameter Optional(string name, string description, ToolArgType type)
    {
        return new ToolParameter(name, description, type, false);
    }

    /// <summary>Lists the names of an enum.</summary>
    private static string Names<T>() where T : struct, Enum
    {
        return string.Join(", ", Enum.GetNames<T>());
    }
}

/// <summary>Connects one JustGems function to the AI panel.</summary>
public sealed class JewelTool(string name, string description, bool isReadOnly, Func<RhinoDoc, ToolInput, string> run, params ToolParameter[] args) : ITool
{
    public string Name => name;

    public string Description => description;

    public bool ReadOnly => isReadOnly;

    public bool Destructive => false;

    public ToolParameter[] Args => args;

    /// <summary>Runs the function on the Rhino main thread, because tool calls arrive on another thread.</summary>
    public Task<ToolReturn> UseAsync(IReadOnlyList<IToolArg> input, CancellationToken token)
    {
        var done = new TaskCompletionSource<ToolReturn>(TaskCreationOptions.RunContinuationsAsynchronously);
        RhinoApp.InvokeOnUiThread(() => done.TrySetResult(token.IsCancellationRequested ? ToolReturn.Failure("Cancelled.", "") : Run(input)));

        return done.Task;
    }

    /// <summary>Turns wrong values into a message the assistant can act on.</summary>
    private ToolReturn Run(IReadOnlyList<IToolArg> input)
    {
        var doc = RhinoDoc.ActiveDoc;

        if (doc is null)
        {
            return ToolReturn.Failure("No Rhino document is open.", "Ask the user to open a document.");
        }

        try
        {
            return ToolReturn.Success(run(doc, new ToolInput(ReadValues(input))));
        }
        catch (Exception error)
        {
            return ToolReturn.Failure(error.Message, "Fix the value named in the message, or ask the user.");
        }
    }

    /// <summary>Takes the plain values out of the SDK types.</summary>
    private static Dictionary<string, object> ReadValues(IReadOnlyList<IToolArg> input)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        foreach (var arg in input)
        {
            object? value = arg switch
            {
                ToolNumber number => number.Value,
                ToolInt integer => integer.Value,
                ToolString text => text.Value,
                ToolBoolean flag => flag.Value,
                _ => null
            };

            if (value is not null)
            {
                values[arg.Name] = value;
            }
        }

        return values;
    }
}
