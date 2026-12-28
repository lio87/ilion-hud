using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace IlionHud.Widget.Controls
{
    /// <summary>
    /// One line in the HUD. It is deliberately dumb: it shows a title, an optional sub-line and a
    /// value, and reports "pressed" or "adjusted". All meaning lives in MainPage, so a row's
    /// behaviour can change without touching this control.
    /// </summary>
    public sealed partial class HudRow : UserControl
    {
        private static readonly Brush NormalBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 30, 36, 39));
        private static readonly Brush FocusBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 123, 224, 123));
        private static readonly Brush NormalFill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 20, 24, 26));
        private static readonly Brush FocusFill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 26, 34, 28));
        private static readonly Brush ChipFill = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 27, 34, 36));
        private static readonly Brush ChipBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 42, 52, 56));
        private static readonly Brush TransparentFill = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        private static readonly Brush ChipBorderOn = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 47, 95, 47));

        /// <summary>True when the row is what the game is using now, which the design draws with a green edge.</summary>
        private bool _active;

        public HudRow()
        {
            InitializeComponent();
            IsTabStop = true;
            UseSystemFocusVisuals = false;
            GotFocus += OnGotFocus;
            LostFocus += OnLostFocus;
            PointerPressed += OnPointerPressed;
        }

        public string RowId { get; set; } = "";

        /// <summary>action | choice | toggle | number | info</summary>
        public string Kind { get; set; } = "action";

        public event EventHandler Pressed;
        public event EventHandler<int> Adjusted;

        public void SetTitle(string title) { TitleText.Text = title ?? ""; }

        public void SetSub(string sub)
        {
            SubText.Text = sub ?? "";
            SubText.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
        }

        public void SetValue(string value)
        {
            ValueText.Text = value ?? "";
            ValueText.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

            // One character is a key hint and "ON" is a state, so both get the chip; a setting's
            // value stays plain text.
            var chip = !string.IsNullOrEmpty(value) && (value.Length == 1 || value == "ON");
            ValueChip.Padding = chip ? new Thickness(6, 1, 6, 1) : new Thickness(0);
            ValueChip.Background = chip ? ChipFill : TransparentFill;
            ValueChip.BorderBrush = chip ? (value == "ON" ? ChipBorderOn : ChipBorder) : TransparentFill;
        }

        public void SetTone(byte r, byte g, byte b)
        {
            ValueText.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, r, g, b));
        }

        public void ShowChevron(bool show)
        {
            Chevron.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Read-only rows stay in the list for context but are skipped by the D-pad.</summary>
        public bool Navigable { get { return Kind != "info"; } }

        public void Press()
        {
            var handler = Pressed;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void Adjust(int delta)
        {
            var handler = Adjusted;
            if (handler != null) handler(this, delta);
        }

        /// <summary>Marks the row as the one in use: a green edge, kept even when the focus moves away.</summary>
        public void SetActive(bool active)
        {
            _active = active;
            Refresh();
        }

        private void Refresh()
        {
            var focused = FocusState != FocusState.Unfocused;
            Root.BorderBrush = (focused || _active) ? FocusBorder : NormalBorder;
            Root.Background = focused ? FocusFill : NormalFill;
        }

        private void OnGotFocus(object sender, RoutedEventArgs e)
        {
            Root.BorderBrush = FocusBorder;
            Root.Background = FocusFill;
        }

        private void OnLostFocus(object sender, RoutedEventArgs e)
        {
            // A row that is in use keeps its green edge after the focus moves on.
            Root.BorderBrush = _active ? FocusBorder : NormalBorder;
            Root.Background = NormalFill;
        }

        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            Focus(FocusState.Programmatic);
            if (Navigable) Press();
            e.Handled = true;
        }
    }
}
