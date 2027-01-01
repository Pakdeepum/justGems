using System.Globalization;

namespace JustGems.AI;

/// <summary>Values the assistant sent with a tool call. Numbers are accepted as numbers or as text.</summary>
public sealed class ToolInput(IReadOnlyDictionary<string, object> values)
{
    /// <summary>True when a value was sent.</summary>
    public bool Has(string name)
    {
        return values.ContainsKey(name);
    }

    /// <summary>Returns a number or the fallback when it was not sent.</summary>
    public double ReadNumber(string name, double fallback)
    {
        if (!values.TryGetValue(name, out var value))
        {
            return fallback;
        }

        if (value is IConvertible && double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        throw new ArgumentException($"{name} must be a number.");
    }

    /// <summary>Returns a number that must be sent.</summary>
    public double RequireNumber(string name)
    {
        RequireValue(name);

        return ReadNumber(name, 0);
    }

    /// <summary>Returns a text that must be sent.</summary>
    public string RequireText(string name)
    {
        RequireValue(name);

        return Convert.ToString(values[name], CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Returns true when the value was sent as true, or the fallback when it was not sent.</summary>
    public bool ReadFlag(string name, bool fallback = false)
    {
        if (!values.TryGetValue(name, out var value))
        {
            return fallback;
        }

        return string.Equals(Convert.ToString(value, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns one of the names of an enum, or the fallback when it was not sent.</summary>
    public T ReadChoice<T>(string name, T fallback) where T : struct, Enum
    {
        return values.ContainsKey(name) ? RequireChoice<T>(name) : fallback;
    }

    /// <summary>Returns one of the names of an enum that must be sent.</summary>
    public T RequireChoice<T>(string name) where T : struct, Enum
    {
        var text = RequireText(name).Replace(" ", "");
        var match = Enum.GetNames<T>().FirstOrDefault(item => string.Equals(item, text, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            throw new ArgumentException($"{name} must be one of: {string.Join(", ", Enum.GetNames<T>())}.");
        }

        return Enum.Parse<T>(match);
    }

    /// <summary>Stops when a value is missing.</summary>
    private void RequireValue(string name)
    {
        if (!values.ContainsKey(name))
        {
            throw new ArgumentException($"{name} is missing. Ask the user for it when it is not known.");
        }
    }
}
