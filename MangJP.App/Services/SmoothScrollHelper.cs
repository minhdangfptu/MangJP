using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MangJP.App.Services;

public static class SmoothScrollHelper
{
    public static readonly DependencyProperty EnableSmoothScrollProperty =
        DependencyProperty.RegisterAttached(
            "EnableSmoothScroll",
            typeof(bool),
            typeof(SmoothScrollHelper),
            new PropertyMetadata(false, OnEnableChanged));

    public static bool GetEnableSmoothScroll(DependencyObject obj) => (bool)obj.GetValue(EnableSmoothScrollProperty);
    public static void SetEnableSmoothScroll(DependencyObject obj, bool value) => obj.SetValue(EnableSmoothScrollProperty, value);

    private static readonly DependencyProperty StateProperty =
        DependencyProperty.RegisterAttached("State", typeof(ScrollState), typeof(SmoothScrollHelper));

    private static void OnEnableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer sv) return;

        if ((bool)e.NewValue)
        {
            sv.PanningMode = PanningMode.VerticalOnly;
            sv.PreviewMouseWheel += OnPreviewMouseWheel;
            sv.Unloaded += OnUnloaded;
        }
        else
        {
            sv.PreviewMouseWheel -= OnPreviewMouseWheel;
            sv.Unloaded -= OnUnloaded;
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv && sv.GetValue(StateProperty) is ScrollState state)
        {
            state.Stop();
            sv.ClearValue(StateProperty);
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer sv || sv.ScrollableHeight <= 0)
            return;

        // Let Ctrl+Wheel zoom pass through
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            return;

        var state = sv.GetValue(StateProperty) as ScrollState;
        if (state == null)
        {
            state = new ScrollState(sv);
            sv.SetValue(StateProperty, state);
        }

        // Precision touchpad sends smaller deltas (~15-40); standard mouse sends ±120
        double step = -e.Delta * 0.55;
        state.AddDelta(step);
        e.Handled = true;
    }

    private sealed class ScrollState(ScrollViewer sv)
    {
        private double _targetOffset = sv.VerticalOffset;
        private bool _isRendering;

        public void AddDelta(double delta)
        {
            if (!_isRendering)
                _targetOffset = sv.VerticalOffset;

            _targetOffset = Math.Clamp(_targetOffset + delta, 0, sv.ScrollableHeight);

            if (!_isRendering)
            {
                _isRendering = true;
                CompositionTarget.Rendering += OnRendering;
            }
        }

        public void Stop()
        {
            if (_isRendering)
            {
                CompositionTarget.Rendering -= OnRendering;
                _isRendering = false;
            }
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            double current = sv.VerticalOffset;
            double diff = _targetOffset - current;

            if (Math.Abs(diff) < 0.35)
            {
                sv.ScrollToVerticalOffset(_targetOffset);
                Stop();
                return;
            }

            sv.ScrollToVerticalOffset(current + diff * 0.28);
        }
    }
}
