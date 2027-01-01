using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JustGems.Core;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>Adds rows of beads and keeps them on the part they decorate.</summary>
public static class MilgrainAssembly
{
    /// <summary>Adds beads on the rim of a ring or bezel.</summary>
    public static List<Guid> AddOnRim(RhinoDoc doc, RhinoObject host, MilgrainSpec values)
    {
        var data = JewelData.From(host.Geometry) ?? throw new ArgumentException("Select a JustGems ring or bezel.");
        values.paths = ReadRim(data.ReadSpec()!);
        values.followsRim = true;
        SetHost(values, data);

        return JewelDocument.Add(doc, values, data.plane);
    }

    /// <summary>Adds beads on chosen edges of a solid. They follow the solid when JustGems made it.</summary>
    public static List<Guid> AddOnEdges(RhinoDoc doc, RhinoObject host, IEnumerable<int> edges, MilgrainSpec values)
    {
        var data = JewelData.From(host.Geometry);
        var plane = data?.plane ?? Plane.WorldXY;
        var brep = ReadLocal(doc, host, plane);
        values.paths = EdgeTools.CreatePaths(brep, edges);

        if (data is not null)
        {
            SetHost(values, data);
            values.hostMember = JewelDocument.FindMembers(doc, host).FindIndex(member => member.Id == host.Id);
            values.hostEdges = brep.Edges.Count;
        }

        return JewelDocument.Add(doc, values, plane);
    }

    /// <summary>Adds beads on lines that belong to no JustGems part. The curves are in document units.</summary>
    public static List<Guid> AddOnCurves(RhinoDoc doc, IEnumerable<Curve> curves, MilgrainSpec values)
    {
        var toMillimeters = Transform.Scale(Point3d.Origin, 1 / JewelDocument.UnitScale(doc));
        values.paths = curves.Select(source =>
        {
            var curve = source.DuplicateCurve();
            var surface = FindSurface(doc, curve);
            curve.Transform(toMillimeters);
            surface?.Transform(toMillimeters);

            return EdgeTools.CreatePath(curve, surface);
        }).ToList();

        return JewelDocument.Add(doc, values, Plane.WorldXY);
    }

    /// <summary>Adds beads along the sharp lines of a mesh that pass through chosen edges.</summary>
    public static List<Guid> AddOnMesh(RhinoDoc doc, Mesh source, IEnumerable<int> edges, MilgrainSpec values)
    {
        var mesh = source.DuplicateMesh();
        mesh.Scale(1 / JewelDocument.UnitScale(doc));
        values.paths = edges.Distinct().Select(edge => EdgeTools.FollowMeshEdge(mesh, edge)).ToList();

        // Two picks on the same line give the same path, so only the first one is kept.
        values.paths = values.paths.DistinctBy(path => Math.Round(path.curve.ToCurve().GetLength(), 3) + "|" + path.curve.ToCurve().GetBoundingBox(true).Center).ToList();

        return JewelDocument.Add(doc, values, Plane.WorldXY);
    }

    /// <summary>True when the document has beads that can follow a part.</summary>
    public static bool HasBeads(RhinoDoc doc)
    {
        return JewelDocument.FindParts(doc).Any(item => JewelData.From(item.Geometry)!.ReadSpec() is MilgrainSpec beads && beads.hostId != Guid.Empty);
    }

    /// <summary>Moves or rebuilds the beads of every part that changed since the beads were made.</summary>
    public static void Follow(RhinoDoc doc)
    {
        var parts = JewelDocument.FindParts(doc).Select(item => (item, data: JewelData.From(item.Geometry)!)).ToList();
        var done = new HashSet<Guid>();

        foreach (var (item, data) in parts)
        {
            if (done.Contains(item.Id) || data.ReadSpec() is not MilgrainSpec beads || beads.hostId == Guid.Empty)
            {
                continue;
            }

            var members = JewelDocument.FindMembers(doc, item);
            done.UnionWith(members.Select(member => member.Id));
            var hosts = parts.Where(part => part.data.partId == beads.hostId && doc.Objects.FindId(part.item.Id) is not null).ToList();

            if (hosts.Count == 0)
            {
                continue;
            }

            // A copied ring keeps its part id, so the one at the place of the beads is used.
            var host = hosts.MinBy(part => part.data.plane.Origin.DistanceTo(data.plane.Origin));
            var state = StateOf(host.data);

            if (state == beads.hostState)
            {
                continue;
            }

            var isSameShape = state.Split('|')[0] == beads.hostState.Split('|')[0];

            try
            {
                if (!isSameShape)
                {
                    ReadAgain(doc, host.item, host.data, beads);
                }

                beads.hostState = state;
                var breps = isSameShape
                    ? JewelDocument.MoveInDocument(members, beads.ToJson(), host.data.plane)
                    : JewelDocument.BuildInDocument(doc, beads, host.data.plane, data.partId);
                done.UnionWith(JewelDocument.Replace(doc, item, members, beads, breps));
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                RhinoApp.WriteLine($"JustGems: the beads could not follow. {error.Message}");
            }
        }
    }

