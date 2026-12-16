using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Lightweight Win32 interop for extracting crisp Windows executable/ICO icons into Avalonia bitmaps
/// and safely moving deleted leftover files/folders to the Windows Recycle Bin.
/// Zero external package dependencies.
/// </summary>
internal static class NativeWin32Helpers
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;
    private const uint DIB_RGB_COLORS = 0;
    private const int BI_RGB = 0;

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType;
        public int bmWidth;
        public int bmHeight;
        public int bmWidthBytes;
        public ushort bmPlanes;
        public ushort bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, IntPtr[]? phiconLarge, IntPtr[]? phiconSmall, uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetObjectW(IntPtr hObject, int nCount, out BITMAP lpObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, [Out] byte[] lpvBits, ref BITMAPINFOHEADER lpbmi, uint uUsage);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCT lpFileOp);

    /// <summary>
    /// Moves a file or directory safely to the Windows Recycle Bin.
    /// Returns true if succeeded (or item no longer exists); returns false if access denied or failed.
    /// </summary>
    public static bool TryMoveToRecycleBin(string fullPath, out int win32Error)
    {
        win32Error = 0;
        if (!OperatingSystem.IsWindows())
            return false;

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            return true;

        var op = new SHFILEOPSTRUCT
        {
            hwnd = IntPtr.Zero,
            wFunc = FO_DELETE,
            pFrom = fullPath + "\0\0",
            pTo = null,
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
        };

        win32Error = SHFileOperationW(ref op);
        return win32Error == 0 && !op.fAnyOperationsAborted && !File.Exists(fullPath) && !Directory.Exists(fullPath);
    }

    /// <summary>
    /// Extracts a crisp BGRA icon bitmap from a Windows DisplayIcon spec (e.g. "C:\App\app.exe,0" or "C:\App\icon.ico").
    /// Must only be called when Avalonia's platform render interface is initialized.
    /// </summary>
    public static IImage? TryExtractIconImage(string? rawIconSpec)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(rawIconSpec))
            return null;

        var (filePath, iconIndex) = ParseIconSpec(rawIconSpec);
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        IntPtr hIcon = IntPtr.Zero;
        try
        {
            var large = new IntPtr[1];
            var extracted = ExtractIconExW(filePath, iconIndex, large, null, 1);
            if (extracted > 0 && large[0] != IntPtr.Zero)
            {
                hIcon = large[0];
            }
            else
            {
                SHGetFileInfoW(filePath, 0, out var shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
                hIcon = shfi.hIcon;
            }

            if (hIcon == IntPtr.Zero)
                return null;

            return ConvertHIconToWriteableBitmap(hIcon);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hIcon != IntPtr.Zero)
                DestroyIcon(hIcon);
        }
    }

    private static (string FilePath, int Index) ParseIconSpec(string raw)
    {
        var trimmed = raw.Trim();
        var index = 0;

        // Handle quoted path: "C:\Path\app.exe",0 or "C:\Path\app.exe"
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
            {
                var path = Environment.ExpandEnvironmentVariables(trimmed[1..endQuote]);
                var rest = trimmed[(endQuote + 1)..].Trim().TrimStart(',').Trim();
                int.TryParse(rest, out index);
                return (path, index);
            }
        }

        // Unquoted path possibly ending with ",<index>"
        var comma = trimmed.LastIndexOf(',');
        if (comma > 2 && int.TryParse(trimmed[(comma + 1)..].Trim(), out var parsedIdx))
        {
            var candidate = Environment.ExpandEnvironmentVariables(trimmed[..comma].Trim().Trim('"'));
            if (File.Exists(candidate))
                return (candidate, parsedIdx);
        }

        return (Environment.ExpandEnvironmentVariables(trimmed.Trim('"')), 0);
    }

    private static WriteableBitmap? ConvertHIconToWriteableBitmap(IntPtr hIcon)
    {
        if (!GetIconInfo(hIcon, out var info))
            return null;

        IntPtr hdc = IntPtr.Zero;
        try
        {
            if (info.hbmColor == IntPtr.Zero)
                return null;

            if (GetObjectW(info.hbmColor, Marshal.SizeOf<BITMAP>(), out var bmp) == 0)
                return null;

            var w = bmp.bmWidth;
            var h = bmp.bmHeight;
            if (w <= 0 || h <= 0 || w > 256 || h > 256)
                return null;

            hdc = GetDC(IntPtr.Zero);
            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h, // top-down DIB
                biPlanes = 1,
                biBitCount = 32,
                biCompression = BI_RGB
            };

            var pixels = new byte[w * h * 4];
            if (GetDIBits(hdc, info.hbmColor, 0, (uint)h, pixels, ref bmi, DIB_RGB_COLORS) == 0)
                return null;

            // Check if icon actually uses 32-bit alpha channel; if all alpha==0, apply AND mask so legacy icons remain visible!
            var hasAlpha = false;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0)
                {
                    hasAlpha = true;
                    break;
                }
            }

            if (!hasAlpha && info.hbmMask != IntPtr.Zero)
            {
                var maskPixels = new byte[w * h * 4];
                var maskBmi = bmi;
                if (GetDIBits(hdc, info.hbmMask, 0, (uint)h, maskPixels, ref maskBmi, DIB_RGB_COLORS) != 0)
                {
                    for (int i = 0; i < pixels.Length; i += 4)
                    {
                        // White mask pixel (R > 127) means transparent; black mask pixel means opaque
                        pixels[i + 3] = maskPixels[i] > 127 ? (byte)0 : (byte)255;
                    }
                }
                else
                {
                    for (int i = 3; i < pixels.Length; i += 4)
                        pixels[i] = 255;
                }
            }

            var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using (var fb = wb.Lock())
            {
                Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
            }
            return wb;
        }
        finally
        {
            if (hdc != IntPtr.Zero)
                ReleaseDC(IntPtr.Zero, hdc);
            if (info.hbmColor != IntPtr.Zero)
                DeleteObject(info.hbmColor);
            if (info.hbmMask != IntPtr.Zero)
                DeleteObject(info.hbmMask);
        }
    }
}
