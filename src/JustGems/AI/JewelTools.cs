using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using JustGems.Core;
using JustGems.Model;
using Rhino;
using Rhino.DocObjects;

namespace JustGems.AI;

/// <summary>
/// Work the AI assistant can ask JustGems to do. Every method runs on the Rhino main thread,
/// returns JSON and throws ArgumentException or InvalidOperationException for wrong values.
/// </summary>
public static class JewelTools
{
    /// <summary>Values that JustGems manages itself.</summary>
    private static readonly string[] hiddenValues = ["$type", "gem", "rails", "railId", "railShift", "ringId", "hiddenAngles", "sharedShifts", "wall", "seats", "engravings", "paths", "hostId", "hostMember", "hostEdges", "hostState", "followsRim", "shoulderStop"];

    /// <summary>Values of one gem in create_cluster_ring.</summary>
    private static readonly string[] gemValues = ["shape", "width_x", "length_y", "height_z", "rotation", "around", "along", "height_on_ring", "lean", "setting", "color"];

    private static readonly JsonSerializerOptions jsonOptions = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Builds a ring with one gem, prongs and rails.</summary>
    public static string CreateSolitaire(RhinoDoc doc, ToolInput input)
    {
        var ring = ReadRing(input);
        var gem = new GemSpec
        {
            shape = input.RequireChoice<GemShape>("gem_shape"),
            sizeX = input.RequireNumber("gem_width_x"),
            sizeY = input.RequireNumber("gem_length_y"),
            sizeZ = input.RequireNumber("gem_height_z"),
            angle = input.ReadNumber("gem_rotation", 0)
        };
        var hasBase = input.ReadFlag("base_rail", true);
        var spec = new SolitaireSpec
        {
            ring = ring,
            gem = gem,
            prongCount = (int)input.ReadNumber("prong_count", 0),
            railCount = (int)input.ReadNumber("rail_count", hasBase ? 1 : 2),
            hasBase = hasBase,
            holding = input.ReadChoice("setting", GemHolding.Prongs)
        };
        var parts = RingAssembly.AddSolitaire(doc, spec);
        var ids = parts.settings.Prepend(parts.gem).Prepend(parts.ring).ToList();

        return ToJson(new JsonArray(ids.Select(id => (JsonNode)Describe(doc, doc.Objects.FindId(id))).ToArray()));
    }

    /// <summary>Builds a ring with several gems. Returns the parts and what does not fit.</summary>
    public static string CreateCluster(RhinoDoc doc, ToolInput input)
    {
        var spec = new ClusterSpec
        {
            ring = ReadRing(input),
            prongDiameter = input.ReadNumber("prong_diameter", 0),
            railCount = (int)input.ReadNumber("rail_count", 2),
            shareProngs = input.ReadFlag("share_prongs", true),
            arrange = input.ReadFlag("arrange", !input.ReadFlag("shoulders"))
        };
        ReadGems(input.RequireText("gems"), spec);
        spec.cutsBand = input.ReadFlag("cut_band", !input.ReadFlag("shoulders"));
        spec.ring.hasShoulders = input.ReadFlag("shoulders");

        // Shoulders need flat sides, so that is the start when no profile was given.
        if (spec.ring.hasShoulders && !input.Has("band_profile"))
        {
            spec.ring.profile = RingProfile.Flat;
        }

        var ids = ClusterAssembly.Add(doc, spec);
        var result = new JsonObject
        {
            ["parts"] = new JsonArray(ids.Select(id => (JsonNode)Describe(doc, doc.Objects.FindId(id))).ToArray()),
            ["problems"] = new JsonArray(ClusterAssembly.FindProblems(doc, doc.Objects.FindId(ids[0])).Select(text => (JsonNode)text).ToArray())
        };

        return ToJson(result);
    }

    /// <summary>Reads the band values that all rings have.</summary>
    private static RingSpec ReadRing(ToolInput input)
    {
        var ring = new RingSpec
        {
            system = input.ReadChoice("ring_size_system", RingSizeSystem.US),
            size = input.RequireNumber("ring_size")
        };
        ring.widthTop = input.ReadNumber("band_width_top", ring.widthTop);
        ring.widthBottom = input.ReadNumber("band_width_bottom", ring.widthTop);
        ring.thicknessTop = input.ReadNumber("band_thickness_top", ring.thicknessTop);
        ring.thicknessBottom = input.ReadNumber("band_thickness_bottom", ring.thicknessTop);
        ring.profile = input.ReadChoice("band_profile", ring.profile);

        return ring;
    }

