using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NinjaRgb;

public partial class MainWindow : Window
{
    private const double KeyUnit = 58.0;
    private const double KeyGap = 4.0;

    private readonly NinjaKeyboardHid _hid = new();
    private readonly IReadOnlyList<KeyDefinition> _keys = KeyboardLayout.CreateNinja61();
    private readonly Dictionary<string, Color> _keyColors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Border> _keyVisuals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _keyLabels = new(StringComparer.OrdinalIgnoreCase);

    private readonly DispatcherTimer _applyTimer;
    private bool _pendingApply;
    private bool _pendingForceCustomMode;
    private bool _isPainting;
    private bool _isErasing;
    private bool _suppressUiEvents;
    private bool _uiReady;

    private Color _brushColor = Color.FromRgb(0, 255, 255);
    private int _brightness = 5;

    private static readonly Color[] QuickSwatches =
    [
        Color.FromRgb(255, 0, 0),
        Color.FromRgb(255, 110, 0),
        Color.FromRgb(255, 230, 0),
        Color.FromRgb(0, 255, 0),
        Color.FromRgb(0, 255, 255),
        Color.FromRgb(0, 120, 255),
        Color.FromRgb(140, 0, 255),
        Color.FromRgb(255, 0, 180),
        Color.FromRgb(255, 255, 255),
        Color.FromRgb(255, 190, 140),
        Color.FromRgb(0, 0, 0)
    ];

    public MainWindow()
    {
        InitializeComponent();
        _uiReady = true;

        _applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(28) };
        _applyTimer.Tick += ApplyTimer_Tick;

        BuildSwatches();
        BuildKeyboardVisuals();
        LoadInitialColors();
        UpdateBrushUi();
        ConnectKeyboard();

