using System.Text.Json.Nodes;
using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>Values of a new ring with several gems. Sizes of 0 are picked to suit each gem.</summary>
public sealed class ClusterSpec
{
    public RingSpec ring { get; set; } = new();
    public List<GemSpec> gems { get; set; } = [];

    /// <summary>How each gem is held, in the order of the gems. Missing entries are prongs.</summary>
    public List<GemHolding> holdings { get; set; } = [];

    /// <summary>Cuts the band open under the gems. Otherwise the gems sit in a closed band.</summary>
    public bool cutsBand { get; set; } = true;

    public double prongDiameter { get; set; }
    public int railCount { get; set; } = 2;
    public bool shareProngs { get; set; } = true;

    /// <summary>Slides the gems together until they sit next to each other.</summary>
    public bool arrange { get; set; } = true;
}

/// <summary>Builds rings that carry several gems and keeps gems, prongs, rails and band together when one of them changes.</summary>
public static class ClusterAssembly
{
    /// <summary>Values that change when a gem only moves to another place on the ring.</summary>
    private static readonly string[] positionValues = ["around", "along", "seatHeight", "ringId", "color", "tilt", "onSurface"];

    /// <summary>A gem on a ring with the prongs and rails around it.</summary>
    private sealed class Seat(RhinoObject item, GemSpec storedGem, GemSpec gem, List<(RhinoObject item, JewelSpec spec)> setting)
    {
        public RhinoObject item { get; } = item;

        /// <summary>Gem as it is stored in the document.</summary>
        public GemSpec storedGem { get; } = storedGem;

        /// <summary>Gem at the place where it really is, before the change.</summary>
        public GemSpec oldGem { get; } = gem;

        public GemSpec newGem { get; set; } = gem.Copy<GemSpec>();
        public List<(RhinoObject item, JewelSpec spec)> setting { get; } = setting;
    }

    /// <summary>Adds a ring with several gems beside the parts that are already there. Returns one object of every part, the ring first.</summary>
    public static List<Guid> Add(RhinoDoc doc, ClusterSpec spec)
    {
        if (spec.gems.Count == 0)
        {
            throw new ArgumentException("At least one gem is needed.");
        }

        if (spec.railCount is < 0 or > 10 || (spec.cutsBand && spec.railCount == 0))
        {
            throw new ArgumentException("Rail count must be between 1 and 10, or 0 on a band that is not cut open.");
        }

        var ring = spec.ring;
        var ringId = Guid.NewGuid();

        ring.openingFollowsGems = spec.cutsBand;
        ring.opening = 0;

        for (var i = 0; i < spec.gems.Count; i++)
        {
            var gem = spec.gems[i];
            gem.RequireValid();
            gem.ringId = ringId;
            var hasBezel = HoldingOf(spec, i) != GemHolding.Prongs;
            gem.wall = hasBezel ? BezelSpec.CreateFor(gem, false).thickness : 0;

            if (gem.seatHeight > 0)
            {
                continue;
            }

            // On a closed band, small gems sit in the metal. A bezel or the gem between shoulders stands above it.
            gem.onSurface = !spec.cutsBand && !hasBezel && !(ring.hasShoulders && gem == TopGem(spec.gems));
            gem.seatHeight = Math.Round(spec.cutsBand
                ? Math.Max(ClusterLayout.LowestSeat(gem), ring.thicknessTop + 0.3)
                : ring.thicknessTop + gem.DepthBelow() + 0.2, 3);
        }

        FitRing(ring, spec.gems);

        if (spec.arrange)
        {
            ClusterLayout.Pack(ring, spec.gems);
            FitRing(ring, spec.gems);
        }

        var settings = spec.gems.Select((gem, i) => CreateSetting(spec, gem, HoldingOf(spec, i))).ToList();
        ClusterLayout.ShareProngs(ring, settings.SelectMany(setting => setting).OfType<ProngSpec>().ToList());

        // Everything is built before the document changes, so a wrong value leaves nothing half done.
        var ringPlane = RingAssembly.FindFreePlane(doc, ring);
        var parts = new List<(JewelSpec spec, List<Brep> breps)> { (ring, JewelDocument.BuildInDocument(doc, ring, ringPlane, ringId)) };

        for (var i = 0; i < spec.gems.Count; i++)
        {
            var plane = WorldPlane(doc, ringPlane, ring, spec.gems[i]);

            foreach (var part in settings[i].Prepend(spec.gems[i]))
            {
                parts.Add((part, JewelDocument.BuildInDocument(doc, part, plane, Guid.NewGuid())));
            }
        }

        var undo = doc.BeginUndoRecord("JustGems cluster ring");

        try
        {
            return parts.Select(part => JewelDocument.Insert(doc, part.spec, part.breps)[0]).ToList();
        }
        finally
        {
            doc.EndUndoRecord(undo);
            doc.Views.Redraw();
        }
    }

