using System.Globalization;
using Eto.Drawing;
using Eto.Forms;
using JustGems.Core;

namespace JustGems.UI;

/// <summary>Builds the input fields of a part. Typed values stay in the fields until they are accepted with Enter or Apply.</summary>
public sealed class SpecForm(Action accept)
{
    private readonly List<Control> controls = [];
    private readonly List<Action> readers = [];
    private int focusedIndex = -1;

    private readonly DynamicLayout layout = new() { DefaultSpacing = new Size(6, 6) };

    /// <summary>Writes the changed fields into the part, from the top down.</summary>
    public void ReadFields()
    {
        readers.ForEach(read => read());
    }

    /// <summary>Puts the cursor in the field that had it in the form before this one.</summary>
    public void TakeFocus(SpecForm? previous)
    {
        if (previous is not null && previous.focusedIndex >= 0 && previous.focusedIndex < controls.Count)
        {
            controls[previous.focusedIndex].Focus();
        }
    }

    /// <summary>Creates the fields that match the part type. The rails are the ones prongs can connect to.</summary>
    public Control Create(JewelSpec spec, RailSpec? rails)
    {
        switch (spec)
        {
            case GemSpec gem:
                AddGem(gem);
                break;

            case ProngSpec prongs:
                AddProngs(prongs, rails);
                break;

            case RailSpec railSpec:
                AddRails(railSpec);
                break;

            case RingSpec ring:
                AddRing(ring);
                break;

            case BezelSpec bezel:
                AddBezel(bezel);
                break;

            case MilgrainSpec beads:
                AddBeads(beads);
                break;
        }

        var apply = new Button { Text = "Apply (Enter)" };
        apply.Click += (_, _) => accept();
        layout.AddRow(null, apply);

        return layout;
    }

    /// <summary>Gem fields.</summary>
    private void AddGem(GemSpec gem)
    {
        AddTitle("Gem");
        AddChoice("Shape", gem.shape, value => gem.shape = value);
        AddNumber("Width X (mm)", gem.sizeX, value => gem.sizeX = value);
        AddNumber("Length Y (mm)", gem.sizeY, value => gem.sizeY = value);
        AddNumber("Height Z (mm)", gem.sizeZ, value => gem.sizeZ = value);
        AddNumber("Rotation (°)", gem.angle, value => gem.angle = value, -360, 5);
        AddCheck("Flip", gem.flip, value => gem.flip = value);
        AddColor("Color", gem.color, value => gem.color = value);

        if (gem.ringId == Guid.Empty)
        {
            return;
        }

        AddNumber("Around ring (°)", gem.around, value => gem.around = value, -180, 1);
        AddNumber("Along finger (mm)", gem.along, value => gem.along = value, -50);
        AddNumber("Height on ring (mm)", gem.seatHeight, value => gem.seatHeight = value);
        AddNumber("Lean (°)", gem.tilt, value => gem.tilt = value, -180, 1);
        AddCheck("Follow ring surface", gem.onSurface, value => gem.onSurface = value);
    }

    /// <summary>Prong fields. The angle list moves each prong on its own.</summary>
    private void AddProngs(ProngSpec prongs, RailSpec? rails)
    {
        AddTitle("Prongs");
        AddNumber("Count", prongs.angles.Count, value => prongs.angles = ProngSpec.EvenAngles((int)value), 1, 1, 0);
        AddAngles("Angles (°)", prongs.angles, value => prongs.angles = value);
        AddNumber("Diameter (mm)", prongs.diameter, value => prongs.diameter = value);
        AddNumber("Above girdle (mm)", prongs.above, value => prongs.above = value);
        AddConnection(prongs, rails);
        AddNumber("Bend start (mm, 0 = auto)", prongs.bendStart, value => prongs.bendStart = value);
        AddNumber("Below girdle (mm)", prongs.below, value => prongs.below = value);
        AddNumber("Depth into gem (mm)", prongs.depth, value => prongs.depth = value, -10, 0.05);
        AddNumber("Foot taper (0-0.9)", prongs.taper, value => prongs.taper = value, 0, 0.05);
        AddChoice("Cap", prongs.cap, value => prongs.cap = value);

        if (prongs.gem.ringId != Guid.Empty)
        {
            AddCheck("Share with neighbors", prongs.share, value => prongs.share = value);
        }
    }

