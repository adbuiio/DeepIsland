using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace DeepIsland
{
    internal static class AppIconLoader
    {
        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint DIB_RGB_COLORS = 0;

        public static async Task<ImageSource?> LoadAsync(string executablePath)
        {
            IntPtr icon = GetIconHandle(executablePath);
            if (icon == IntPtr.Zero)
            {
                return null;
            }

            byte[]? pixels;
            int width;
            int height;
            try
            {
                pixels = ReadIconPixels(icon, out width, out height);
            }
            finally
            {
                DestroyIcon(icon);
            }

            if (pixels is null)
            {
                return null;
            }

            IBuffer buffer = CryptographicBuffer.CreateFromByteArray(pixels);
            SoftwareBitmap bitmap = SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmap);
            return source;
        }

        private static IntPtr GetIconHandle(string executablePath)
        {
            var info = new SHFILEINFO();
            IntPtr result = SHGetFileInfo(executablePath, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
            return result == IntPtr.Zero ? IntPtr.Zero : info.hIcon;
        }

        private static byte[]? ReadIconPixels(IntPtr icon, out int width, out int height)
        {
            width = 0;
            height = 0;

            if (!GetIconInfo(icon, out ICONINFO iconInfo))
            {
                return null;
            }

            try
            {
                if (iconInfo.hbmColor == IntPtr.Zero)
                {
                    return null;
                }

                if (GetObject(iconInfo.hbmColor, Marshal.SizeOf<BITMAP>(), out BITMAP bitmap) == 0)
                {
                    return null;
                }

                width = bitmap.bmWidth;
                height = Math.Abs(bitmap.bmHeight);
                if (width <= 0 || height <= 0 || width > 512 || height > 512)
                {
                    width = 0;
                    height = 0;
                    return null;
                }

                var pixels = new byte[width * height * 4];
                IntPtr dc = GetDC(IntPtr.Zero);
                if (dc == IntPtr.Zero)
                {
                    width = 0;
                    height = 0;
                    return null;
                }

                try
                {
                    var header = CreateHeader(width, height, 32);
                    if (GetDIBits(dc, iconInfo.hbmColor, 0, (uint)height, pixels, ref header, DIB_RGB_COLORS) == 0)
                    {
                        width = 0;
                        height = 0;
                        return null;
                    }

                    if (!HasAlpha(pixels))
                    {
                        ApplyMask(dc, pixels, iconInfo.hbmMask, width, height);
                    }

                    Premultiply(pixels);
                    return pixels;
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, dc);
                }
            }
            finally
            {
                if (iconInfo.hbmColor != IntPtr.Zero)
                {
                    DeleteObject(iconInfo.hbmColor);
                }

                if (iconInfo.hbmMask != IntPtr.Zero)
                {
                    DeleteObject(iconInfo.hbmMask);
                }
            }
        }

        private static BITMAPINFO CreateHeader(int width, int height, short bitCount)
        {
            var header = new BITMAPINFO
            {
                bmiHeader = new BITMAPINFOHEADER
                {
                    biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = width,
                    biHeight = -height,
                    biPlanes = 1,
                    biBitCount = bitCount,
                    biCompression = 0,
                },
            };
            return header;
        }

        private static bool HasAlpha(byte[] pixels)
        {
            for (int i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ApplyMask(IntPtr dc, byte[] pixels, IntPtr maskBitmap, int width, int height)
        {
            if (maskBitmap == IntPtr.Zero)
            {
                SetOpaque(pixels);
                return;
            }

            int stride = ((width + 31) / 32) * 4;
            var mask = new byte[stride * height];
            var header = CreateHeader(width, height, 1);
            if (GetDIBits(dc, maskBitmap, 0, (uint)height, mask, ref header, DIB_RGB_COLORS) == 0)
            {
                SetOpaque(pixels);
                return;
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int transparent = (mask[y * stride + (x / 8)] >> (7 - (x % 8))) & 1;
                    pixels[((y * width) + x) * 4 + 3] = (byte)(transparent == 1 ? 0 : 255);
                }
            }
        }

        private static void SetOpaque(byte[] pixels)
        {
            for (int i = 3; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
            }
        }

        private static void Premultiply(byte[] pixels)
        {
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                if (alpha == 255)
                {
                    continue;
                }

                pixels[i] = (byte)((pixels[i] * alpha + 127) / 255);
                pixels[i + 1] = (byte)((pixels[i + 1] * alpha + 127) / 255);
                pixels[i + 2] = (byte)((pixels[i + 2] * alpha + 127) / 255);
            }
        }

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
            [MarshalAs(UnmanagedType.Bool)]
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
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColor0;
            public uint bmiColor1;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
        private static extern int GetObject(IntPtr hObject, int c, out BITMAP pv);

        [DllImport("gdi32.dll")]
        private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, byte[] lpvBits, ref BITMAPINFO lpbmi, uint usage);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
    }
}
