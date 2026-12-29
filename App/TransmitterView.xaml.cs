using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace DjiMic;

public sealed partial class TransmitterView : UserControl
{
    private int currentUnit;
    private string? currentState;
    private int currentBattery;
    private double? currentLevel;
    private string? meterDescription;

    public TransmitterView()
    {
        InitializeComponent();
        GreenEnd.Offset = YellowStart.Offset = Meter.GreenEnd;
        YellowEnd.Offset = RedStart.Offset = Meter.YellowEnd;
    }

    public void Update(int unit, string state, int battery, double? level)
    {
        bool newUnit = currentUnit != unit;
        bool stateChanged = newUnit || currentState != state;
        if (newUnit) Heading.Text = $"TX {unit}";
        if (stateChanged)
        {
            Status.Text = state;
            Status.Foreground = Dot.Fill = BrushFor(state == "Connected" ? "Mint" : "Inactive");
        }
        if (newUnit || currentBattery != battery)
        {
            Body.Stroke = Stand.Stroke = BrushFor(battery switch
            {
                <= 0 => "Inactive",
                5 => "Warning",
                6 or 7 => "Low",
                _ => "Normal"
            });
            Charge.Fill = battery <= 4 ? BrushFor("Mint") : Body.Stroke;
            double height = battery is >= 1 and <= 6 ? (7 - battery) * 12.5 : 0;
            ChargeClip.Rect = new Rect(0, 99 - height, 160, height);
            Slash.Visibility = battery == -1 ? Visibility.Visible : Visibility.Collapsed;
            Question.Visibility = battery == 0 ? Visibility.Visible : Visibility.Collapsed;
            string description = battery switch
            {
                -1 => "disconnected",
                0 => "battery unknown",
                _ => $"battery code {battery} ({7 - battery}/6)"
            };
            Describe(Battery, $"TX {unit} · {description}");
        }
        if (stateChanged || level != currentLevel)
        {
            if (stateChanged || level.HasValue != currentLevel.HasValue)
            {
                Track.Fill = state == "Disconnected" ? BrushFor("InactiveTrack") :
                    level.HasValue ? BrushFor("Track") : null;
                Track.Stroke = !level.HasValue && state != "Disconnected" ? BrushFor("Track") : null;
            }
            currentLevel = level;
            UpdateMeterClip();
            string description = level switch
            {
                null => "unavailable",
                0 => "silent",
                <= Meter.GreenEnd => "active",
                <= Meter.YellowEnd => "high",
                _ => "near maximum"
            };
            if (newUnit || meterDescription != description)
            {
                meterDescription = description;
                Describe(LevelBar, $"TX {unit} · Relative input level {description}");
            }
        }
        currentUnit = unit;
        currentState = state;
        currentBattery = battery;
    }

    private Brush BrushFor(string key) => (Brush)Resources[key];

    private static void Describe(FrameworkElement target, string description)
    {
        AutomationProperties.SetName(target, description);
        ToolTipService.SetToolTip(target, description);
    }

    private void MeterSizeChanged(object sender, SizeChangedEventArgs args) => UpdateMeterClip();

    private void UpdateMeterClip() =>
        MeterClip.Rect = new Rect(0, 0, LevelBar.ActualWidth * (currentLevel ?? 0), LevelBar.ActualHeight);
}
