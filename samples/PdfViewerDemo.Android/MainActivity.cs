// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Android.App;
using Android.Content.PM;
using WpfNt.Platform.Android;

namespace PdfViewerDemo;

/// <summary>The Android entry point: an activity hosting the demo's window, which opens the bundled sample.</summary>
[Activity(Label = "PDF Viewer", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard)]
public sealed class MainActivity : WpfNtActivity
{
    // WPF's UI thread.
    protected override void OnStartWpf()
    {
        // No entry assembly on Android: relative pack URIs resolve against the application's assembly.
        System.Windows.Application.ResourceAssembly = typeof(App).Assembly;
        // The bundled sample is an asset (read-only): a copy in the app's files is opened, so that edits can be saved.
        string path = SampleFile.Copy(() => Assets!.Open("sample.pdf"));
        var app = new App();
        var window = new MainWindow();
        window.Viewer.ShowSidebar = false; // phones: the sidebar button shows it
        SampleFile.OpenWhenLoaded(window, path);
        app.Run(window);
    }
}