    /// <summary>List of the rails the prongs can bend into.</summary>
    private void AddConnection(ProngSpec prongs, RailSpec? rails)
    {
        var numbers = new List<int> { ProngSpec.noRail };

        if (rails?.hasBase == true)
        {
            numbers.Add(0);
        }

        numbers.AddRange(Enumerable.Range(1, rails?.count ?? 0));

        // A rail that was removed later stays in the list, so the form shows the real value.
        if (!numbers.Contains(prongs.connectTo))
        {
            numbers.Add(prongs.connectTo);
        }

        var texts = numbers.Select(number => number switch
        {
            ProngSpec.noRail => "None",
            0 => "Base rail",
            _ => $"Rail {number}"
        }).ToList();
        AddList("Connect to", texts, numbers.IndexOf(prongs.connectTo), index => prongs.connectTo = numbers[index]);
    }

    /// <summary>Gallery rail fields.</summary>
    private void AddRails(RailSpec rails)
    {
        AddTitle("Gallery rails");
        AddNumber("Count", rails.count, value => rails.count = (int)value, 0, 1, 0);
        AddNumber("Distance from girdle (mm)", rails.distance, value => rails.distance = value, -50);
        AddNumber("Spacing (mm)", rails.spacing, value => rails.spacing = value);
        AddNumber("Width (mm)", rails.width, value => rails.width = value);
        AddNumber("Height (mm)", rails.height, value => rails.height = value);
        AddNumber("Offset (mm)", rails.offset, value => rails.offset = value, -50);
        AddCheck("Base rail", rails.hasBase, value => rails.hasBase = value);
        AddNumber("Base top above culet (mm)", rails.baseRise, value => rails.baseRise = value);
        AddNumber("Base wall (mm)", rails.baseWidth, value => rails.baseWidth = value);
        AddNumber("Base height (mm)", rails.baseHeight, value => rails.baseHeight = value);
        AddNumber("Gem clearance (mm)", rails.clearance, value => rails.clearance = value, 0, 0.01);
    }

    /// <summary>Ring fields.</summary>
    private void AddRing(RingSpec ring)
    {
        AddTitle("Ring");
        AddChoice("Size system", ring.system, value =>
        {
            // The ring keeps its real size when the unit of the size changes.
            ring.size = Math.Round(RingSize.FromDiameter(value, ring.InsideDiameter()), 2);
            ring.system = value;
        });
        AddNumber(ring.system == RingSizeSystem.US ? "US size" : "Inside diameter (mm)", ring.size, value => ring.size = value, 0, 0.25);
        AddRow("Inside diameter", new Label { Text = $"{ring.InsideDiameter():0.00} mm" });
        AddNumber("Width top (mm)", ring.widthTop, value => ring.widthTop = value);
        AddNumber("Width bottom (mm)", ring.widthBottom, value => ring.widthBottom = value);
        AddNumber("Thickness top (mm)", ring.thicknessTop, value => ring.thicknessTop = value);
        AddNumber("Thickness bottom (mm)", ring.thicknessBottom, value => ring.thicknessBottom = value);
        AddChoice("Profile", ring.profile, value => ring.profile = value);
        AddCheck("Opening follows gems", ring.openingFollowsGems, value => ring.openingFollowsGems = value);
        AddNumber("Opening (°, 0 = full circle)", ring.opening, value =>
        {
            // A value that is typed in wins over the automatic one.
            ring.opening = value;
            ring.openingFollowsGems = false;
        }, 0, 5);
        AddCheck("Split shoulders", ring.hasShoulders, value =>
        {
            ring.hasShoulders = value;

            if (value)
            {
                // Shoulders only work on a closed band with flat sides.
                ring.profile = RingProfile.Flat;
                ring.openingFollowsGems = false;
                ring.opening = 0;
            }
        });

        if (ring.hasShoulders)
        {
            AddShoulders(ring);
        }

        foreach (var engraving in ring.engravings.ToList())
        {
            AddEngraving(ring, engraving);
        }
    }

