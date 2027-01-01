---
name: justgems-ring-from-photo
description: Use when the user sends ring photos or asks for a ring model. Checks the views, asks for the gem and ring size, then builds an editable ring with the justgems tools.
---

# Ring from photos

Build a rough, editable ring from the user's photos. Answer in the user's language. Do the steps in order and wait for the user where a step asks something.

## 1. Check the views

Look at every image and decide which views are there:

- Top: looking down on the gem
- Front: looking through the finger hole
- Side: looking at the edge of the band
- Perspective: an angled view

One image can hold several views. Tell the user which views you found and which are missing. When a view is missing, ask whether they want to send it or continue without it. Say what stays uncertain without it: the top view shows the gem shape and prong positions, the front view shows the band thickness and setting height, the side view shows the band width.

## 2. Confirm what you see

List this briefly and ask the user to correct it:

- Gem shape: one of the shapes of `create_solitaire_ring`. For several gems, list every gem with its shape, color, place and rotation
- How each gem is held: prongs, a full bezel, or a half bezel with two walls and two open sides
- Number of prongs, and whether they run straight down or bend in under the gem
- Whether a small ring holds the gem near its lowest point
- Band: flat or half round, and whether it gets narrower or thinner toward the palm side
- Whether the band rises to the setting and splits into two arms
- Engraved lines: on the outside or the sides of the band, and from where to where
- Rows of small beads (milgrain), and which edges they follow

Say "not clear" when a photo does not show something. Do not present a guess as a fact.

One gem or several gems around the finger, prongs, bezels, gallery rails, split shoulders, engraved lines and rows of beads can be built. Engraving has an even depth, so rounded relief in a photo becomes lines. When the photo shows more, such as a twisted band or windows in the setting, name each of those parts and say that it will be left out.

## 3. Ask for the sizes

Photos have no scale, so ask for these and never guess them:

1. Size of every gem in mm: width, length and height. When the user does not know the height, suggest 60% of the smaller of width and length, and use it only after they agree.
2. Ring size: US size or inside diameter in mm.

Skip a question the user has already answered. When a list of sizes does not match the photo, say what differs and ask which one to use.

The length runs along the finger. When the photo shows a long gem lying across the finger, set `gem_rotation` to 90.

For engraving and beads, ask for the depth and the bead size. Suggest 0.2 mm deep lines and 0.3 mm beads that are half sunk, and use them only after the user agrees.

Estimate the band width and thickness from the photo by comparing them with the gem size the user gave. Tell the user that these are estimates.

## 4. Build

Use the `justgems` server: `create_solitaire_ring` for one gem and `create_cluster_ring` for several gems. Do not model the ring or any part of it with scripts or other tools, because those parts cannot be edited in the JustGems panel.

### Several gems

Give every gem of `create_cluster_ring` its own entry:

- `around`: degrees from the top of the ring. To estimate it, divide the distance from the middle in the top view by the distance from the center of the finger to the gem, and take the arcsine. Positive is right.
- `along`: millimeters up or down in the top view. Two gems above each other need opposite signs.
- `rotation`: counter-clockwise in the top view. At 0 the length of the gem points up.
- `height_on_ring`: girdle above the finger. In the front view the gems in the middle often sit higher than the outer ones.
- `color`: the color in the photo.
- `setting`: `Prongs`, `FullBezel` or `HalfBezel`.

The band is cut open under the gems. When the photo shows a closed band, pass `cut_band` as false, and small gems sit in its surface.

Pass `shoulders` as true when the band rises to the middle gem and splits into two arms. This also works with one gem in `gems`. The gems then keep their place, so give `around` carefully. Gems on the shoulders need about 40 degrees or more to stay clear of the split.

The gems slide together by themselves, so `around` only needs the right order and a rough value. Gems that meet share a prong. Tell the user about every entry in `problems` and fix it with `update_part`.

### One gem

The ring gets a base rail near the culet with the prongs bent into it. When the photo shows straight prongs on gallery rails, pass `base_rail` as false.

### Details

Add these after the ring is right, because every change of the ring then takes longer:

1. `set_bezel` changes how a gem is held.
2. `engrave_ring` cuts lines into the band. Draw one small motif as `lines` in mm, centered on 0, 0, and repeat it with `count`, `step` and `mirror`. Keep the motif smaller than the surface it is on.
3. `add_milgrain` adds beads on the rim of the ring or of a bezel. Other edges and own curves are picked by the user with the `JGMilgrain` command.

When the tool reports a wrong value, explain it and ask the user. Do not change a size they gave.

## 5. Compare and adjust

Capture the Rhino view from the same directions as the photos and compare. Tell the user what matches, what differs and which values were estimates.

Make changes with `update_part`. On a ring with one gem, call `seat_gem` after changing the size of the gem. On a ring with several gems the neighbors make room by themselves, and a gem is moved with `around`, `along` and `seatHeight`. Use `list_parts` to get current ids, and never build a second ring to change the first one.

Tell the user that they can also select a part and edit it in the JustGems panel, which opens with the `JGPanel` command.
