using System.Globalization;
namespace AVSystem.Core.Timers;
public enum TimerTimeUnit { Seconds, Minutes }
public static class TimerTimeInput
{
    public static double Seconds(string text, TimerTimeUnit unit)
    {
        if (!Enum.IsDefined(unit) || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new ArgumentException("Enter a valid number, using a dot for decimals (for example, 1.5).");
        var seconds = value * (unit == TimerTimeUnit.Minutes ? 60 : 1);
        if (seconds <= 0 || seconds > 86400 || TimeSpan.FromSeconds(seconds) == TimeSpan.Zero)
            throw new ArgumentException(unit == TimerTimeUnit.Minutes ? "Enter minutes greater than zero and no more than 1440." : "Enter seconds greater than zero and no more than 86400.");
        return seconds;
    }
    public static string Format(double seconds, TimerTimeUnit unit) =>
        (seconds / (unit == TimerTimeUnit.Minutes ? 60 : 1)).ToString("G17", CultureInfo.InvariantCulture);
    public static string Convert(string text, TimerTimeUnit from, TimerTimeUnit to) => Format(Seconds(text, from), to);
}