    /// <summary>Reads the list of gems for a ring with several gems.</summary>
    private static void ReadGems(string text, ClusterSpec spec)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonArray items)
            {
                throw new ArgumentException("gems must be a JSON array of objects.");
            }

            foreach (var item in items)
            {
                var values = item?.AsObject().ToDictionary(pair => pair.Key, pair => (object)(pair.Value?.ToString() ?? ""), StringComparer.OrdinalIgnoreCase)
                    ?? throw new ArgumentException("Every gem must be a JSON object.");
                var unknown = values.Keys.Except(gemValues, StringComparer.OrdinalIgnoreCase).ToList();

                if (unknown.Count > 0)
                {
                    throw new ArgumentException($"'{unknown[0]}' is not a value of a gem. Use: {string.Join(", ", gemValues)}.");
                }

                var gem = new ToolInput(values);
                spec.holdings.Add(gem.ReadChoice("setting", GemHolding.Prongs));
                spec.gems.Add(new GemSpec
                {
                    shape = gem.RequireChoice<GemShape>("shape"),
                    sizeX = gem.RequireNumber("width_x"),
                    sizeY = gem.RequireNumber("length_y"),
                    sizeZ = gem.RequireNumber("height_z"),
                    angle = gem.ReadNumber("rotation", 0),
                    around = gem.ReadNumber("around", 0),
                    along = gem.ReadNumber("along", 0),
                    seatHeight = gem.ReadNumber("height_on_ring", 0),
                    tilt = gem.ReadNumber("lean", 0),
                    color = values.ContainsKey("color") ? gem.RequireText("color") : ""
                });
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            throw new ArgumentException($"gems could not be read: {error.Message}");
        }
    }

    /// <summary>Lists every part with its id and values.</summary>
    public static string ListParts(RhinoDoc doc, ToolInput input)
    {
        var done = new HashSet<Guid>();
        var list = new JsonArray();

        foreach (var item in JewelDocument.FindParts(doc))
        {
            if (!done.Add(item.Id))
            {
                continue;
            }

            done.UnionWith(JewelDocument.FindMembers(doc, item).Select(member => member.Id));
            list.Add(Describe(doc, item));
        }

        return ToJson(list);
    }

    /// <summary>Changes values of one part and rebuilds it.</summary>
    public static string UpdatePart(RhinoDoc doc, ToolInput input)
    {
        var item = FindPart(doc, input.RequireText("part_id"));
        var oldSpec = JewelData.From(item.Geometry)!.ReadSpec()!;
        var spec = ApplyChanges(oldSpec, input.RequireText("changes"));

        // The assistant cannot see manual work in the values, so the user has to decide about it.
        if (JewelDocument.FindMembers(doc, item).Any(JewelDocument.IsEditedByHand) && !input.ReadFlag("discard_manual_edits"))
        {
            throw new InvalidOperationException("The user changed this part by hand and rebuilding would remove that. Ask the user first, then call again with discard_manual_edits = true.");
        }

        var ids = JewelDocument.Update(doc, item, spec);
        var changed = doc.Objects.FindId(ids[0]);
        var result = Describe(doc, changed);

        if (ClusterAssembly.FindProblems(doc, changed) is { Count: > 0 } problems)
        {
            result["problems"] = new JsonArray(problems.Select(text => (JsonNode)text).ToArray());
        }

        return ToJson(result);
    }

    /// <summary>Puts a full or half bezel on a gem in place of its prongs and rails.</summary>
    public static string SetBezel(RhinoDoc doc, ToolInput input)
    {
        var item = FindPart(doc, input.RequireText("gem_id"));

        if (JewelData.From(item.Geometry)!.ReadSpec() is not GemSpec gem)
        {
            throw new ArgumentException("gem_id must be the id of a gem.");
        }

        var bezel = BezelSpec.CreateFor(gem, input.ReadFlag("half"));
        bezel.thickness = input.ReadNumber("thickness", bezel.thickness);
        bezel.overlap = input.ReadNumber("overlap", bezel.overlap);
        bezel.above = input.ReadNumber("above", bezel.above);
        bezel.below = input.ReadNumber("below", bezel.below);
        bezel.openWidth = input.ReadNumber("opening_width", bezel.openWidth);
        bezel.openDepth = input.ReadNumber("opening_depth", bezel.openDepth);
        bezel.openAngle = input.ReadNumber("opening_direction", bezel.openAngle);

        return ToJson(Describe(doc, doc.Objects.FindId(BezelAssembly.Add(doc, item, bezel, true)[0])));
    }

    /// <summary>Adds a pattern to a ring, or changes or removes one that is there.</summary>
    public static string EngraveRing(RhinoDoc doc, ToolInput input)
    {
        var item = FindPart(doc, input.RequireText("ring_id"));

        if (JewelData.From(item.Geometry)!.ReadSpec() is not RingSpec ring)
        {
            throw new ArgumentException("ring_id must be the id of a ring.");
        }

        var number = (int)input.ReadNumber("engraving", 0);

        if (number < 0 || number > ring.engravings.Count)
        {
            throw new ArgumentException($"This ring has {ring.engravings.Count} engravings.");
        }

        var engraving = number == 0 ? new EngravingSpec() : ring.engravings[number - 1];

        if (number == 0)
        {
            engraving.SetCurves(ReadPattern(doc, input));
            ring.engravings.Add(engraving);
        }

        if (input.ReadFlag("remove"))
        {
            ring.engravings.Remove(engraving);
        }

        engraving.surface = input.ReadChoice("surface", engraving.surface);
        engraving.depth = input.ReadNumber("depth", engraving.depth);
        engraving.lineWidth = input.ReadNumber("line_width", engraving.lineWidth);
        engraving.isFilled = input.ReadFlag("fill_area", engraving.isFilled);
        engraving.scale = input.ReadNumber("scale", engraving.scale);
        engraving.position = input.ReadNumber("position", engraving.position);
        engraving.shift = input.ReadNumber("shift", engraving.shift);
        engraving.count = (int)input.ReadNumber("count", engraving.count);
        engraving.step = input.ReadNumber("step", engraving.step);
        engraving.isMirrored = input.ReadFlag("mirror", engraving.isMirrored);

        return ToJson(Describe(doc, doc.Objects.FindId(JewelDocument.Update(doc, item, ring)[0])));
    }

    /// <summary>Reads a pattern from curves in the document or from lists of points.</summary>
    private static List<Rhino.Geometry.Curve> ReadPattern(RhinoDoc doc, ToolInput input)
    {
        try
        {
            if (input.Has("curve_ids"))
            {
                var curves = JsonSerializer.Deserialize<List<Guid>>(input.RequireText("curve_ids"))!
                    .Select(id => doc.Objects.FindId(id)?.Geometry as Rhino.Geometry.Curve ?? throw new ArgumentException($"No curve has the id '{id}'.")).ToList();

                return EngravingAssembly.Flatten(doc, curves, doc.Views.ActiveView.ActiveViewport.ConstructionPlane());
            }

            return JsonSerializer.Deserialize<List<List<double[]>>>(input.RequireText("lines"))!.Select(points =>
            {
                if (points.Count < 2 || points.Any(point => point.Length != 2))
                {
                    throw new ArgumentException("Every line needs two or more points such as [1.5, 0.2].");
                }

                var places = points.Select(point => new Rhino.Geometry.Point3d(point[0], point[1], 0)).ToList();
                var isClosed = places.Count > 3 && places[0].DistanceTo(places[^1]) < 1e-6;

                return Rhino.Geometry.Curve.CreateInterpolatedCurve(places, 3, isClosed ? Rhino.Geometry.CurveKnotStyle.ChordPeriodic : Rhino.Geometry.CurveKnotStyle.Chord)
                    ?? throw new ArgumentException("A line of the pattern could not be made.");
            }).ToList();
        }
        catch (JsonException error)
        {
            throw new ArgumentException($"The pattern could not be read: {error.Message}");
        }
    }

    /// <summary>Adds beads on the rim of a ring or bezel.</summary>
    public static string AddMilgrain(RhinoDoc doc, ToolInput input)
    {
        var beads = new MilgrainSpec();
        beads.beadSize = input.ReadNumber("bead_size", beads.beadSize);
        beads.depth = input.ReadNumber("depth", beads.beadSize / 2);
        beads.spacing = input.ReadNumber("spacing", beads.beadSize);

        return ToJson(Describe(doc, doc.Objects.FindId(MilgrainAssembly.AddOnRim(doc, FindPart(doc, input.RequireText("part_id")), beads)[0])));
    }

    /// <summary>Puts a gem with its prongs and rails on top of a ring.</summary>
    public static string SeatGem(RhinoDoc doc, ToolInput input)
    {
        var gem = FindPart(doc, input.RequireText("gem_id"));
        var ring = FindPart(doc, input.RequireText("ring_id"));
        RingAssembly.SeatGem(doc, gem, ring, input.ReadNumber("culet_gap", RingSeat.defaultLift));

        return ToJson(Describe(doc, doc.Objects.FindId(gem.Id)));
    }

    /// <summary>Merges the changed values into the parameters and refuses names that do not exist.</summary>
    public static JewelSpec ApplyChanges(JewelSpec spec, string changes)
    {
        try
        {
            var values = JsonNode.Parse(spec.ToJson())!.AsObject();

            if (JsonNode.Parse(changes) is not JsonObject updates || updates.Count == 0)
            {
                throw new ArgumentException("changes must be a JSON object such as {\"size\": 7}.");
            }

            foreach (var (name, value) in updates)
            {
                if (hiddenValues.Contains(name) || !values.ContainsKey(name))
                {
                    var allowed = values.Select(pair => pair.Key).Where(key => !hiddenValues.Contains(key));

                    throw new ArgumentException($"'{name}' is not a value of this part. Use: {string.Join(", ", allowed)}.");
                }

                values[name] = value?.DeepClone();
            }

            // A shoulder size that is given wins over the automatic one.
            if (updates.Any(pair => pair.Key is "shoulderReach" or "shoulderRise" or "shoulderSpread" or "shoulderWidth") && !updates.ContainsKey("shouldersFollowGem"))
            {
                values["shouldersFollowGem"] = false;
            }

            // An opening that is given wins over the automatic one.
            if (updates.ContainsKey("opening") && !updates.ContainsKey("openingFollowsGems"))
            {
                values["openingFollowsGems"] = false;
            }

            return JewelSpec.FromJson(values.ToJsonString())!;
        }
        catch (JsonException error)
        {
            throw new ArgumentException($"changes could not be read: {error.Message}");
        }
    }

    /// <summary>Finds a part by id.</summary>
    private static RhinoObject FindPart(RhinoDoc doc, string id)
    {
        var item = Guid.TryParse(id, out var guid) ? doc.Objects.FindId(guid) : null;

        if (item is null || JewelData.From(item.Geometry) is null)
        {
            throw new ArgumentException($"No JustGems part has the id '{id}'. Call list_parts for the current ids.");
        }

        return item;
    }

    /// <summary>Describes a part for the assistant.</summary>
    private static JsonObject Describe(RhinoDoc doc, RhinoObject item)
    {
        var data = JewelData.From(item.Geometry)!;
        var spec = data.ReadSpec()!;
        var values = JsonNode.Parse(spec.ToJson())!.AsObject();
        var type = values["$type"]!.GetValue<string>();
        hiddenValues.ToList().ForEach(name => values.Remove(name));
        var result = new JsonObject
        {
            ["part_id"] = item.Id.ToString(),
            ["type"] = type,
            ["objects"] = JewelDocument.FindMembers(doc, item).Count,
            ["values"] = values
        };

        if (spec is RingSpec ring)
        {
            result["inside_diameter_mm"] = Math.Round(ring.InsideDiameter(), 2);
            result["engravings"] = new JsonArray(ring.engravings.Select(engraving =>
            {
                var shown = JsonSerializer.SerializeToNode(engraving)!.AsObject();
                shown["curves"] = engraving.curves.Count;

                return (JsonNode)shown;
            }).ToArray());
        }

        return result;
    }

    /// <summary>Formats the answer.</summary>
    private static string ToJson(JsonNode node)
    {
        return node.ToJsonString(jsonOptions);
    }
}
