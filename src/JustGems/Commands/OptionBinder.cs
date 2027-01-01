using Rhino.Input;
using Rhino.Input.Custom;

namespace JustGems.Commands;

/// <summary>Connects command line options to the values of a part.</summary>
public sealed class OptionBinder(GetBaseClass getter)
{
    private readonly List<Action<int>> readers = [];

    /// <summary>Adds a number option.</summary>
    public void AddNumber(string name, double value, Action<double> set)
    {
        var option = new OptionDouble(value);
        var index = getter.AddOptionDouble(name, ref option);
        readers.Add(picked => SetWhen(picked == index, () => set(option.CurrentValue)));
    }

    /// <summary>Adds a list option.</summary>
    public void AddChoice<T>(string name, T value, Action<T> set) where T : struct, Enum
    {
        var index = getter.AddOptionEnumList(name, value);
        readers.Add(picked => SetWhen(picked == index, () => set(getter.GetSelectedEnumValue<T>())));
    }

    /// <summary>Adds a yes or no option.</summary>
    public void AddToggle(string name, bool value, Action<bool> set)
    {
        var option = new OptionToggle(value, "No", "Yes");
        var index = getter.AddOptionToggle(name, ref option);
        readers.Add(picked => SetWhen(picked == index, () => set(option.CurrentValue)));
    }

    /// <summary>Stores the option that was just changed.</summary>
    public void Read()
    {
        var picked = getter.OptionIndex();
        readers.ForEach(reader => reader(picked));
    }

    /// <summary>Asks for options until the user accepts. Returns false when the user cancels.</summary>
    public static bool AskOptions(string prompt, Action<OptionBinder> addOptions)
    {
        while (true)
        {
            using var getter = new GetOption();
            getter.SetCommandPrompt(prompt);
            getter.AcceptNothing(true);
            var binder = new OptionBinder(getter);
            addOptions(binder);
            var result = getter.Get();

            if (result != GetResult.Option)
            {
                return result == GetResult.Nothing;
            }

            binder.Read();
        }
    }

    /// <summary>Runs an action when the condition holds.</summary>
    private static void SetWhen(bool condition, Action action)
    {
        if (condition)
        {
            action();
        }
    }
}