    /// <summary>Returns how a gem of a new ring is held.</summary>
    private static GemHolding HoldingOf(ClusterSpec spec, int index)
    {
        return index < spec.holdings.Count ? spec.holdings[index] : GemHolding.Prongs;
    }

    /// <summary>Gem closest to the top of the ring.</summary>
    private static GemSpec TopGem(List<GemSpec> gems)
    {
        return gems.MinBy(gem => Math.Abs(gem.around))!;
    }

    /// <summary>
    /// Fits the shoulders, the opening and the seats of a ring to its gems. Gems that stay on the surface follow the metal.
    /// </summary>
    private static void FitRing(RingSpec ring, List<GemSpec> gems)
    {
        if (ring.hasShoulders && ring.shouldersFollowGem)
        {
            var top = TopGem(gems);
            ring.FitShoulders(top, top.seatHeight, top.wall > 0 ? top.wall : 0.5);
        }

        if (gems.Any(gem => gem.onSurface))
        {
            var body = ring.BuildBody();
            gems.Where(gem => gem.onSurface).ToList().ForEach(gem => ClusterLayout.PlaceOnSurface(ring, body, gem));
        }

        if (ring.openingFollowsGems)
        {
            ring.opening = ClusterLayout.OpeningFor(ring, gems);
        }

        ring.seats = ring.opening > 0 ? [] : gems.Select(gem => gem.Copy<GemSpec>()).ToList();
    }

    /// <summary>Creates a bezel, or prongs and rails, that reach down to the finger or into the closed band.</summary>
    private static List<JewelSpec> CreateSetting(ClusterSpec spec, GemSpec gem, GemHolding holding)
    {
        if (holding != GemHolding.Prongs)
        {
            var bezel = BezelSpec.CreateFor(gem, holding == GemHolding.HalfBezel);
            ClusterLayout.FitSetting(spec.ring, gem, bezel);

            return [bezel];
        }

        var prongs = ProngSpec.CreateFor(gem);
        prongs.diameter = spec.prongDiameter > 0 ? spec.prongDiameter : Math.Round(Math.Clamp(Math.Min(gem.sizeX, gem.sizeY) * 0.25, 0.6, 0.9), 2);
        prongs.depth = Math.Round(prongs.diameter * 0.3, 2);
        prongs.share = spec.shareProngs;
        ClusterLayout.FitSetting(spec.ring, gem, prongs);

        // A gem that sits in the metal needs no rails.
        if (spec.railCount == 0 || gem.onSurface)
        {
            return [prongs];
        }

        var rails = RailSpec.CreateFor(gem);
        rails.count = spec.railCount;
        ClusterLayout.FitSetting(spec.ring, gem, rails);

        return [rails, prongs];
    }

    /// <summary>Returns the ring that carries a gem, or null when the gem stands on its own.</summary>
    public static RhinoObject? FindRing(RhinoDoc doc, GemSpec gem, Plane gemPlane)
    {
        if (gem.ringId == Guid.Empty)
        {
            return null;
        }

        // Copies of a ring keep the part id, so the one that fits the place of the gem is used.
        return JewelDocument.FindParts(doc)
            .Where(item => JewelData.From(item.Geometry) is { } data && data.partId == gem.ringId && data.ReadSpec() is RingSpec)
            .MinBy(item => ExpectedDistance(doc, JewelData.From(item.Geometry)!, gem, gemPlane));
    }

