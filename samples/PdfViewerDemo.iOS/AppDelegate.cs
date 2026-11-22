// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;
using Foundation;
using UIKit;
using WpfNt.Platform.iOS;

namespace PdfViewerDemo;

/// <summary>The iOS entry point: an application delegate hosting the demo's window, which opens the bundled sample.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : WpfNtAppDelegate
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    // WPF's UI thread.
    protected override void OnStartWpf()
    {
        // The app bundle is read-only: a copy in the app's data folder is opened, so that edits can be saved.
        string? bundled = NSBundle.MainBundle.PathForResource("sample", "pdf");
        string? path = bundled == null ? null : SampleFile.Copy(() => File.OpenRead(bundled));
        var app = new App();
        var window = new MainWindow();
        window.Viewer.ShowSidebar = false; // phones: the sidebar button shows it
        SampleFile.OpenWhenLoaded(window, path);
        app.Run(window);
    }
}
