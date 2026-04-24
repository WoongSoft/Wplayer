using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ID660
{
    public partial class VideoExportSettingsView : UserControl
    {
        private Slider? activeQualitySlider;
        private bool isQualitySliderDragging;

        public VideoExportSettingsView()
        {
            InitializeComponent();
        }

        private void OnQualitySliderPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Slider slider || !slider.IsEnabled)
            {
                return;
            }

            activeQualitySlider = slider;
            isQualitySliderDragging = true;
            slider.Focus();
            slider.CaptureMouse();
            UpdateQualitySliderValue(slider, e.GetPosition(slider));
            e.Handled = true;
        }

        private void OnQualitySliderPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!isQualitySliderDragging || sender is not Slider slider)
            {
                return;
            }

            UpdateQualitySliderValue(slider, e.GetPosition(slider));
        }

        private void OnQualitySliderPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!isQualitySliderDragging || sender is not Slider slider)
            {
                return;
            }

            CompleteQualitySliderInteraction(slider, e.GetPosition(slider));
            e.Handled = true;
        }

        private void OnQualitySliderLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!isQualitySliderDragging || sender is not Slider slider)
            {
                return;
            }

            CompleteQualitySliderInteraction(slider, Mouse.GetPosition(slider));
        }

        private void CompleteQualitySliderInteraction(Slider slider, Point point)
        {
            UpdateQualitySliderValue(slider, point);

            if (slider.IsMouseCaptured)
            {
                slider.ReleaseMouseCapture();
            }

            isQualitySliderDragging = false;
            activeQualitySlider = null;
        }

        private void UpdateQualitySliderValue(Slider slider, Point point)
        {
            var minimum = slider.Minimum;
            var maximum = slider.Maximum;
            if (maximum <= minimum || slider.ActualWidth <= 0)
            {
                return;
            }

            var ratio = Math.Max(0d, Math.Min(1d, point.X / slider.ActualWidth));
            slider.Value = minimum + ((maximum - minimum) * ratio);
        }
    }
}