    /// <summary>True when a ring carries gems that are placed around it.</summary>
    public static bool HasGems(RhinoDoc doc, RhinoObject ringItem)
    {
        return FindGems(doc, ringItem).Count > 0;
    }

    /// <summary>Changes one gem. Its neighbors make room when its size changes, but not when it is placed by hand.</summary>
    public static List<Guid> UpdateGem(RhinoDoc doc, RhinoObject ringItem, RhinoObject gemItem, GemSpec gem)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;
        var ring = (RingSpec)ringData.ReadSpec()!;
        var seats = Collect(doc, ringItem);
        var seat = seats.First(item => item.item.Id == gemItem.Id);
        var stored = seat.storedGem;
        gem = gem.Copy<GemSpec>();
        gem.RequireValid();
        gem.wall = seat.oldGem.wall;

        // Values the user did not touch follow the place where the gem really is.
        gem.around = gem.around == stored.around ? seat.oldGem.around : gem.around;
        gem.along = gem.along == stored.along ? seat.oldGem.along : gem.along;
        gem.seatHeight = gem.seatHeight == stored.seatHeight ? seat.oldGem.seatHeight : gem.seatHeight;
        gem.angle = gem.angle == stored.angle ? seat.oldGem.angle : gem.angle;

        // A height or lean that is typed in wins over the surface of the ring.
        if (gem.onSurface && stored.onSurface && (gem.seatHeight != seat.oldGem.seatHeight || gem.tilt != stored.tilt))
        {
            gem.onSurface = false;
        }

        // A deeper gem is lifted, unless the user is setting the height.
        if (gem.seatHeight == seat.oldGem.seatHeight && !gem.onSurface)
        {
            gem.seatHeight = Math.Max(gem.seatHeight, ClusterLayout.LowestSeat(gem));
        }

        seat.newGem = gem;

        if (gem.around == seat.oldGem.around && gem.along == seat.oldGem.along && ShapeOf(gem) != ShapeOf(seat.oldGem))
        {
            ClusterLayout.MakeRoom(ring, ring, seats.Select(item => item.oldGem).ToList(), seats.Select(item => item.newGem).ToList());
        }

        Apply(doc, ringItem, ringData.plane, ring, seats);

