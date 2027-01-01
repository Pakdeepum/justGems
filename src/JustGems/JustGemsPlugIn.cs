using System.Runtime.InteropServices;
using JustGems.AI;
using JustGems.Model;
using JustGems.UI;
using Rhino.PlugIns;
using Rhino.UI;

[assembly: Guid("7C0B5C1E-4D0A-4E39-9B57-2A6C3F1D8E90")]
[assembly: PlugInDescription(DescriptionType.WebSite, "https://github.com/Pakdeepum/justGems")]

namespace JustGems;

/// <summary>Entry point that Rhino loads. Registers the panel and the gem watcher.</summary>
public sealed class JustGemsPlugIn : PlugIn
{
    /// <summary>Gives scripts access to the JustGems tools.</summary>
    public override object GetPlugInObject()
    {
        return new JewelScript();
    }

    /// <summary>Registers everything that must live as long as the plug-in.</summary>
    protected override LoadReturnCode OnLoad(ref string errorMessage)
    {
        Panels.RegisterPanel(this, typeof(JewelPanel), "JustGems", PanelIcon.Create(), PanelType.PerDoc);
        GemWatcher.Start();
        AiPanelBridge.Start();

        return LoadReturnCode.Success;
    }
}
