using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace ID660
{
    public static class WindowChromeOptions
    {
        public static readonly DependencyProperty IsTitleBarVisibleProperty = DependencyProperty.RegisterAttached(
            "IsTitleBarVisible",
            typeof(bool),
            typeof(WindowChromeOptions),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));

        public static readonly DependencyProperty IsClientAreaDragEnabledProperty = DependencyProperty.RegisterAttached(
            "IsClientAreaDragEnabled",
            typeof(bool),
            typeof(WindowChromeOptions),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetIsTitleBarVisible(DependencyObject element)
        {
            return (bool)element.GetValue(IsTitleBarVisibleProperty);
        }

        public static void SetIsTitleBarVisible(DependencyObject element, bool value)
        {
            element.SetValue(IsTitleBarVisibleProperty, value);
        }

        public static bool GetIsClientAreaDragEnabled(DependencyObject element)
        {
            return (bool)element.GetValue(IsClientAreaDragEnabledProperty);
        }

        public static void SetIsClientAreaDragEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsClientAreaDragEnabledProperty, value);
        }

        public static bool TryStartWindowDrag(Window window, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left
                || e.ButtonState != MouseButtonState.Pressed
                || e.ClickCount != 1
                || (!GetIsTitleBarVisible(window) && !GetIsClientAreaDragEnabled(window))
                || !CanStartWindowDrag(e.OriginalSource as DependencyObject))
            {
                return false;
            }

            try
            {
                window.DragMove();
                e.Handled = true;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static bool CanStartWindowDrag(DependencyObject? source)
        {
            for (var current = source; current is not null; current = GetParent(current))
            {
                if (current is ButtonBase
                    or TextBoxBase
                    or PasswordBox
                    or Selector
                    or Slider
                    or ScrollBar
                    or Thumb
                    or MenuBase
                    or MenuItem
                    or Hyperlink)
                {
                    return false;
                }
            }

            return true;
        }

        private static DependencyObject? GetParent(DependencyObject child)
        {
            return child is Visual
                ? VisualTreeHelper.GetParent(child)
                : LogicalTreeHelper.GetParent(child);
        }
    }
}
