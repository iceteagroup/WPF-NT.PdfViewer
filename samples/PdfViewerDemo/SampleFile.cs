// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;

namespace PdfViewerDemo;

/// <summary>The bundled sample on Android and iOS, where the bundled copy is read-only.</summary>
public static class SampleFile
{
    /// <summary>
    /// Copies a bundled file into the application's data folder (once) and returns its path, so that the demo can save
    /// edits back to the file it opened.
    /// </summary>
    public static string Copy(Func<Stream> open, string fileName = "sample.pdf")
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(folder))
            folder = Path.GetTempPath();
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, fileName);
        if (!File.Exists(path))
        {
            using Stream source = open();
            using FileStream target = File.Create(path);
            source.CopyTo(target);
        }
        return path;
    }

    /// <summary>Opens a file in the window's viewer once the window is loaded.</summary>
    public static void OpenWhenLoaded(MainWindow window, string? path)
    {
        window.Loaded += (_, _) =>
        {
            if (path != null && File.Exists(path))
                window.Viewer.Open(path);
        };
    }
}
