using System.Runtime.InteropServices;
using Eto.Drawing;
using Eto.Forms;
using JustGems.Core;
using JustGems.Model;
using Rhino;

namespace JustGems.UI;

/// <summary>Panel that creates parts and edits the selected part. The model is rebuilt on Enter or Apply.</summary>
[Guid("B9D7E4A1-3C52-4F0B-A6D8-0E1F7C2B5A94")]
public sealed class JewelPanel : Panel
{
    private readonly uint documentSerial;
    private readonly Panel formHost = new();
    private readonly Label message = new() { Wrap = WrapMode.Word, TextColor = Colors.OrangeRed };

    private Guid editedId;
    private JewelSpec? editedSpec;
    private bool isHandEditAllowed;
    private bool needsRefresh = true;
    private SpecForm? form;

    /// <summary>Rhino creates one panel per document.</summary>
    public JewelPanel(uint documentSerialNumber)
    {
        documentSerial = documentSerialNumber;
        var buttons = new TableLayout
        {
            Spacing = new Size(4, 4),
            Rows =
            {
                new TableRow(new TableCell(CreateButton("Gem", "_JGGem"), true), new TableCell(CreateButton("Ring", "_JGRing _Enter"), true)),
                new TableRow(new TableCell(CreateButton("Prongs", "_JGProngs _Enter"), true), new TableCell(CreateButton("Gallery rails", "_JGRails _Enter"), true)),
                new TableRow(new TableCell(CreateButton("Solitaire ring", "_JGSolitaire"), true), new TableCell(CreateButton("Seat gem on ring", "_JGSeat"), true)),
                new TableRow(new TableCell(CreateButton("Bezel", "_JGBezel _Enter"), true), new TableCell(CreateButton("Engrave ring", "_JGEngrave"), true)),
                new TableRow(new TableCell(CreateButton("Milgrain", "_JGMilgrain"), true), new TableCell(null, true))
            }
        };
        Padding = 8;
        Content = new Scrollable
        {
            Border = BorderType.None,
            Content = new StackLayout
            {
                Spacing = 10,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Items = { new Label { Text = "Create" }, buttons, formHost, message }
            }
        };
        RhinoDoc.SelectObjects += OnSelection;
        RhinoDoc.DeselectObjects += OnSelection;
        RhinoDoc.DeselectAllObjects += OnDeselectAll;
        RhinoDoc.ReplaceRhinoObject += OnReplace;
        RhinoApp.Idle += OnIdle;
    }

