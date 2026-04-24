using System;
using System.Windows;
using System.Windows.Input;

namespace ID660
{
    public partial class VideoExportDialog : Window
    {
        public VideoExportDialog()
        {
            InitializeComponent();
            PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
            Closed += OnClosed;
        }

        public VideoExportDialog(VideoExportDialogViewModel viewModel)
            : this()
        {
            DataContext = viewModel;
            viewModel.RequestClose += OnRequestClose;
        }

        private void OnRequestClose(object? sender, EventArgs e)
        {
            Close();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            if (DataContext is VideoExportDialogViewModel viewModel)
            {
                viewModel.RequestClose -= OnRequestClose;
            }

            PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
            Closed -= OnClosed;
        }

        private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            WindowChromeOptions.TryStartWindowDrag(this, e);
        }
    }
}
