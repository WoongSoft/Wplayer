using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ID660
{
    public static class WindowShortcutOptions
    {
        private static readonly DependencyPropertyKey HasHandlersPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
            "HasHandlers",
            typeof(bool),
            typeof(WindowShortcutOptions),
            new PropertyMetadata(false));

        private static readonly DependencyProperty HasHandlersProperty = HasHandlersPropertyKey.DependencyProperty;

        public static readonly DependencyProperty F10CommandProperty = DependencyProperty.RegisterAttached(
            "F10Command",
            typeof(ICommand),
            typeof(WindowShortcutOptions),
            new PropertyMetadata(null, OnShortcutCommandChanged));

        public static readonly DependencyProperty SpaceCommandProperty = DependencyProperty.RegisterAttached(
            "SpaceCommand",
            typeof(ICommand),
            typeof(WindowShortcutOptions),
            new PropertyMetadata(null, OnShortcutCommandChanged));

        public static ICommand? GetF10Command(DependencyObject element)
        {
            return (ICommand?)element.GetValue(F10CommandProperty);
        }

        public static void SetF10Command(DependencyObject element, ICommand? value)
        {
            element.SetValue(F10CommandProperty, value);
        }

        public static ICommand? GetSpaceCommand(DependencyObject element)
        {
            return (ICommand?)element.GetValue(SpaceCommandProperty);
        }

        public static void SetSpaceCommand(DependencyObject element, ICommand? value)
        {
            element.SetValue(SpaceCommandProperty, value);
        }

        private static void OnShortcutCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Window window || (bool)window.GetValue(HasHandlersProperty))
            {
                return;
            }

            window.PreviewKeyDown += OnWindowPreviewKeyDown;
            window.PreviewKeyUp += OnWindowPreviewKeyUp;
            window.Closed += OnWindowClosed;
            window.SetValue(HasHandlersPropertyKey, true);
        }

        private static void OnWindowClosed(object? sender, EventArgs e)
        {
            if (sender is not Window window)
            {
                return;
            }

            window.PreviewKeyDown -= OnWindowPreviewKeyDown;
            window.PreviewKeyUp -= OnWindowPreviewKeyUp;
            window.Closed -= OnWindowClosed;
            window.ClearValue(HasHandlersPropertyKey);
        }

        private static void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not Window window)
            {
                return;
            }

            if (TryHandleF10(window, e) || TryHandleSpace(window, e))
            {
                e.Handled = true;
            }
        }

        private static void OnWindowPreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (sender is Window window && IsF10Shortcut(window, e))
            {
                e.Handled = true;
            }
        }

        private static bool TryHandleF10(Window window, KeyEventArgs e)
        {
            if (!IsF10Shortcut(window, e))
            {
                return false;
            }

            if (e.IsRepeat)
            {
                return true;
            }

            var command = GetF10Command(window);
            if (command?.CanExecute(null) != true)
            {
                return false;
            }

            command.Execute(null);
            return true;
        }

        private static bool TryHandleSpace(Window window, KeyEventArgs e)
        {
            if (!HasNoModifiers(e) || (e.Key != Key.Space && e.SystemKey != Key.Space) || !CanHandleSpaceShortcut())
            {
                return false;
            }

            if (e.IsRepeat)
            {
                return true;
            }

            var command = GetSpaceCommand(window);
            if (command?.CanExecute(null) != true)
            {
                return false;
            }

            command.Execute(null);
            return true;
        }

        private static bool IsF10Shortcut(Window window, KeyEventArgs e)
        {
            return GetF10Command(window) is not null
                && HasNoModifiers(e)
                && (e.Key == Key.F10 || e.SystemKey == Key.F10);
        }

        private static bool HasNoModifiers(KeyEventArgs e)
        {
            return Keyboard.Modifiers == ModifierKeys.None
                && e.KeyboardDevice.Modifiers == ModifierKeys.None;
        }

        private static bool CanHandleSpaceShortcut()
        {
            return Keyboard.FocusedElement is not TextBox
                and not PasswordBox
                and not ComboBox
                and not Slider
                and not MenuItem
                and not ButtonBase;
        }
    }
}
