using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>One colour: a rainbow slider, how strong it is, and a box for an exact colour like #F05C62.</summary>
sealed class Picker : Grid
{
    readonly Slider _hue = new() { Maximum = 359, SmallChange = 2, LargeChange = 15 }, _strength = new() { Maximum = 1, SmallChange = .02, LargeChange = .1 };
    readonly TextBox _code = new() { Width = 92, Padding = new(10, 7, 10, 7), MaxLength = 7 }; readonly Border _patch = new() { Width = 30, Height = 30, CornerRadius = new(9) }; bool _setting;
    public string Colour { get; private set; } = "";
    public event Action<string>? Picked;

    public Picker(string name, string colour)
    {
        Margin = new(0, 4, 0, 4); foreach (var w in new[] { new GridLength(44), new GridLength(42), Make.Star(), new GridLength(110), GridLength.Auto }) ColumnDefinitions.Add(new() { Width = w });
        Children.Add(Make.Text(name, 13).At(0, 0)); _patch.HorizontalAlignment = HorizontalAlignment.Left; Children.Add(_patch.At(0, 1));
        var rainbow = new LinearGradientBrush { EndPoint = new(1, 0) }; for (int i = 0; i <= 12; i++) { var c = Palette.Pure(i * 30, 1); rainbow.GradientStops.Add(new(Color.FromRgb(c.R, c.G, c.B), i / 12.0)); }
        Children.Add(Bar(_hue, rainbow).At(0, 2)); Children.Add(Bar(_strength, null).At(0, 3)); _code.Margin = new(10, 0, 0, 0); Children.Add(_code.At(0, 4));
        System.Windows.Automation.AutomationProperties.SetName(_hue, name + " colour"); System.Windows.Automation.AutomationProperties.SetName(_strength, name + " strength"); System.Windows.Automation.AutomationProperties.SetName(_code, name + " colour code");
        _hue.ToolTip = "Colour"; _strength.ToolTip = "Strength"; _code.ToolTip = "An exact colour, like #F05C62";
        _hue.ValueChanged += (_, _) => Slid(); _strength.ValueChanged += (_, _) => Slid();
        _code.TextChanged += (_, _) => { if (!_setting && Rgb.Read(_code.Text) is { } c) { Put(c, false); Picked?.Invoke(Colour); } };
        _code.LostFocus += (_, _) => { _setting = true; _code.Text = Colour; _setting = false; };
        Show(colour);
    }
    Border _faint = null!;
    Grid Bar(Slider s, Brush? track)
    {
        var g = new Grid { Margin = new(0, 0, 10, 0) }; var line = new Border { Height = 8, CornerRadius = new(4), Background = track, Margin = new(2, 0, 2, 0) }; if (track is null) _faint = line;
        s.SetResourceReference(StyleProperty, "Plain"); g.Children.Add(line); g.Children.Add(s); g.VerticalAlignment = VerticalAlignment.Center; return g;
    }
    public void Show(string colour) => Put(Rgb.Read(colour) ?? new(28, 150, 172), true);
    void Put(Rgb c, bool code)
    {
        _setting = true; Colour = c.ToString(); var (h, s) = Palette.HueOf(c); if (s > .02) _hue.Value = h; _strength.Value = s; if (code) _code.Text = Colour; Paint(c); _setting = false;
    }
    void Slid() { if (_setting) return; var c = Palette.Pure(_hue.Value, _strength.Value); Colour = c.ToString(); _setting = true; _code.Text = Colour; _setting = false; Paint(c); Picked?.Invoke(Colour); }
    void Paint(Rgb c)
    {
        _patch.Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); Rgb weak = Palette.Pure(_hue.Value, 0), full = Palette.Pure(_hue.Value, 1);
        _faint.Background = new LinearGradientBrush(Color.FromRgb(weak.R, weak.G, weak.B), Color.FromRgb(full.R, full.G, full.B), 0);
    }
}