        return [gemItem.Id];
    }

    /// <summary>Changes the ring and moves all gems with it, so the gaps between them stay as they were.</summary>
    public static List<Guid> UpdateRing(RhinoDoc doc, RhinoObject ringItem, RingSpec ring)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;
        var oldRing = (RingSpec)ringData.ReadSpec()!;
        var seats = Collect(doc, ringItem);

        if (Math.Abs(oldRing.InsideDiameter() - ring.InsideDiameter()) > 1e-9)
        {
            ClusterLayout.MakeRoom(oldRing, ring, seats.Select(item => item.oldGem).ToList(), seats.Select(item => item.newGem).ToList());
        }

        Apply(doc, ringItem, ringData.plane, ring, seats);

        return [ringItem.Id];
    }

    /// <summary>Changes the prongs or the bezel of one gem. Neighbors share prongs again and make room for a thicker bezel.</summary>
    public static List<Guid> UpdateHolder(RhinoDoc doc, RhinoObject ringItem, RhinoObject member, JewelSpec holder)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;
        var ring = (RingSpec)ringData.ReadSpec()!;
        var partId = JewelData.From(member.Geometry)!.partId;
        var seats = Collect(doc, ringItem);
        var found = false;

        foreach (var seat in seats)
        {
            var index = seat.setting.FindIndex(part => JewelData.From(part.item.Geometry)!.partId == partId);

            if (index >= 0)
            {
                seat.setting[index] = (seat.setting[index].item, holder);

                if (holder is BezelSpec bezel && seat.newGem.wall != bezel.thickness)
                {
                    seat.newGem.wall = bezel.thickness;
                    ClusterLayout.MakeRoom(ring, ring, seats.Select(item => item.oldGem).ToList(), seats.Select(item => item.newGem).ToList());
                }

                found = true;
            }
        }

        // A holder that was moved away from its gem is on its own.
        if (!found)
        {
            return JewelDocument.Rebuild(doc, member, holder, JewelData.From(member.Geometry)!.plane);
        }

        var ids = Apply(doc, ringItem, ringData.plane, ring, seats, partId);

        return ids.Count > 0 ? ids : JewelDocument.FindMembers(doc, member).Select(item => item.Id).ToList();
    }

    /// <summary>Takes over the new place of a gem that was moved, rotated or scaled with the Rhino tools.</summary>
    public static void FollowMovedGem(RhinoDoc doc, RhinoObject ringItem, RhinoObject gemItem, GemSpec before, Plane oldPlane)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;
        var ring = (RingSpec)ringData.ReadSpec()!;
        var gemData = JewelData.From(gemItem.Geometry)!;

        // Gems that moved together with their ring are still in place.
        if (ShapeOf(before) == ShapeOf((GemSpec)gemData.ReadSpec()!) && JewelDocument.IsSamePlane(doc, gemData.plane, WorldPlane(doc, ringData.plane, ring, before)))
        {
            return;
        }

        var seats = Collect(doc, ringItem);
        var seat = seats.First(item => item.item.Id == gemItem.Id);

        // The setting still stands where the gem was, unless it was moved along with the gem.
        var left = JewelDocument.FindFollowers(doc, before, oldPlane).Concat(JewelDocument.FindFollowers(doc, before, gemData.plane));
        seat.setting.AddRange(left.Where(part => seat.setting.All(known => known.item.Id != part.item.Id)));
        seat.newGem.seatHeight = Math.Max(seat.newGem.seatHeight, ClusterLayout.LowestSeat(seat.newGem));
        Apply(doc, ringItem, ringData.plane, ring, seats);
    }

    /// <summary>Brings the gems along when only the ring was moved.</summary>
    public static void FollowMovedRing(RhinoDoc doc, RhinoObject ringItem, Plane oldPlane)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;

        if (!JewelDocument.IsSamePlane(doc, ringData.plane, oldPlane))
        {
            Apply(doc, ringItem, ringData.plane, (RingSpec)ringData.ReadSpec()!, Collect(doc, ringItem, oldPlane));
        }
    }

    /// <summary>Describes what does not fit on the ring that a part belongs to.</summary>
    public static List<string> FindProblems(RhinoDoc doc, RhinoObject member)
    {
        var data = JewelData.From(member.Geometry);
        var spec = data?.ReadSpec();
        var ringItem = spec is RingSpec ? member : spec?.BaseGem() is { } gem ? FindRing(doc, gem, data!.plane) : null;

        if (ringItem is null)
        {
            return [];
        }

        var ring = (RingSpec)JewelData.From(ringItem.Geometry)!.ReadSpec()!;
        var seats = Collect(doc, ringItem);
        var prongs = seats.SelectMany(seat => seat.setting).Select(part => part.spec).OfType<ProngSpec>().ToList();

        return [.. ClusterLayout.FindProblems(ring, seats.Select(seat => seat.oldGem).ToList()), .. ClusterLayout.FindProngProblems(ring, prongs)];
    }

    /// <summary>Returns the gems of a ring.</summary>
    private static List<RhinoObject> FindGems(RhinoDoc doc, RhinoObject ringItem)
    {
        var partId = JewelData.From(ringItem.Geometry)!.partId;

        return JewelDocument.FindParts(doc).Where(item => JewelData.From(item.Geometry) is { } data
            && data.ReadSpec() is GemSpec gem
            && gem.ringId == partId
            && FindRing(doc, gem, data.plane)?.Id == ringItem.Id).ToList();
    }

    /// <summary>
    /// Reads the gems of a ring with their settings. A gem that was moved by hand gets the values of its real place.
    /// Gems that still fit an earlier place of the ring keep their values, so they follow the ring.
    /// </summary>
    private static List<Seat> Collect(RhinoDoc doc, RhinoObject ringItem, Plane? earlierRing = null)
    {
        var ringData = JewelData.From(ringItem.Geometry)!;
        var ring = (RingSpec)ringData.ReadSpec()!;
        var seats = new List<Seat>();

        foreach (var item in FindGems(doc, ringItem))
        {
            var data = JewelData.From(item.Geometry)!;
            var stored = (GemSpec)data.ReadSpec()!;
            var gem = stored.Copy<GemSpec>();
            var isInPlace = JewelDocument.IsSamePlane(doc, data.plane, WorldPlane(doc, ringData.plane, ring, stored))
                || (earlierRing is { } earlier && JewelDocument.IsSamePlane(doc, data.plane, WorldPlane(doc, earlier, ring, stored)));

            if (!isInPlace)
            {
                ReadPlace(doc, ringData.plane, ring, gem, data.plane);
            }

            // A bezel can be added or deleted by hand, so its wall is read from the document.
            var setting = JewelDocument.FindFollowers(doc, stored, data.plane);
            gem.wall = setting.Select(part => part.spec).OfType<BezelSpec>().Select(bezel => bezel.thickness).DefaultIfEmpty(0).Max();
            seats.Add(new Seat(item, stored, gem, setting));
        }

        return seats;
    }

    /// <summary>Turns the plane of a gem into its position values on a ring.</summary>
    private static void ReadPlace(RhinoDoc doc, Plane ringPlane, RingSpec ring, GemSpec gem, Plane actual)
    {
        ringPlane.RemapToPlaneSpace(actual.Origin, out var local);
        ClusterLayout.PlaceAt(ring, gem, local / JewelDocument.UnitScale(doc));
        var expected = WorldPlane(doc, ringPlane, ring, gem);
        var turn = RhinoMath.ToDegrees(Math.Atan2(actual.XAxis * expected.YAxis, actual.XAxis * expected.XAxis));

        if (Math.Abs(turn) > 0.05)
        {
            gem.angle = Math.Round(gem.angle + turn, 2);
        }
    }

    /// <summary>
    /// Writes the new gems, their settings and the ring into the document. Only parts that changed are touched.
    /// Returns the ids of the part that was asked for.
    /// </summary>
    private static List<Guid> Apply(RhinoDoc doc, RhinoObject ringItem, Plane ringPlane, RingSpec ring, List<Seat> seats, Guid wantedPart = default)
    {
        var wasOpen = ((RingSpec)JewelData.From(ringItem.Geometry)!.ReadSpec()!).opening > 0;
        FitRing(ring, seats.Select(seat => seat.newGem).ToList());

        foreach (var seat in seats)
        {
            var needsFit = ShapeOf(seat.newGem) != ShapeOf(seat.storedGem) || seat.newGem.seatHeight != seat.storedGem.seatHeight || wasOpen != ring.opening > 0;

            foreach (var (_, spec) in seat.setting)
            {
                JewelDocument.Follow(spec, seat.storedGem, seat.newGem);

                if (needsFit && spec is RailSpec rails)
                {
                    ClusterLayout.FitSetting(ring, seat.newGem, rails);
                }

                if (needsFit && spec is ProngSpec prongs)
                {
                    ClusterLayout.FitSetting(ring, seat.newGem, prongs);
                }

                if (needsFit && spec is BezelSpec bezel)
                {
                    ClusterLayout.FitSetting(ring, seat.newGem, bezel);
                }
            }

            LinkProngs(seat);
        }

        ClusterLayout.ShareProngs(ring, seats.SelectMany(seat => seat.setting).Select(part => part.spec).OfType<ProngSpec>().ToList());

        // All solids are made first, so a wrong value leaves the document as it was.
        var changes = new List<(RhinoObject item, List<RhinoObject> members, JewelSpec spec, List<Brep> breps)>();

        foreach (var seat in seats)
        {
            var plane = WorldPlane(doc, ringPlane, ring, seat.newGem);
            var isSameShape = ShapeOf(seat.newGem) == ShapeOf(seat.storedGem);

            foreach (var (item, spec) in seat.setting.Prepend((seat.item, seat.newGem)))
            {
                AddChange(item, spec, plane, isSameShape && JewelData.From(item.Geometry)!.partId != wantedPart);
            }
        }

        AddChange(ringItem, ring, ringPlane, false);
        var wanted = new List<Guid>();

        foreach (var (item, members, spec, breps) in changes)
        {
            var partId = JewelData.From(item.Geometry)!.partId;
            var ids = JewelDocument.Replace(doc, item, members, spec, breps);

            if (partId == wantedPart)
            {
                wanted = ids;
            }
        }

        return wanted;

        // Prepares one part. Manual work on the neighbors of the edited part is kept and only moved.
        void AddChange(RhinoObject item, JewelSpec spec, Plane plane, bool keepsManualWork)
        {
            var data = JewelData.From(item.Geometry)!;
            var isInPlace = JewelDocument.IsSamePlane(doc, data.plane, plane);
            var json = spec.ToJson();

            if (isInPlace && json == data.json)
            {
                return;
            }

            var members = JewelDocument.FindMembers(doc, item);
            var isManual = keepsManualWork && members.Any(JewelDocument.IsEditedByHand);
            var isSameShape = ShapeOf(spec) == ShapeOf(data.ReadSpec()!);

            if (isManual && !isSameShape)
            {
                RhinoApp.WriteLine($"JustGems: {spec.LayerName()} that were changed by hand kept their shape.");
            }

            var breps = isSameShape || isManual
                ? JewelDocument.MoveInDocument(members, json, plane)
                : JewelDocument.BuildInDocument(doc, spec, plane, data.partId);
            changes.Add((item, members, spec, breps));
        }
    }

    /// <summary>Gives prongs that bend into a rail the new values of that rail.</summary>
    private static void LinkProngs(Seat seat)
    {
        var (item, spec) = seat.setting.FirstOrDefault(part => part.spec is RailSpec);

        foreach (var prongs in seat.setting.Select(part => part.spec).OfType<ProngSpec>().Where(prongs => prongs.connectTo != ProngSpec.noRail && spec is not null))
        {
            prongs.rails = spec.Copy<RailSpec>();
            prongs.railId = JewelData.From(item.Geometry)!.partId;
            prongs.railShift = [0, 0, 0];
        }
    }

    /// <summary>Parameters without the place on the ring. Parts with the same text have the same solids.</summary>
    private static string ShapeOf(JewelSpec spec)
    {
        var values = JsonNode.Parse(spec.ToJson())!.AsObject();
        RemovePlace(values);

        return values.ToJsonString();

        // The prongs carry a copy of the gem and of the rails, so every level is cleaned.
        static void RemovePlace(JsonObject item)
        {
            positionValues.ToList().ForEach(name => item.Remove(name));
            item.Select(pair => pair.Value).OfType<JsonObject>().ToList().ForEach(RemovePlace);
        }
    }

    /// <summary>Plane of a gem in the document.</summary>
    private static Plane WorldPlane(RhinoDoc doc, Plane ringPlane, RingSpec ring, GemSpec gem)
    {
        var plane = ClusterLayout.PlaneOf(ring, gem);
        plane.Origin *= JewelDocument.UnitScale(doc);
        plane.Transform(Transform.PlaneToPlane(Plane.WorldXY, ringPlane));

        return plane;
    }

    /// <summary>Distance between a gem and the place it should have on a ring.</summary>
    private static double ExpectedDistance(RhinoDoc doc, JewelData ringData, GemSpec gem, Plane gemPlane)
    {
        // A gem that was scaled by hand can be too deep for its height, so the height is not checked here.
        var copy = gem.Copy<GemSpec>();
        copy.seatHeight = Math.Max(copy.seatHeight, ClusterLayout.LowestSeat(copy));

        return WorldPlane(doc, ringData.plane, (RingSpec)ringData.ReadSpec()!, copy).Origin.DistanceTo(gemPlane.Origin);
    }
}