    /// <summary>Reads the lines of a changed part.</summary>
    private static void ReadAgain(RhinoDoc doc, RhinoObject host, JewelData data, MilgrainSpec beads)
    {
        if (beads.followsRim)
        {
            beads.paths = ReadRim(data.ReadSpec()!);

            return;
        }

        var members = JewelDocument.FindMembers(doc, host);
        var brep = beads.hostMember < members.Count ? ReadLocal(doc, members[beads.hostMember], data.plane) : null;

        // Edge numbers only mean the same while the solid keeps its edges.
        if (brep is null || brep.Edges.Count != beads.hostEdges)
        {
            throw new InvalidOperationException("The part has other edges now. Delete the beads and pick the edges again.");
        }

        beads.paths = EdgeTools.CreatePaths(brep, beads.paths.SelectMany(path => path.edges).ToList());
    }

    /// <summary>Lines on the rim of a part.</summary>
    private static List<BeadPath> ReadRim(JewelSpec spec)
    {
        return spec switch
        {
            RingSpec ring => ring.CreateRim(),
            BezelSpec bezel => bezel.CreateRim(),
            _ => throw new ArgumentException("Only a ring or a bezel has a rim. Pick edges on other parts.")
        };
    }

    /// <summary>Remembers the decorated part.</summary>
    private static void SetHost(MilgrainSpec beads, JewelData data)
    {
        beads.hostId = data.partId;
        beads.hostState = StateOf(data);
    }

    /// <summary>Short text that changes with the values or the place of a part.</summary>
    private static string StateOf(JewelData data)
    {
        var plane = data.plane;
        var numbers = new[] { plane.OriginX, plane.OriginY, plane.OriginZ, plane.XAxis.X, plane.XAxis.Y, plane.XAxis.Z, plane.ZAxis.X, plane.ZAxis.Y, plane.ZAxis.Z };
        var place = string.Join(" ", numbers.Select(number => (Math.Round(number, 4) + 0.0).ToString(CultureInfo.InvariantCulture)));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data.json)))[..16] + "|" + place;
    }

    /// <summary>Copy of a solid in millimeters, relative to a plane.</summary>
    private static Brep ReadLocal(RhinoDoc doc, RhinoObject item, Plane plane)
    {
        if (item.Geometry is not (Brep or Extrusion))
        {
            throw new ArgumentException("Select edges of a solid, mesh edges or curves.");
        }

        var brep = item.Geometry is Extrusion extrusion ? extrusion.ToBrep() : ((Brep)item.Geometry).DuplicateBrep();
        brep.Transform(Transform.Scale(Point3d.Origin, 1 / JewelDocument.UnitScale(doc)) * Transform.PlaneToPlane(plane, Plane.WorldXY));

        return brep;
    }

    /// <summary>Finds the solid a curve is drawn on.</summary>
    private static Brep? FindSurface(RhinoDoc doc, Curve curve)
    {
        var near = 0.05 * JewelDocument.UnitScale(doc);
        var middle = curve.PointAtNormalizedLength(0.5);

        return doc.Objects.GetObjectList(ObjectType.Brep)
            .Where(item => JewelData.From(item.Geometry)?.ReadSpec() is not (MilgrainSpec or GemSpec))
            .Select(item => (Brep)item.Geometry)
            .Where(brep => brep.ClosestPoint(middle).DistanceTo(middle) < near)
            .MinBy(brep => brep.ClosestPoint(middle).DistanceTo(middle))?.DuplicateBrep();
    }
}