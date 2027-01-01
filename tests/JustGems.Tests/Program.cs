using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace JustGems.Tests;

/// <summary>Starts Rhino inside this process and runs the checks.</summary>
public static class Program
{
    private const string rhinoSystemDir = @"C:\Program Files\Rhino 9\System";

    /// <summary>
    /// Returns the number of failed checks as the exit code.
    /// Two numbers, such as 0 3, run only the first of three parts, so parts can run at the same time.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        SetDllDirectory(rhinoSystemDir);
        AssemblyLoadContext.Default.Resolving += FindRhinoAssembly;

        return args.Length == 2 ? RunInRhino(int.Parse(args[0]), int.Parse(args[1])) : RunInRhino(0, 1);
    }

    /// <summary>Kept apart from Main so RhinoCommon is only loaded after the resolver is ready.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunInRhino(int part, int parts)
    {
        using var core = new Rhino.Runtime.InProcess.RhinoCore(["/nosplash", "/notemplate"], Rhino.Runtime.InProcess.WindowStyle.NoWindow);

        return GeometryChecks.Run(part, parts);
    }

    /// <summary>Loads Rhino assemblies from the installed Rhino 9.</summary>
    private static System.Reflection.Assembly? FindRhinoAssembly(AssemblyLoadContext context, System.Reflection.AssemblyName name)
    {
        var folders = new[] { Path.Combine(rhinoSystemDir, "netcore"), rhinoSystemDir };
        var path = folders.Select(folder => Path.Combine(folder, name.Name + ".dll")).FirstOrDefault(File.Exists);

        return path is null ? null : context.LoadFromAssemblyPath(path);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetDllDirectory(string path);
}
