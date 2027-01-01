using Rhino.Geometry;

namespace JustGems.Core;

/// <summary>Reads lines and directions from the edges of solids and meshes.</summary>
public static class EdgeTools
{
    /// <summary>Outward directions of the faces beside an edge.</summary>
    public static List<Vector3d> NormalsAt(Brep brep, BrepEdge edge, Point3d point)
    {
        return edge.AdjacentFaces().Select(index =>
        {
            var face = brep.Faces[index];
            face.ClosestPoint(point, out var u, out var v);

            // The normal of a face already follows its orientation in the solid.
            return face.NormalAt(u, v);
        }).ToList();
    }

    /// <summary>Joins edges that touch and returns one line of beads for every chain.</summary>
    public static List<BeadPath> CreatePaths(Brep brep, IEnumerable<int> edges)
    {
        var chosen = edges.Distinct().Select(index => brep.Edges[index]).ToList();

        return Curve.JoinCurves(chosen.Select(edge => edge.DuplicateCurve()), 1e-2).Select(chain =>
        {
            var members = chosen.Where(edge => DistanceTo(chain, edge.PointAtNormalizedLength(0.5)) < 1e-2).ToList();

            return BeadPath.Create(chain, point => NormalOn(brep, members, point), members.Select(edge => edge.EdgeIndex).ToList());
        }).ToList();
    }

    /// <summary>Line of beads on a free curve. The direction comes from the closest solid, or points up without one.</summary>
    public static BeadPath CreatePath(Curve curve, Brep? surface)
    {
        return BeadPath.Create(curve, point => surface is not null && surface.ClosestPoint(point, out _, out _, out _, out _, 0, out var normal) ? normal : Vector3d.ZAxis);
    }

    /// <summary>
    /// Follows the sharp line of a mesh in both directions from one edge. It ends where the line splits, turns sharply or closes.
    /// </summary>
    public static BeadPath FollowMeshEdge(Mesh mesh, int startEdge)
    {
        var edges = mesh.TopologyEdges;
        var vertices = mesh.TopologyVertices;
        var faceNormals = mesh.FaceNormals;

        if (faceNormals.Count != mesh.Faces.Count)
        {
            faceNormals.ComputeFaceNormals();
        }

        var used = new HashSet<int> { startEdge };
        var ends = edges.GetTopologyVertices(startEdge);
        var chain = new LinkedList<int>([ends.I, ends.J]);
        Walk(ends.J, ends.I, next => chain.AddLast(next));

        if (chain.First!.Value != chain.Last!.Value)
        {
            Walk(ends.I, ends.J, next => chain.AddFirst(next));
        }

        var points = new Polyline(chain.Select(index => new Point3d(vertices[index])));
        var curve = points.ToPolylineCurve();

        return BeadPath.Create(curve, point =>
        {
            var hit = mesh.ClosestMeshPoint(point, 0);
            var vertex = Enumerable.Range(0, points.Count).MinBy(i => points[i].DistanceTo(point));
            var around = vertices.ConnectedFaces(chain.ElementAt(vertex)).Aggregate(Vector3d.Zero, (sum, face) => sum + (Vector3d)faceNormals[face]);

            return around.Length > 1e-6 ? around : (Vector3d)faceNormals[hit.FaceIndex];
        });

        // Goes from vertex to vertex along edges that are sharp.
        void Walk(int vertex, int previous, Action<int> add)
        {
            const double sharpTurn = 50;
            var first = chain.First!.Value == vertex ? chain.Last!.Value : chain.First!.Value;

            while (true)
            {
                var direction = new Point3d(vertices[vertex]) - new Point3d(vertices[previous]);
                var next = vertices.ConnectedEdges(vertex)
                    .Where(edge => !used.Contains(edge) && IsSharp(edge))
                    .Select(edge => (edge, other: edges.GetTopologyVertices(edge) is var pair && pair.I == vertex ? pair.J : pair.I))
                    .Select(item => (item.edge, item.other, turn: Rhino.RhinoMath.ToDegrees(Vector3d.VectorAngle(direction, new Point3d(vertices[item.other]) - new Point3d(vertices[vertex])))))
                    .Where(item => item.turn < sharpTurn)
                    .OrderBy(item => item.turn)
                    .ToList();

                if (next.Count == 0)
                {
                    return;
                }

                used.Add(next[0].edge);
                add(next[0].other);

                if (next[0].other == first)
                {
                    return;
                }

                previous = vertex;
                vertex = next[0].other;
            }
        }

        // An edge is sharp at an open border or where its faces meet at an angle.
        bool IsSharp(int edge)
        {
            const double smooth = 25;
            var faces = edges.GetConnectedFaces(edge);

            return faces.Length != 2 || Rhino.RhinoMath.ToDegrees(Vector3d.VectorAngle(faceNormals[faces[0]], faceNormals[faces[1]])) > smooth;
        }
    }

    /// <summary>Direction out of the metal at the closest edge, halfway between its faces.</summary>
    private static Vector3d NormalOn(Brep brep, List<BrepEdge> edges, Point3d point)
    {
        var edge = edges.MinBy(item => DistanceTo(item, point))!;
        var sum = NormalsAt(brep, edge, point).Aggregate(Vector3d.Zero, (total, normal) => total + normal);

        return sum.Length > 1e-6 ? sum : Vector3d.ZAxis;
    }

    /// <summary>Distance from a point to a curve.</summary>
    private static double DistanceTo(Curve curve, Point3d point)
    {
        curve.ClosestPoint(point, out var parameter);

        return curve.PointAt(parameter).DistanceTo(point);
    }
}