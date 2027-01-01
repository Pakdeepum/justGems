---
name: justgems-ring-from-photo
description: Use when the user sends ring photos or asks for a ring model in Rhino. Checks the views, asks for the gem and ring size, then builds an editable ring with the JustGems plug-in through the Rhino MCP server.
---

# Ring from photos, from Claude Code

Read `src/JustGems/AI/RingFromPhoto.md` and follow its steps. The AI panel in Rhino uses the same file.

Claude Code does not see the `justgems` tools directly. Call them through the `run_csharp` tool of the Rhino MCP server:

```csharp
using Rhino;
dynamic justGems = RhinoApp.GetPlugInObject("JustGems");
Console.WriteLine(justGems.Call("list_parts", "{}"));
```

| Tool | Arguments |
| --- | --- |
| `create_solitaire_ring` | Required: `gem_shape`, `gem_width_x`, `gem_length_y`, `gem_height_z`, `ring_size`. Optional: `ring_size_system` (`US`, `Millimeters`), `gem_rotation`, `prong_count`, `rail_count`, `setting` (`Prongs`, `FullBezel`, `HalfBezel`), `base_rail`, `band_width_top`, `band_width_bottom`, `band_thickness_top`, `band_thickness_bottom`, `band_profile` (`Flat`, `HalfRound`) |
| `create_cluster_ring` | Required: `gems`, `ring_size`. `gems` is an array with one object per gem: `shape`, `width_x`, `length_y`, `height_z`, and optional `around`, `along`, `rotation`, `height_on_ring`, `lean`, `setting`, `color`. Optional: `cut_band`, `shoulders`, `arrange`, `share_prongs`, `prong_diameter`, `rail_count` and the size system and band values of `create_solitaire_ring` |
| `set_bezel` | `gem_id`, optional `half`, `thickness`, `overlap`, `above`, `below`, `opening_width`, `opening_depth`, `opening_direction` |
| `engrave_ring` | `ring_id` and `lines` (array of lines, each an array of `[x, y]` in mm) or `curve_ids`. To change or remove one: `engraving` (number from 1), `remove`. Optional: `surface` (`Outside`, `FrontSide`, `BackSide`, `BothSides`), `depth`, `line_width`, `fill_area`, `scale`, `position`, `shift`, `count`, `step`, `mirror` |
| `add_milgrain` | `part_id` (ring or bezel), optional `bead_size`, `depth`, `spacing` |
| `list_parts` | None |
| `update_part` | `part_id`, `changes` (object with only the values to change), `discard_manual_edits` |
| `seat_gem` | `gem_id`, `ring_id`, optional `culet_gap` |

Gem shapes: Marquise, Round, Trilliant, Oval, Pear, Square, Octagon, EmeraldCut, Baguette, TaperedBaguette, AntiqueCushion, HeartShape, Briolette, Cabochon, PrincessCut.

An answer that starts with `Error:` says what is wrong. Use `get_viewport_image` to compare the model with the photos.

When there is no Rhino MCP server, ask the user to run `MCPConnect` in Rhino and to follow the instructions it shows. Call `list_slots` first. When the user's Rhino is not listed, ask them to run `MCPStart` in it instead of starting a new Rhino. When `GetPlugInObject` returns null, ask the user to run `JGPanel` once, which loads the plug-in.
