using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace InkLayer
{
    internal sealed class LayeredSurface : IDisposable
    {
        private IntPtr memDc = IntPtr.Zero;
        private IntPtr dib = IntPtr.Zero;
        private IntPtr oldObject = IntPtr.Zero;
        private IntPtr bits = IntPtr.Zero;
        private int width;
        private int height;

        public IntPtr Hdc { get { return memDc; } }
        public int Width { get { return width; } }
        public int Height { get { return height; } }

        public void EnsureSize(int w, int h)
        {
            if (w == width && h == height) return;
            Release();
            width = Math.Max(1, w);
            height = Math.Max(1, h);

            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            memDc = Native.CreateCompatibleDC(screenDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);

            Native.BITMAPINFO bmi = new Native.BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = width;
            bmi.bmiHeader.biHeight = -height;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            bmi.bmiHeader.biSizeImage = 0;

            IntPtr screenDc2 = Native.GetDC(IntPtr.Zero);
            dib = Native.CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            Native.ReleaseDC(IntPtr.Zero, screenDc2);
            if (dib != IntPtr.Zero)
                oldObject = Native.SelectObject(memDc, dib);
        }

        public void CopyFrom(Bitmap bitmap)
        {
            if (dib == IntPtr.Zero) return;
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = Math.Min(bitmap.Width * 4, width * 4);
                int rows = Math.Min(bitmap.Height, height);
                if (bitmap.Width == width && data.Stride == width * 4)
                {
                    CopyMemory(bits, data.Scan0, (uint)(rowBytes * rows));
                    return;
                }
                IntPtr src = data.Scan0;
                for (int y = 0; y < rows; y++)
                {
                    IntPtr dst = new IntPtr(bits.ToInt64() + (long)y * width * 4);
                    CopyMemory(dst, new IntPtr(src.ToInt64() + (long)y * data.Stride), (uint)rowBytes);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        public void Present(IntPtr hwnd, int x, int y)
        {
            if (memDc == IntPtr.Zero || hwnd == IntPtr.Zero) return;
            Native.POINT dst = new Native.POINT(x, y);
            Native.SIZE size = new Native.SIZE(width, height);
            Native.POINT src = new Native.POINT(0, 0);
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
            blend.BlendOp = Native.AC_SRC_OVER;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = Native.AC_SRC_ALPHA;
            Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory", SetLastError = false)]
        private static extern void CopyMemory(IntPtr dest, IntPtr src, uint count);

        private void Release()
        {
            if (memDc != IntPtr.Zero)
            {
                if (oldObject != IntPtr.Zero) Native.SelectObject(memDc, oldObject);
                Native.DeleteDC(memDc);
                memDc = IntPtr.Zero;
            }
            if (dib != IntPtr.Zero) { Native.DeleteObject(dib); dib = IntPtr.Zero; }
            oldObject = IntPtr.Zero;
            bits = IntPtr.Zero;
            width = 0;
            height = 0;
        }

        public void Dispose()
        {
            Release();
        }
    }
}
