// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows;

namespace PdfViewerDemo;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Viewer.DocumentTitleChanged += (_, _) => UpdateTitle();
        Viewer.DocumentChanged += (_, _) => UpdateTitle();
    }

    private void UpdateTitle() =>
        Title = string.IsNullOrEmpty(Viewer.DocumentTitle) ? "PDF Viewer" : Viewer.DocumentTitle + " - PDF Viewer";

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!Viewer.Close())
            e.Cancel = true;
    }
}
