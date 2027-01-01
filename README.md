# justGems
Jewel design plugin for rhino9

## Requirements

- Rhino 9 for Windows
- .NET SDK 10 or later, to build

## Build

```powershell
dotnet build JustGems.slnx
```

The plug-in is `src/JustGems/bin/Debug/net10.0-windows/JustGems.rhp`. Drag it into Rhino 9 once to install it.
If Rhino is not in the default folder, add `-p:RhinoSystemDir="<path to Rhino 9\System>"`.

Close Rhino before building again, because Rhino keeps the file open.

## Commands

| Command | Use |
| --- | --- |
| `JGPanel` | Open the panel |
| `JGGem` | Add a gem: 15 shapes, size by X, Y and Z |
| `JGProngs` | Add prongs around a gem |
| `JGRails` | Add gallery rails under a gem |
| `JGRing` | Add a solid ring by US size or inside diameter in mm |
| `JGSolitaire` | Add a ring with one gem, prongs, a gallery rail and a base rail |
| `JGSeat` | Put a gem with its prongs and rails on top of a ring |
| `JGBezel` | Put a full or half bezel on a gem, in place of its prongs and rails |
| `JGEngrave` | Cut flat curves into the outside or the sides of a ring |
| `JGMilgrain` | Add a row of small beads along edges, mesh edges or curves |

Select one part to edit its values in the panel. Press Enter or Apply to rebuild the model. Values that were not applied are dropped when another part is selected.
Prongs and rails follow their gem when it is edited, moved, rotated or scaled.

Rails have an optional base rail: a small ring near the culet that is cut to the shape of the gem. Gallery rails that touch the gem are cut the same way.
Prongs can bend into the base rail or a gallery rail with `Connect to` in the panel, and then follow that rail when it is edited or moved.

The setting on top of a ring follows when the ring size or thickness is edited.

### Bezel, engraving, milgrain and shoulders

- A half bezel is open on two opposite sides. Set the width, depth and direction of the openings in the panel.
- Draw the pattern for `JGEngrave` flat, in millimeters. X of the pattern runs around the ring. On the sides, Y points away from the finger. The groove has an even depth. `FillArea` cuts the whole area inside closed curves.
- The ring keeps the pattern, so it follows a new ring size. Its depth, line width, place and copies are in the panel of the ring.
- `WholeRim` in `JGMilgrain` puts beads on the rim of a ring or bezel. Beads on the rim or on edges of a JustGems part follow that part. Beads on other objects, meshes and curves stay where they are.
- Picking one edge of a mesh takes the whole sharp line it belongs to.
- `Split shoulders` in the panel of a ring adds two arms on each side that rise to the setting. They need a closed band, and the profile becomes `Flat`.

### Rings with several gems

The AI tool `create_cluster_ring` builds them. Every gem, prong, rail and the band can be edited in the panel:

- When a gem gets another size, its neighbors move over. When the ring size changes, the gaps between the gems stay the same.
- `Around ring`, `Along finger` and `Height on ring` place a gem. Moving a gem with the Rhino tools works too. The neighbors then stay, and the panel tells which gems overlap.
- Prongs of gems that meet are shared. Turn that off with `Share with neighbors`.
- The band is cut open under the gems. `Opening follows gems` keeps the cut as wide as the gems, or type an `Opening` in degrees. This also works for a ring without gems.

`samples` has two of these rings, and `half-bezel-ring.3dm` with a half bezel, split shoulders, engraving and milgrain.

## AI

JustGems adds its tools and a ring-from-photo skill to the AI panel of Rhino 9.

1. Run `JGPanel` once, so that the plug-in is loaded.
2. Run `AI`, pick an assistant and sign in.
3. Send photos of a ring (top, front, side and perspective) and ask for a model.

The assistant checks the views, asks for the gem size and ring size, then builds a ring that can be edited in the panel.
It builds one gem or several gems, prongs, bezels, gallery rails, split shoulders, engraved lines and milgrain. The photos are sent to the AI provider you picked.

To use Claude Code instead, run `MCPConnect` in Rhino once and follow its instructions. Then run `MCPStart` in Rhino and open Claude Code in this folder.

## Grasshopper

The build also makes `src/JustGems.Grasshopper/bin/Debug/net10.0-windows/JustGems.Grasshopper.gha` with four components for Grasshopper 1.
To install them, close Rhino and run this once in the project folder. It links Grasshopper to the build folder:

```powershell
Set-Content "$env:APPDATA\Grasshopper\Libraries\JustGems.ghlink" "$PWD\src\JustGems.Grasshopper\bin\Debug\net10.0-windows"
```

The components are on the `JustGems` tab:

| Component | Use |
| --- | --- |
| Gem | Shape, size, rotation and flip. Plug `Gem` into Prongs and Gallery Rails |
| Gallery Rails | Rails and the optional base rail. Plug `Rails` into Prongs to connect them |
| Prongs | Straight prongs, or bent into the rail picked with `Connect to` |
| Ring | US size or inside diameter in mm |

Right-click `Shape`, `Connect to` and the other lists to pick by name. Empty inputs use a value that suits the gem.
Baked solids are plain Rhino objects, so the JustGems panel does not edit them.

## Checks

Starts Rhino without a window and checks the geometry of every shape:

```powershell
dotnet run --project tests/JustGems.Tests
```

To run one fifth of the checks, add `-- 0 5`, `-- 1 5` and so on up to `-- 4 5`. The five can run at the same time.
