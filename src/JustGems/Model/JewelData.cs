using System.Runtime.InteropServices;
using JustGems.Core;
using Rhino.DocObjects.Custom;
using Rhino.FileIO;
using Rhino.Geometry;

namespace JustGems.Model;

/// <summary>
/// Parameters stored inside the Rhino geometry. They are saved with the 3dm file,
/// copied with the object and follow it when it is moved.
/// </summary>
[Guid("2E1B6F0C-7A55-4C38-8B7E-51D0C9A4E6F3")]
public sealed class JewelData : UserData
{
    private const int majorVersion = 1;
    private const int minorVersion = 0;

    public string json { get; set; } = "";
    public Plane plane { get; set; } = Plane.WorldXY;
    public Guid partId { get; set; }

    /// <summary>Surface area right after the part was built. Zero means the part was scaled.</summary>
    public double builtArea { get; set; }

    public override string Description => "JustGems parameters";

    public override bool ShouldWrite => json.Length > 0;

    /// <summary>Returns the stored parameters.</summary>
    public JewelSpec? ReadSpec()
    {
        return JewelSpec.FromJson(json);
    }

    /// <summary>Returns the data of an object, or null when JustGems did not make it.</summary>
    public static JewelData? From(GeometryBase? geometry)
    {
        return geometry?.UserData.Find(typeof(JewelData)) as JewelData;
    }

    /// <summary>Copies the values when Rhino copies the object.</summary>
    protected override void OnDuplicate(UserData source)
    {
        if (source is not JewelData data)
        {
            return;
        }

        json = data.json;
        plane = data.plane;
        partId = data.partId;
        builtArea = data.builtArea;
    }

    /// <summary>Follows moves and rotations, and turns scaling into new gem sizes.</summary>
    protected override void OnTransform(Transform transform)
    {
        base.OnTransform(transform);
        var spec = ReadSpec();
        var isScaled = false;

        if (spec?.BaseGem() is { } gem)
        {
            var local = gem.LocalTransform();
            var scaleX = ScaleAlong(transform, local * Vector3d.XAxis);
            var scaleY = ScaleAlong(transform, local * Vector3d.YAxis);
            var scaleZ = ScaleAlong(transform, local * Vector3d.ZAxis);
            isScaled = new[] { scaleX, scaleY, scaleZ }.Any(scale => Math.Abs(scale - 1) > 1e-6);

            if (isScaled)
            {
                gem.sizeX *= scaleX;
                gem.sizeY *= scaleY;
                gem.sizeZ *= scaleZ;
                json = spec.ToJson();
            }
        }
        else
        {
            isScaled = Math.Abs(ScaleAlong(transform, Vector3d.XAxis) - 1) > 1e-6;
        }

        if (isScaled)
        {
            builtArea = 0;
        }

        // Y and Z are kept and X is rebuilt, so a mirrored part still gets a right-handed plane.
        var origin = transform * plane.Origin;
        var yAxis = transform * plane.YAxis;
        var zAxis = transform * plane.ZAxis;
        plane = new Plane(origin, Vector3d.CrossProduct(yAxis, zAxis), yAxis);
    }

    /// <summary>Loads the values from a 3dm file.</summary>
    protected override bool Read(BinaryArchiveReader archive)
    {
        archive.Read3dmChunkVersion(out var major, out _);

        if (major != majorVersion)
        {
            return false;
        }

        json = archive.ReadString();
        plane = archive.ReadPlane();
        partId = archive.ReadGuid();
        builtArea = archive.ReadDouble();

        return !archive.ReadErrorOccured;
    }

    /// <summary>Saves the values to a 3dm file.</summary>
    protected override bool Write(BinaryArchiveWriter archive)
    {
        archive.Write3dmChunkVersion(majorVersion, minorVersion);
        archive.WriteString(json);
        archive.WritePlane(plane);
        archive.WriteGuid(partId);
        archive.WriteDouble(builtArea);

        return !archive.WriteErrorOccured;
    }

    /// <summary>Returns how much a transform stretches a direction of the part.</summary>
    private double ScaleAlong(Transform transform, Vector3d direction)
    {
        var world = plane.XAxis * direction.X + plane.YAxis * direction.Y + plane.ZAxis * direction.Z;

        return (transform * world).Length;
    }
}
