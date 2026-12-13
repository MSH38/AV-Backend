using AVSystem.Core.Timers;
namespace AVSystem.Core.Tests;
public sealed class TimerTimeInputTests
{
    [Theory] [InlineData("10", 600)] [InlineData("1.5", 90)] [InlineData("0.5", 30)]
    public void Minutes_accept_whole_and_fractional_values(string input, double seconds) => Assert.Equal(seconds, TimerTimeInput.Seconds(input, TimerTimeUnit.Minutes));
    [Fact] public void Switching_units_preserves_unsaved_values()
    {
        Assert.Equal("10", TimerTimeInput.Convert("600", TimerTimeUnit.Seconds, TimerTimeUnit.Minutes));
        Assert.Equal("90", TimerTimeInput.Convert("1.5", TimerTimeUnit.Minutes, TimerTimeUnit.Seconds));
        var minutes = TimerTimeInput.Convert("65", TimerTimeUnit.Seconds, TimerTimeUnit.Minutes);
        Assert.Equal(65, TimerTimeInput.Seconds(minutes, TimerTimeUnit.Minutes), 8);
    }
    [Theory] [InlineData("0")] [InlineData("-1")] [InlineData("abc")] [InlineData("NaN")] [InlineData("1441")]
    public void Invalid_minutes_are_rejected(string text) => Assert.Throws<ArgumentException>(() => TimerTimeInput.Seconds(text, TimerTimeUnit.Minutes));
}