    /// <summary>Stops listening to Rhino when the panel is destroyed.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            RhinoDoc.SelectObjects -= OnSelection;
            RhinoDoc.DeselectObjects -= OnSelection;
            RhinoDoc.DeselectAllObjects -= OnDeselectAll;
            RhinoDoc.ReplaceRhinoObject -= OnReplace;
            RhinoApp.Idle -= OnIdle;
        }

        base.Dispose(disposing);
    }

    /// <summary>Creates a button that runs a JustGems command.</summary>
    private Button CreateButton(string text, string script)
    {
        var button = new Button { Text = text };
        button.Click += (_, _) => RhinoApp.RunScript(documentSerial, script, false);

        return button;
    }

    private void OnSelection(object? sender, Rhino.DocObjects.RhinoObjectSelectionEventArgs e)
    {
        RequestRefresh();
    }

    private void OnDeselectAll(object? sender, Rhino.DocObjects.RhinoDeselectAllObjectsEventArgs e)
    {
        RequestRefresh();
    }

    /// <summary>Reloads the values when the edited part is changed outside of the panel, for example by Undo.</summary>
    private void OnReplace(object? sender, Rhino.DocObjects.RhinoReplaceObjectEventArgs e)
    {
        if (!JewelDocument.isUpdating && e.ObjectId == editedId)
        {
            editedId = Guid.Empty;
            RequestRefresh();
        }
    }

    /// <summary>Asks for a refresh when Rhino is idle. Changes made by the panel itself are skipped.</summary>
    private void RequestRefresh()
    {
        if (!JewelDocument.isUpdating)
        {
            needsRefresh = true;
        }
    }

    /// <summary>Shows the selected part once the selection has settled.</summary>
    private void OnIdle(object? sender, EventArgs e)
    {
        if (!needsRefresh)
        {
            return;
        }

        needsRefresh = false;
        ShowSelection();
    }

    /// <summary>Loads the selected part, or shows a hint when the selection is not exactly one part.</summary>
    private void ShowSelection()
    {
        var doc = RhinoDoc.FromRuntimeSerialNumber(documentSerial);

        if (doc is null)
        {
            return;
        }

        var selected = doc.Objects.GetSelectedObjects(false, false).ToList();
        var first = selected.FirstOrDefault(item => JewelData.From(item.Geometry) is not null);
        var members = first is null ? [] : JewelDocument.FindMembers(doc, first).Select(item => item.Id).ToHashSet();

        if (first is null || selected.Any(item => !members.Contains(item.Id)))
        {
            editedId = Guid.Empty;
            editedSpec = null;
            form = null;
            message.Text = "";
            formHost.Content = new Label { Text = "Select one JustGems part to edit it.", Wrap = WrapMode.Word };

            return;
        }

        if (members.Contains(editedId))
        {
            return;
        }

        editedId = first.Id;
        editedSpec = JewelData.From(first.Geometry)!.ReadSpec();
        isHandEditAllowed = false;
        message.Text = doc.Objects.GetSelectedObjects(false, false).Any(JewelDocument.IsEditedByHand)
            ? "This part was changed by hand. Changing a value here rebuilds it and removes those changes."
            : "";

        if (editedSpec is not null)
        {
            ShowForm(doc, editedSpec, JewelData.From(first.Geometry)!.plane);
        }
    }

    /// <summary>Shows the fields of a part.</summary>
    private void ShowForm(RhinoDoc doc, JewelSpec spec, Rhino.Geometry.Plane plane)
    {
        var rails = spec is ProngSpec prongs ? JewelDocument.FindRails(doc, prongs, plane)?.ReadSpec() as RailSpec : null;
        form = new SpecForm(Apply);
        formHost.Content = form.Create(spec, rails);
    }

    /// <summary>Takes the values from the fields and rebuilds the edited part in the document.</summary>
    private void Apply()
    {
        var doc = RhinoDoc.FromRuntimeSerialNumber(documentSerial);
        var member = doc?.Objects.FindId(editedId);

        if (doc is null || member is null || editedSpec is null || form is null)
        {
            return;
        }

        form.ReadFields();

        if (editedSpec.ToJson() == JewelData.From(member.Geometry)?.json)
        {
            message.Text = "";

            return;
        }

        if (!isHandEditAllowed && JewelDocument.FindMembers(doc, member).Any(JewelDocument.IsEditedByHand))
        {
            var answer = MessageBox.Show(this, "This part was changed by hand. Rebuilding removes those changes. Continue?", "JustGems", MessageBoxButtons.YesNo, MessageBoxType.Warning);

            if (answer != DialogResult.Yes)
            {
                editedId = Guid.Empty;
                needsRefresh = true;

                return;
            }
        }

        isHandEditAllowed = true;

        try
        {
            var ids = JewelDocument.Update(doc, member, editedSpec);
            doc.Objects.Select(ids);
            doc.Views.Redraw();
            var changed = doc.Objects.FindId(ids[0]);
            message.Text = string.Join("\n", ClusterAssembly.FindProblems(doc, changed));

            // Some fields follow from others, so the form is filled again and the cursor goes back to its field.
            var previous = form;
            var data = JewelData.From(changed.Geometry)!;
            editedSpec = data.ReadSpec()!;
            ShowForm(doc, editedSpec, data.plane);
            form.TakeFocus(previous);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            message.Text = error.Message;
        }
    }
}
