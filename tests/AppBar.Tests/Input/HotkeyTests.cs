using AppBar.Core.Input;

namespace AppBar.Tests.Input;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Shift+Space")]
    [InlineData("Alt+Shift+Q")]
    [InlineData("Ctrl+F9")]
    [InlineData("Ctrl+Alt+Home")]
    [InlineData("Alt+`", null)]
    [InlineData("Ctrl+Shift+`")]
    public void Survives_the_file(string text, string? expected = "") =>
        Assert.Equal(expected is "" ? text : expected, Hotkey.Parse(text)?.ToString());

    [Theory]
    [InlineData("A", HotkeyProblem.TooSimple)]
    [InlineData("Shift+A", HotkeyProblem.TooSimple)]
    [InlineData("Ctrl+C", HotkeyProblem.TooSimple)]
    [InlineData("Alt+F4", HotkeyProblem.TooSimple)]
    [InlineData("Ctrl+Alt+A", HotkeyProblem.WritesText)] // prawy Alt + A = ą
    [InlineData("Ctrl+Alt+Shift+A", HotkeyProblem.WritesText)] // Ą
    [InlineData("Ctrl+Shift", HotkeyProblem.UnknownKey)]
    public void Refuses_what_other_programs_need(string text, HotkeyProblem problem)
    {
        Assert.Null(Hotkey.Parse(text));
        var parts = text.Split('+');
        string last = parts[^1];
        int key = last switch { "F4" => 0x73, "Shift" => 0, _ => last[0] };
        Assert.Equal(problem, new Hotkey(parts.Contains("Ctrl"), parts.Contains("Alt"), parts.Contains("Shift"), key).Problem);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl+Shift+Space+A")]
    [InlineData("Ctrl+Shift+F12")]
    [InlineData("Ctrl+Shift+Nonsense")]
    public void Bad_text_gives_nothing(string? text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Shown_with_the_localized_space() =>
        Assert.Equal("Ctrl + Shift + Spacja", Hotkey.Parse(Hotkey.Default)!.Value.Display("Spacja"));
}