    /// <summary>Shoulder fields. A size that is typed in wins over the automatic fit.</summary>
    private void AddShoulders(RingSpec ring)
    {
        void AddSize(string label, double value, Action<double> set)
        {
            AddNumber(label, value, typed =>
            {
                set(typed);
                ring.shouldersFollowGem = false;
            });
        }

        AddCheck("Shoulders follow gem", ring.shouldersFollowGem, value => ring.shouldersFollowGem = value);
        AddSize("Shoulder reach (mm)", ring.shoulderReach, value => ring.shoulderReach = value);
        AddSize("Shoulder rise (mm)", ring.shoulderRise, value => ring.shoulderRise = value);
        AddSize("Shoulder spread (mm)", ring.shoulderSpread, value => ring.shoulderSpread = value);
        AddSize("Arm width (mm)", ring.shoulderWidth, value => ring.shoulderWidth = value);
        AddNumber("Shoulder thickness (mm)", ring.shoulderThickness, value => ring.shoulderThickness = value);
        AddNumber("Split length (0.1-0.85)", ring.shoulderSplit, value => ring.shoulderSplit = value, 0.1, 0.05);
    }

    /// <summary>Fields of one pattern on the ring.</summary>
    private void AddEngraving(RingSpec ring, EngravingSpec engraving)
    {
        AddTitle($"Engraving {ring.engravings.IndexOf(engraving) + 1}");
        AddChoice("Surface", engraving.surface, value => engraving.surface = value);
        AddNumber("Depth (mm)", engraving.depth, value => engraving.depth = value, 0, 0.05);
        AddNumber("Line width (mm)", engraving.lineWidth, value => engraving.lineWidth = value, 0, 0.05);
        AddCheck("Cut closed areas", engraving.isFilled, value => engraving.isFilled = value);
        AddNumber("Scale", engraving.scale, value => engraving.scale = value, 0, 0.05);
        AddNumber("Position (°)", engraving.position, value => engraving.position = value, -360, 5);
        AddNumber("Shift (mm)", engraving.shift, value => engraving.shift = value, -50);
        AddNumber("Copies", engraving.count, value => engraving.count = (int)value, 1, 1, 0);
        AddNumber("Step (°, 0 = all around)", engraving.step, value => engraving.step = value, -360, 5);
        AddCheck("Mirror to other side", engraving.isMirrored, value => engraving.isMirrored = value);
        AddCheck("Remove this engraving", false, _ => ring.engravings.Remove(engraving));
    }

    /// <summary>Bezel fields.</summary>
    private void AddBezel(BezelSpec bezel)
    {
        AddTitle("Bezel");
        AddNumber("Thickness (mm)", bezel.thickness, value => bezel.thickness = value, 0, 0.05);
        AddNumber("Overlap on gem (mm)", bezel.overlap, value => bezel.overlap = value, 0, 0.05);
        AddNumber("Above girdle (mm)", bezel.above, value => bezel.above = value);
        AddNumber("Below girdle (mm)", bezel.below, value => bezel.below = value);
        AddNumber("Gem clearance (mm)", bezel.clearance, value => bezel.clearance = value, 0, 0.01);
        AddCheck("Half bezel", bezel.isHalf, value => bezel.isHalf = value);

        if (!bezel.isHalf)
        {
            return;
        }

        AddNumber("Opening width (mm)", bezel.openWidth, value => bezel.openWidth = value);
        AddNumber("Opening depth (mm)", bezel.openDepth, value => bezel.openDepth = value);
        AddNumber("Opening direction (°)", bezel.openAngle, value => bezel.openAngle = value, -360, 5);
    }

    /// <summary>Milgrain fields.</summary>
    private void AddBeads(MilgrainSpec beads)
    {
        AddTitle("Milgrain");
        AddNumber("Bead size (mm)", beads.beadSize, value => beads.beadSize = value, 0, 0.05);
        AddNumber("Depth in metal (mm)", beads.depth, value => beads.depth = value, 0, 0.05);
        AddNumber("Spacing (mm)", beads.spacing, value => beads.spacing = value, 0, 0.05);
    }