        Closing += (_, _) =>
        {
            SaveLastState();
            _hid.Dispose();
        };
    }

    private void BuildSwatches()
    {
        SwatchPanel.Children.Clear();
        foreach (Color c in QuickSwatches)
        {
            var swatch = new Border
            {
                Width = 26,
                Height = 22,
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(0, 0, 6, 4),
                Cursor = Cursors.Hand,
                Background = c == Colors.Black ? new SolidColorBrush(Color.FromRgb(24, 27, 34)) : new SolidColorBrush(c),
                BorderBrush = new SolidColorBrush(Color.FromRgb(75, 85, 110)),
                BorderThickness = new Thickness(1),
                ToolTip = c == Colors.Black ? "Off (#000000)" : ProfileStore.ToHex(c),
                Tag = c
            };
            if (c == Colors.Black)
            {
                swatch.Child = new TextBlock
                {
                    Text = "OFF",
                    FontSize = 8,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(142, 150, 170)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            swatch.MouseLeftButtonDown += (_, _) =>
            {
                SetBrushColor(c);
            };
            SwatchPanel.Children.Add(swatch);
        }
    }

    private void BuildKeyboardVisuals()
    {
        KeyboardCanvas.Children.Clear();
        _keyVisuals.Clear();
        _keyLabels.Clear();

        foreach (KeyDefinition key in _keys)
        {
            double left = key.X * KeyUnit + KeyGap / 2;
            double top = key.Y * KeyUnit + KeyGap / 2;
            double width = key.Width * KeyUnit - KeyGap;
            double height = KeyUnit - KeyGap;

            var label = new TextBlock
            {
                Text = key.Label,
                FontSize = key.Label.Length > 2 ? 10.5 : 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(230, 235, 245)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };

            var border = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1.8),
                Background = new SolidColorBrush(Color.FromRgb(28, 32, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(60, 68, 86)),
                Child = label,
                Cursor = Cursors.Hand,
                Tag = key
            };

            border.MouseLeftButtonDown += Key_MouseLeftButtonDown;
            border.MouseRightButtonDown += Key_MouseRightButtonDown;
            border.MouseEnter += Key_MouseEnter;

            Canvas.SetLeft(border, left);
            Canvas.SetTop(border, top);
            KeyboardCanvas.Children.Add(border);

            _keyVisuals[key.Id] = border;
            _keyLabels[key.Id] = label;
            _keyColors[key.Id] = Colors.Black;
        }
    }

    private void LoadInitialColors()
    {
        RgbProfile? last = ProfileStore.LoadFromFile(ProfileStore.LastStatePath);
        if (last is not null && last.Colors.Count > 0)
        {
            _brightness = Math.Clamp(last.Brightness, 0, 5);
            _suppressUiEvents = true;
            BrightnessSlider.Value = _brightness;
            BrightnessLabel.Text = $"{_brightness} / 5";
            _suppressUiEvents = false;

            foreach (KeyDefinition key in _keys)
            {
                if (last.Colors.TryGetValue(key.Id, out string? hex) && ProfileStore.TryParseHex(hex, out Color c))
                    _keyColors[key.Id] = c;
                else
                    _keyColors[key.Id] = Colors.Black;
            }
            RefreshAllKeyVisuals();
        }
        else
        {
            ApplyRainbowPattern();
        }
    }

    private void ConnectKeyboard()
    {
        bool connected = _hid.Connect();
        StatusDot.Fill = new SolidColorBrush(connected ? Color.FromRgb(34, 197, 94) : Color.FromRgb(239, 68, 68));
        StatusText.Text = connected ? "Connected (USB)" : "Disconnected";
        ApplyButton.IsEnabled = connected;

        if (connected)
        {
            int hwBrightness = _hid.ReadBrightness(_brightness);
            _brightness = hwBrightness;
            _suppressUiEvents = true;
            BrightnessSlider.Value = _brightness;
            BrightnessLabel.Text = $"{_brightness} / 5";
            _suppressUiEvents = false;
            FooterStatus.Text = "Ready — Zeb-Max Ninja 61 detected";
        }
        else
        {
            FooterStatus.Text = "Connect keyboard via USB cable (wired mode) and click Reconnect.";
        }
    }

    private void Key_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: KeyDefinition key })
            return;

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            // Eyedropper
            SetBrushColor(_keyColors[key.Id]);
            FooterStatus.Text = $"Picked {ProfileStore.ToHex(_keyColors[key.Id])} from {key.Label}";
            e.Handled = true;
            return;
        }

        _isPainting = true;
        _isErasing = false;
        PaintKey(key, _brushColor);
        e.Handled = true;
    }

    private void Key_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: KeyDefinition key })
            return;

        _isErasing = true;
        _isPainting = false;
        PaintKey(key, Colors.Black);
        e.Handled = true;
    }

    private void Key_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not Border { Tag: KeyDefinition key })
            return;

        if (_isPainting && e.LeftButton == MouseButtonState.Pressed)
            PaintKey(key, _brushColor);
        else if (_isErasing && e.RightButton == MouseButtonState.Pressed)
            PaintKey(key, Colors.Black);
        else
        {
            _isPainting = false;
            _isErasing = false;
        }
    }

    private void KeyboardCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _isPainting = false;
        _isErasing = false;
    }

    private void KeyboardCanvas_MouseUp(object sender, MouseEventArgs e)
    {
        _isPainting = false;
        _isErasing = false;
    }

    private void PaintKey(KeyDefinition key, Color color)
    {
        if (_keyColors[key.Id] == color)
            return;

        _keyColors[key.Id] = color;
        UpdateKeyVisual(key.Id, color);
        ScheduleApply(forceCustomMode: false);
    }

    private void RefreshAllKeyVisuals()
    {
        foreach (KeyDefinition key in _keys)
            UpdateKeyVisual(key.Id, _keyColors[key.Id]);
    }

    private void UpdateKeyVisual(string keyId, Color color)
    {
        if (!_keyVisuals.TryGetValue(keyId, out Border? border) || !_keyLabels.TryGetValue(keyId, out TextBlock? label))
            return;

        bool isOff = color.R == 0 && color.G == 0 && color.B == 0;
        if (isOff)
        {
            border.Background = new SolidColorBrush(Color.FromRgb(26, 29, 37));
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(56, 62, 78));
            border.Effect = null;
            label.Foreground = new SolidColorBrush(Color.FromRgb(140, 148, 168));
        }
        else
        {
            // Subtle dark-keycap tint + bright LED border + glow
            var tintedBg = Color.FromRgb(
                (byte)(22 + color.R * 0.24),
                (byte)(24 + color.G * 0.24),
                (byte)(30 + color.B * 0.24));

            border.Background = new SolidColorBrush(tintedBg);
            border.BorderBrush = new SolidColorBrush(color);
            border.Effect = new DropShadowEffect
            {
                Color = color,
                BlurRadius = 10,
                ShadowDepth = 0,
                Opacity = 0.55
            };
            label.Foreground = new SolidColorBrush(Color.FromRgb(
                (byte)Math.Min(255, 165 + color.R * 0.35),
                (byte)Math.Min(255, 165 + color.G * 0.35),
                (byte)Math.Min(255, 165 + color.B * 0.35)));
        }
    }

    private void SetBrushColor(Color color)
    {
        _brushColor = color;
        UpdateBrushUi();
    }

    private void UpdateBrushUi()
    {
        _suppressUiEvents = true;
        SliderR.Value = _brushColor.R;
        SliderG.Value = _brushColor.G;
        SliderB.Value = _brushColor.B;
        LabelR.Text = _brushColor.R.ToString();
        LabelG.Text = _brushColor.G.ToString();
        LabelB.Text = _brushColor.B.ToString();
        HexBox.Text = ProfileStore.ToHex(_brushColor);
        ColorPreview.Background = new SolidColorBrush(_brushColor);
        _suppressUiEvents = false;
    }

    private void RgbSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _suppressUiEvents)
            return;

        _brushColor = Color.FromRgb((byte)SliderR.Value, (byte)SliderG.Value, (byte)SliderB.Value);
        LabelR.Text = _brushColor.R.ToString();
        LabelG.Text = _brushColor.G.ToString();
        LabelB.Text = _brushColor.B.ToString();
        HexBox.Text = ProfileStore.ToHex(_brushColor);
        ColorPreview.Background = new SolidColorBrush(_brushColor);
    }

    private void HexBox_Commit(object sender, RoutedEventArgs e) => ApplyHexInput();

    private void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            ApplyHexInput();
    }

    private void ApplyHexInput()
    {
        if (ProfileStore.TryParseHex(HexBox.Text, out Color color))
            SetBrushColor(color);
        else
            HexBox.Text = ProfileStore.ToHex(_brushColor);
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_uiReady || _suppressUiEvents)
            return;

        _brightness = (int)Math.Round(BrightnessSlider.Value);
        BrightnessLabel.Text = $"{_brightness} / 5";
        ScheduleApply(forceCustomMode: true);
    }

    private void ScheduleApply(bool forceCustomMode)
    {
        if (!_hid.IsConnected || LiveApplyCheck.IsChecked != true)
            return;

        _pendingApply = true;
        if (forceCustomMode)
            _pendingForceCustomMode = true;

        if (!_applyTimer.IsEnabled)
            _applyTimer.Start();
    }

    private void ApplyTimer_Tick(object? sender, EventArgs e)
    {
        if (!_pendingApply)
        {
            _applyTimer.Stop();
            return;
        }

        bool force = _pendingForceCustomMode;
        _pendingApply = false;
        _pendingForceCustomMode = false;
        SendFrameToKeyboard(force);
    }

    private void SendFrameToKeyboard(bool ensureCustomMode)
    {
        if (!_hid.IsConnected)
        {
            FooterStatus.Text = "Keyboard disconnected — plug in USB cable and click Reconnect.";
            return;
        }

        bool ok = _hid.ApplyCustomFrame(_keys, _keyColors, _brightness, ensureCustomMode);
        FooterStatus.Text = ok
            ? $"Applied to keyboard (Brightness {_brightness}/5)"
            : "Failed to send RGB frame — check USB connection.";
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        SendFrameToKeyboard(ensureCustomMode: true);
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        ConnectKeyboard();
    }

    private void FillAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (KeyDefinition key in _keys)
            _keyColors[key.Id] = _brushColor;
        RefreshAllKeyVisuals();
        ScheduleApply(forceCustomMode: true);
    }

    private void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (KeyDefinition key in _keys)
            _keyColors[key.Id] = Colors.Black;
        RefreshAllKeyVisuals();
        ScheduleApply(forceCustomMode: true);
    }

    private void PresetWasd_Click(object sender, RoutedEventArgs e)
    {
        foreach (KeyDefinition key in _keys)
            _keyColors[key.Id] = Colors.Black;

        string[] redKeys = ["W", "A", "S", "D"];
        string[] cyanKeys = ["1", "2", "3", "4", "5", "Q", "E", "R", "F", "C", "Space", "LShift", "LCtrl"];
        foreach (string id in redKeys) _keyColors[id] = Color.FromRgb(255, 30, 30);
        foreach (string id in cyanKeys) _keyColors[id] = Color.FromRgb(0, 220, 255);
        _keyColors["Esc"] = Color.FromRgb(255, 190, 0);

        RefreshAllKeyVisuals();
        ScheduleApply(forceCustomMode: true);
        FooterStatus.Text = "Loaded WASD Gaming preset";
    }

    private void PresetRainbow_Click(object sender, RoutedEventArgs e)
    {
        ApplyRainbowPattern();
        ScheduleApply(forceCustomMode: true);
        FooterStatus.Text = "Loaded Rainbow preset";
    }

    private void ApplyRainbowPattern()
    {
        foreach (KeyDefinition key in _keys)
        {
            double hue = (key.CenterX / 15.0) * 360.0;
            _keyColors[key.Id] = HsvToColor(hue, 1.0, 1.0);
        }
        RefreshAllKeyVisuals();
    }

    private static Color HsvToColor(double hue, double saturation, double value)
    {
        hue = (hue % 360 + 360) % 360;
        double c = value * saturation;
        double x = c * (1 - Math.Abs((hue / 60.0) % 2 - 1));
        double m = value - c;

        (double r, double g, double b) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return Color.FromRgb(
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }

    private void SwitchHwMode_Click(object sender, RoutedEventArgs e)
    {
        if (!_hid.IsConnected)
        {
            FooterStatus.Text = "Keyboard disconnected.";
            return;
        }

        string tag = (HwModeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "static";
        (byte mode, byte sub, string label) = tag switch
        {
            "static" => (NinjaKeyboardHid.ModeStatic, (byte)0x01, "Static Cyan"),
            "breathing" => (NinjaKeyboardHid.ModeBreathing, (byte)0x00, "Breathing"),
            "rainbow" => (NinjaKeyboardHid.ModeRainbow, (byte)0x01, "Rainbow Wave"),
            "multi" => (NinjaKeyboardHid.ModeMulticolorPerKey, (byte)0x01, "Multicolor"),
            _ => (NinjaKeyboardHid.ModeStatic, (byte)0x01, "Static")
        };

        bool ok = _hid.SetMode(mode, _brightness, speed: 1, subMode: sub);
        FooterStatus.Text = ok
            ? $"Switched keyboard to built-in mode: {label}"
            : "Failed to switch hardware mode.";
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ProfileStore.ProfilesDir);
        var dialog = new SaveFileDialog
        {
            Title = "Save RGB Profile",
            InitialDirectory = ProfileStore.ProfilesDir,
            Filter = "JSON Profile (*.json)|*.json",
            DefaultExt = ".json",
            FileName = "my-profile.json"
        };
        if (dialog.ShowDialog(this) == true)
        {
            ProfileStore.SaveToFile(dialog.FileName, _brightness, _keyColors);
            FooterStatus.Text = $"Saved profile: {Path.GetFileName(dialog.FileName)}";
        }
    }

    private void LoadProfile_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ProfileStore.ProfilesDir);
        var dialog = new OpenFileDialog
        {
            Title = "Load RGB Profile",
            InitialDirectory = ProfileStore.ProfilesDir,
            Filter = "JSON Profile (*.json)|*.json"
        };
        if (dialog.ShowDialog(this) == true)
        {
            RgbProfile? profile = ProfileStore.LoadFromFile(dialog.FileName);
            if (profile is null)
            {
                FooterStatus.Text = "Could not load profile file.";
                return;
            }

            _brightness = Math.Clamp(profile.Brightness, 0, 5);
            _suppressUiEvents = true;
            BrightnessSlider.Value = _brightness;
            BrightnessLabel.Text = $"{_brightness} / 5";
            _suppressUiEvents = false;

            foreach (KeyDefinition key in _keys)
            {
                if (profile.Colors.TryGetValue(key.Id, out string? hex) && ProfileStore.TryParseHex(hex, out Color c))
                    _keyColors[key.Id] = c;
                else
                    _keyColors[key.Id] = Colors.Black;
            }

            RefreshAllKeyVisuals();
            ScheduleApply(forceCustomMode: true);
            FooterStatus.Text = $"Loaded profile: {Path.GetFileName(dialog.FileName)}";
        }
    }

    private void SaveLastState()
    {
        try
        {
            ProfileStore.SaveToFile(ProfileStore.LastStatePath, _brightness, _keyColors);
        }
        catch
        {
            // Ignore save failures during shutdown
        }
    }
}
