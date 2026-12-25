using System.ComponentModel;
using System.Runtime.InteropServices;
using static Gift.Core.Interop.NativeMethods;

namespace Gift.Core.Capture;

/// <summary>
/// Copies a fixed region of the desktop into <see cref="Frame"/>s using GDI. Coordinates are physical
/// pixels in virtual-screen space, so the process must be per-monitor DPI aware.
/// </summary>
/// <remarks>Create, use and dispose an instance on the same thread.</remarks>
public sealed class ScreenCapturer : IDisposable
{
    private readonly PixelRect _region;
    private readonly int _rasterOperation;
    private readonly Dictionary<IntPtr, (int X, int Y)> _cursorHotspots = new();
    private IntPtr _screenDc;
    private IntPtr _memoryDc;
    private IntPtr _dib;
    private IntPtr _previousBitmap;
    private readonly IntPtr _bits;

    /// <param name="region">The area of the virtual screen to capture.</param>
    /// <param name="useCaptureBlt">
    /// Pass CAPTUREBLT to BitBlt. Only needed on systems where layered windows are missing from captures;
    /// it can make the mouse cursor flicker while recording.
    /// </param>
    public ScreenCapturer(PixelRect region, bool useCaptureBlt = false)
    {
        if (region.IsEmpty)
        {
            throw new ArgumentException("The capture region is empty.", nameof(region));
        }

        _region = region;
        _rasterOperation = SRCCOPY | (useCaptureBlt ? CAPTUREBLT : 0);

        _screenDc = GetDC(IntPtr.Zero);
        if (_screenDc == IntPtr.Zero)
        {
            throw new Win32Exception("GetDC failed.");
        }

        _memoryDc = CreateCompatibleDC(_screenDc);
        var header = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = region.Width,
            biHeight = -region.Height, // top-down rows
            biPlanes = 1,
            biBitCount = 32,
            biCompression = BI_RGB,
        };
        _dib = CreateDIBSection(_screenDc, ref header, DIB_RGB_COLORS, out _bits, IntPtr.Zero, 0);
        if (_dib == IntPtr.Zero || _memoryDc == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            Dispose();
            throw new Win32Exception(error, "Failed to allocate the capture bitmap.");
        }

        _previousBitmap = SelectObject(_memoryDc, _dib);
    }

    public PixelRect Region => _region;

    /// <summary>Captures the region into <paramref name="target"/>.</summary>
    /// <returns>False if the desktop could not be read (for example while a UAC prompt is shown).</returns>
    public bool TryCapture(Frame target, bool drawCursor)
    {
        if (target.Width != _region.Width || target.Height != _region.Height)
        {
            throw new ArgumentException("The frame size does not match the capture region.", nameof(target));
        }

        if (!BitBlt(_memoryDc, 0, 0, _region.Width, _region.Height, _screenDc, _region.X, _region.Y, _rasterOperation))
        {
            return false;
        }

        if (drawCursor)
        {
            DrawCursor();
        }

        GdiFlush();
        unsafe
        {
            new ReadOnlySpan<uint>((void*)_bits, target.Pixels.Length).CopyTo(target.Pixels);
        }

        PixelOps.SetOpaque(target.Pixels);
        return true;
    }

    /// <summary>Captures a single frame of <paramref name="region"/>.</summary>
    public static Frame CaptureOnce(PixelRect region, bool drawCursor = false)
    {
        using var capturer = new ScreenCapturer(region);
        var frame = new Frame(region.Width, region.Height);
        if (!capturer.TryCapture(frame, drawCursor))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to read the screen.");
        }

        return frame;
    }

    private void DrawCursor()
    {
        var info = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref info) || (info.flags & CURSOR_SHOWING) == 0 || info.hCursor == IntPtr.Zero)
        {
            return;
        }

        if (!_cursorHotspots.TryGetValue(info.hCursor, out var hotspot))
        {
            if (GetIconInfo(info.hCursor, out var iconInfo))
            {
                hotspot = (iconInfo.xHotspot, iconInfo.yHotspot);
                // GetIconInfo hands us copies of the cursor bitmaps; free them or GDI handles leak.
                if (iconInfo.hbmMask != IntPtr.Zero)
                {
                    DeleteObject(iconInfo.hbmMask);
                }

                if (iconInfo.hbmColor != IntPtr.Zero)
                {
                    DeleteObject(iconInfo.hbmColor);
                }
            }

            if (_cursorHotspots.Count > 64)
            {
                _cursorHotspots.Clear();
            }

            _cursorHotspots[info.hCursor] = hotspot;
        }

        int x = info.ptScreenPos.X - hotspot.X - _region.X;
        int y = info.ptScreenPos.Y - hotspot.Y - _region.Y;
        if (x >= _region.Width || y >= _region.Height || x < -256 || y < -256)
        {
            return; // The cursor is nowhere near the region.
        }

        DrawIconEx(_memoryDc, x, y, info.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL);
    }

    public void Dispose()
    {
        if (_memoryDc != IntPtr.Zero)
        {
            if (_previousBitmap != IntPtr.Zero)
            {
                SelectObject(_memoryDc, _previousBitmap);
                _previousBitmap = IntPtr.Zero;
            }

            DeleteDC(_memoryDc);
            _memoryDc = IntPtr.Zero;
        }

        if (_dib != IntPtr.Zero)
        {
            DeleteObject(_dib);
            _dib = IntPtr.Zero;
        }

        if (_screenDc != IntPtr.Zero)
        {
            ReleaseDC(IntPtr.Zero, _screenDc);
            _screenDc = IntPtr.Zero;
        }
    }
}
