using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Any360Launcher.Core;

/// <summary>
/// The system's "open file" dialog, from the .NET side (it works the same
/// under the Photino dev host and the Tauri editions, which have no dialog
/// API of their own here). Windows: comdlg32 GetOpenFileNameW on an STA
/// thread. Linux: zenity, else kdialog. macOS: osascript.
/// </summary>
public static partial class FilePicker
{
    /// <summary>The chosen path, or null when cancelled or no dialog is available.</summary>
    public static Task<string?> PickFileAsync(string title, string filterName, string pattern) =>
        OperatingSystem.IsWindows() ? WindowsPick(title, filterName, pattern)
        : OperatingSystem.IsMacOS() ? Task.Run(() => Run("osascript", ["-e", $"POSIX path of (choose file with prompt \"{title.Replace("\"", "'")}\")"]))
        : Task.Run(() => Run("zenity", ["--file-selection", $"--title={title}", $"--file-filter={filterName} | {pattern}"])
                         ?? Run("kdialog", ["--getopenfilename", ".", pattern]));

    /// <summary>The Windows filter string: "Name\0pattern\0All files\0*.*\0\0".</summary>
    public static string WindowsFilter(string filterName, string pattern) =>
        $"{filterName} ({pattern})\0{pattern}\0{CoreText.T["allFiles"]} (*.*)\0*.*\0\0";

    private static string? Run(string program, string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, UseShellExecute = false };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return process.ExitCode == 0 && output.Length > 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null; // the program is not installed
        }
    }

    private static Task<string?> WindowsPick(string title, string filterName, string pattern)
    {
        var result = new TaskCompletionSource<string?>();
        var thread = new Thread(() =>
        {
            try
            {
                result.SetResult(WindowsDialog(title, WindowsFilter(filterName, pattern)));
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return result.Task;
    }

    private const int MaxPath = 32768;
    private const int OfnFileMustExist = 0x00001000;
    private const int OfnPathMustExist = 0x00000800;
    private const int OfnNoChangeDir = 0x00000008;
    private const int OfnExplorer = 0x00080000;

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct OpenFileName
    {
        public int lStructSize;
        public nint hwndOwner;
        public nint hInstance;
        public char* lpstrFilter;
        public char* lpstrCustomFilter;
        public int nMaxCustFilter;
        public int nFilterIndex;
        public char* lpstrFile;
        public int nMaxFile;
        public char* lpstrFileTitle;
        public int nMaxFileTitle;
        public char* lpstrInitialDir;
        public char* lpstrTitle;
        public int Flags;
        public short nFileOffset;
        public short nFileExtension;
        public char* lpstrDefExt;
        public nint lCustData;
        public nint lpfnHook;
        public char* lpTemplateName;
        public nint pvReserved;
        public int dwReserved;
        public int FlagsEx;
    }

    [LibraryImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool GetOpenFileName(OpenFileName* ofn);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    private static unsafe string? WindowsDialog(string title, string filter)
    {
        var file = new char[MaxPath];
        fixed (char* filePtr = file)
        fixed (char* filterPtr = filter)
        fixed (char* titlePtr = title + "\0")
        {
            var ofn = new OpenFileName
            {
                lStructSize = sizeof(OpenFileName),
                hwndOwner = GetForegroundWindow(),
                lpstrFilter = filterPtr,
                nFilterIndex = 1,
                lpstrFile = filePtr,
                nMaxFile = MaxPath,
                lpstrTitle = titlePtr,
                Flags = OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir | OfnExplorer,
            };
            return GetOpenFileName(&ofn) ? new string(filePtr) : null;
        }
    }
}
