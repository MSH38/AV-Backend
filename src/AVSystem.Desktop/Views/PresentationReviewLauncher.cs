using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace AVSystem.Desktop.Views;

internal static class PresentationReviewLauncher
{
    internal static void Open(string copy)
    {
        var start = new ProcessStartInfo();
        switch (Path.GetExtension(copy))
        {
            case ".ppt":
            case ".pptx":
                start.FileName = FindPowerPoint() ??
                    throw new InvalidOperationException("Microsoft PowerPoint is not installed or registered on this workstation.");
                var running = Process.GetProcessesByName("POWERPNT");
                try
                {
                    // PowerPoint may route new documents to its existing instance. Do not risk changing its foreground presentation.
                    if (running.Length != 0)
                        throw new InvalidOperationException("PowerPoint is already running. Close it before starting a separate review.");
                }
                finally
                {
                    foreach (var process in running) process.Dispose();
                }
                start.ArgumentList.Add("/O");
                start.ArgumentList.Add(copy);
                break;
            case ".pdf":
                var viewer = new StringBuilder(32768);
                var length = (uint)viewer.Capacity;
                if (AssocQueryString(0, 2, ".pdf", "open", viewer, ref length) != 0 || !File.Exists(viewer.ToString()))
                    throw new InvalidOperationException("No installed PDF viewer is registered to open PDF files.");
                start.FileName = copy;
                start.Verb = "open";
                start.UseShellExecute = true;
                break;
            default:
                throw new InvalidOperationException("This file format is not supported for review.");
        }
        using var launch = Process.Start(start);
    }

    private static string? FindPowerPoint()
    {
        const string appPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\POWERPNT.EXE";
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var registration = machine.OpenSubKey(appPath);
            if (registration?.GetValue(null) is string path && File.Exists(path.Trim('"')))
                return path.Trim('"');
        }
        return null;
    }

    [DllImport("Shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(uint flags, uint kind, string association, string verb,
        StringBuilder result, ref uint length);
}
