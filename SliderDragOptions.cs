using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ID660
{
    public static class SliderDragOptions
    {
        private static readonly DependencyPropertyKey HasHandlersPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
            "HasHandlers",
            typeof(bool),
            typeof(SliderDragOptions),
            new PropertyMetadata(false));

        private static readonly DependencyProperty HasHandlersProperty = HasHandlersPropertyKey.DependencyProperty;

        private static readonly DependencyProperty IsDraggingProperty = DependencyProperty.RegisterAttached(
            "IsDragging",
            typeof(bool),
            typeof(SliderDragOptions),
            new PropertyMetadata(false));

        public static readonly DependencyProperty IsDragTrackingEnabledProperty = DependencyProperty.RegisterAttached(
            "IsDragTrackingEnabled",
            typeof(bool),
            typeof(SliderDragOptions),
            new PropertyMetadata(false, OnIsDragTrackingEnabledChanged));

        public static readonly DependencyProperty DragStartedCommandProperty = DependencyProperty.RegisterAttached(
            "DragStartedCommand",
            typeof(ICommand),
            typeof(SliderDragOptions),
            new PropertyMetadata(null));

        public static readonly DependencyProperty DragCompletedCommandProperty = DependencyProperty.RegisterAttached(
            "DragCompletedCommand",
            typeof(ICommand),
            typeof(SliderDragOptions),
            new PropertyMetadata(null));

        public static bool GetIsDragTrackingEnabled(DependencyObject element)
        {
            return (bool)element.GetValue(IsDragTrackingEnabledProperty);
        }

        public static void SetIsDragTrackingEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsDragTrackingEnabledProperty, value);
        }

        public static ICommand? GetDragStartedCommand(DependencyObject element)
        {
            return (ICommand?)element.GetValue(DragStartedCommandProperty);
        }

        public static void SetDragStartedCommand(DependencyObject element, ICommand? value)
        {
            element.SetValue(DragStartedCommandProperty, value);
        }

        public static ICommand? GetDragCompletedCommand(DependencyObject element)
        {
            return (ICommand?)element.GetValue(DragCompletedCommandProperty);
        }

        public static void SetDragCompletedCommand(DependencyObject element, ICommand? value)
        {
            element.SetValue(DragCompletedCommandProperty, value);
        }

        private static bool GetIsDragging(DependencyObject element)
        {
            return (bool)element.GetValue(IsDraggingProperty);
        }

        private static void SetIsDragging(DependencyObject element, bool value)
        {
            element.SetValue(IsDraggingProperty, value);
        }

        private static void OnIsDragTrackingEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Slider slider)
            {
                return;
            }

            var isEnabled = (bool)e.NewValue;
            var hasHandlers = (bool)slider.GetValue(HasHandlersProperty);
            if (isEnabled && !hasHandlers)
            {
                slider.PreviewMouseLeftButtonDown += OnSliderPreviewMouseLeftButtonDown;
                slider.PreviewMouseMove += OnSliderPreviewMouseMove;
                slider.PreviewMouseLeftButtonUp += OnSliderPreviewMouseLeftButtonUp;
                slider.LostMouseCapture += OnSliderLostMouseCapture;
                slider.Unloaded += OnSliderUnloaded;
                slider.SetValue(HasHandlersPropertyKey, true);
                return;
            }

            if (!isEnabled && hasHandlers)
            {
                DetachHandlers(slider);
            }
        }

        private static void OnSliderUnloaded(object sender, RoutedEventArgs e)
        {
            if (sender is Slider slider)
            {
                DetachHandlers(slider);
            }
        }

        private static void DetachHandlers(Slider slider)
        {
            slider.PreviewMouseLeftButtonDown -= OnSliderPreviewMouseLeftButtonDown;
            slider.PreviewMouseMove -= OnSliderPreviewMouseMove;
            slider.PreviewMouseLeftButtonUp -= OnSliderPreviewMouseLeftButtonUp;
            slider.LostMouseCapture -= OnSliderLostMouseCapture;
            slider.Unloaded -= OnSliderUnloaded;
            slider.ClearValue(HasHandlersPropertyKey);
            slider.ClearValue(IsDraggingProperty);
        }

        private static void OnSliderPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Slider slider || !slider.IsEnabled || e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            SetIsDragging(slider, true);
            slider.Focus();
            slider.CaptureMouse();
            ExecuteCommand(GetDragStartedCommand(slider));
            UpdateSliderValue(slider, e.GetPosition(slider));
            e.Handled = true;
        }

        private static void OnSliderPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (sender is not Slider slider || !GetIsDragging(slider))
            {
                return;
            }

            UpdateSliderValue(slider, e.GetPosition(slider));
        }

        private static void OnSliderPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Slider slider || !GetIsDragging(slider))
            {
                return;
            }

            CompleteInteraction(slider, e.GetPosition(slider));
            e.Handled = true;
        }

        private static void OnSliderLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (sender is not Slider slider || !GetIsDragging(slider))
            {
                return;
            }

            CompleteInteraction(slider, Mouse.GetPosition(slider));
        }

        private static void CompleteInteraction(Slider slider, Point point)
        {
            UpdateSliderValue(slider, point);
            SetIsDragging(slider, false);
            ExecuteCommand(GetDragCompletedCommand(slider));

            if (Mouse.Captured == slider)
            {
                slider.ReleaseMouseCapture();
            }
        }

        private static void UpdateSliderValue(Slider slider, Point point)
        {
            var range = slider.Maximum - slider.Minimum;
            if (range <= 0d || slider.ActualWidth <= 0d)
            {
                return;
            }

            var ratio = Math.Max(0d, Math.Min(1d, point.X / slider.ActualWidth));
            slider.Value = slider.Minimum + (ratio * range);
        }

        private static void ExecuteCommand(ICommand? command)
        {
            if (command?.CanExecute(null) == true)
            {
                command.Execute(null);
            }
        }
    }
}