    /// <summary>Adds the heading of the form.</summary>
    private void AddTitle(string text)
    {
        layout.AddRow(new Label { Text = text, Font = SystemFonts.Bold() });
    }

    /// <summary>Adds one label with its field. Enter in the field accepts all values.</summary>
    private void AddField(string label, Control control, Action read)
    {
        var index = controls.Count;
        controls.Add(control);
        readers.Add(read);
        control.GotFocus += (_, _) => focusedIndex = index;
        control.KeyDown += (_, e) =>
        {
            if (e.Key == Keys.Enter)
            {
                // The field finishes reading the typed text first.
                Application.Instance.AsyncInvoke(accept);
                e.Handled = true;
            }
        };
        AddRow(label, control);
    }

    /// <summary>Adds one label with a control.</summary>
    private void AddRow(string label, Control control)
    {
        layout.AddRow(new Label { Text = label, VerticalAlignment = VerticalAlignment.Center }, control);
    }

    /// <summary>Adds a number field.</summary>
    private void AddNumber(string label, double value, Action<double> set, double minimum = 0, double step = 0.1, int decimals = 2)
    {
        var stepper = new NumericStepper { MinValue = minimum, MaxValue = 1000, Increment = step, MaximumDecimalPlaces = decimals, Value = value };

        // The field rounds the value, so only a real change is written back.
        var current = stepper.Value;
        AddField(label, stepper, () =>
        {
            if (stepper.Value != current)
            {
                current = stepper.Value;
                set(current);
            }
        });
    }

    /// <summary>Adds a list field.</summary>
    private void AddChoice<T>(string label, T value, Action<T> set) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        AddList(label, values.Select(item => SplitWords(item.ToString())).ToList(), Array.IndexOf(values, value), index => set(values[index]));
    }

    /// <summary>Adds a list field with its own texts.</summary>
    private void AddList(string label, List<string> texts, int selected, Action<int> set)
    {
        var list = new DropDown();
        texts.ForEach(text => list.Items.Add(text));
        list.SelectedIndex = selected;
        var current = selected;
        AddField(label, list, () =>
        {
            if (list.SelectedIndex >= 0 && list.SelectedIndex != current)
            {
                current = list.SelectedIndex;
                set(current);
            }
        });
    }

    /// <summary>Adds a check box.</summary>
    private void AddCheck(string label, bool value, Action<bool> set)
    {
        var check = new CheckBox { Checked = value };
        var current = value;
        AddField(label, check, () =>
        {
            if (check.Checked == true != current)
            {
                current = !current;
                set(current);
            }
        });
    }

    /// <summary>Adds a color field. An empty color shows the color of the gem layer.</summary>
    private void AddColor(string label, string value, Action<string> set)
    {
        var picker = new ColorPicker { Value = value.Length > 0 ? Color.Parse(value) : Colors.DeepSkyBlue };
        var current = picker.Value;
        AddField(label, picker, () =>
        {
            if (picker.Value != current)
            {
                current = picker.Value;
                set($"#{current.Rb:X2}{current.Gb:X2}{current.Bb:X2}");
            }
        });
    }

    /// <summary>Adds a comma separated angle list. A text that cannot be read goes back to the last good one.</summary>
    private void AddAngles(string label, List<double> value, Action<List<double>> set)
    {
        var current = string.Join(", ", value.Select(angle => angle.ToString("0.##", CultureInfo.InvariantCulture)));
        var box = new TextBox { Text = current };
        AddField(label, box, () =>
        {
            if (box.Text == current)
            {
                return;
            }

            var angles = new List<double>();

            foreach (var part in box.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var angle))
                {
                    box.Text = current;

                    return;
                }

                angles.Add(angle);
            }

            if (angles.Count == 0)
            {
                box.Text = current;

                return;
            }

            current = box.Text;
            set(angles);
        });
    }

    /// <summary>Turns a name such as EmeraldCut into "Emerald Cut".</summary>
    private static string SplitWords(string name)
    {
        return System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
    }
}
