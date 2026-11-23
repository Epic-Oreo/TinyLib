using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace TinyLib.Internal
{
  /// <summary>
  /// Minimal PNG decoder. The game's UnityEngine.ImageConversionModule is stripped (no LoadImage),
  /// so we decode PNGs ourselves. Supports non-interlaced PNGs of every colour type at bit depth 8,
  /// plus palette/greyscale at 1/2/4 bits — which covers anything a pixel-art editor exports.
  /// Output is bottom-up (Unity texture order).
  /// </summary>
  internal static class PngDecoder
  {
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    public static Color32[] Decode(byte[] data, out int width, out int height)
    {
      for (int i = 0; i < Signature.Length; i++)
        if (data.Length < 8 || data[i] != Signature[i])
          throw new InvalidDataException("Not a PNG file.");

      width = height = 0;
      int bitDepth = 0, colorType = 0, interlace = 0;
      byte[] palette = null, paletteAlpha = null;
      int[] transparentKey = null;
      var idat = new MemoryStream();

      int pos = 8;
      while (pos + 8 <= data.Length)
      {
        int length = ReadInt(data, pos);
        string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
        int body = pos + 8;

        switch (type)
        {
          case "IHDR":
            width = ReadInt(data, body);
            height = ReadInt(data, body + 4);
            bitDepth = data[body + 8];
            colorType = data[body + 9];
            interlace = data[body + 12];
            break;
          case "PLTE":
            palette = new byte[length];
            Buffer.BlockCopy(data, body, palette, 0, length);
            break;
          case "tRNS":
            if (colorType == 3)
            {
              paletteAlpha = new byte[length];
              Buffer.BlockCopy(data, body, paletteAlpha, 0, length);
            }
            else if (colorType == 0)
              transparentKey = new[] { ReadShort(data, body) };
            else if (colorType == 2)
              transparentKey = new[] { ReadShort(data, body), ReadShort(data, body + 2), ReadShort(data, body + 4) };
            break;
          case "IDAT":
            idat.Write(data, body, length);
            break;
        }

        if (type == "IEND") break;
        pos = body + length + 4; // skip CRC
      }

      if (interlace != 0) throw new NotSupportedException("Interlaced PNGs are not supported; re-export without interlacing.");
      if (bitDepth == 16) throw new NotSupportedException("16-bit PNGs are not supported; export as 8-bit.");

      int channels;
      switch (colorType)
      {
        case 0: channels = 1; break; // grey
        case 2: channels = 3; break; // RGB
        case 3: channels = 1; break; // palette
        case 4: channels = 2; break; // grey + alpha
        case 6: channels = 4; break; // RGBA
        default: throw new NotSupportedException("Unknown PNG colour type " + colorType);
      }

      int bitsPerPixel = channels * bitDepth;
      int stride = (width * bitsPerPixel + 7) / 8;
      int bpp = Math.Max(1, bitsPerPixel / 8); // filter byte distance

      byte[] raw = Inflate(idat.ToArray(), (stride + 1) * height);
      var pixels = new byte[stride * height];
      var prev = new byte[stride];
      var cur = new byte[stride];

      for (int y = 0; y < height; y++)
      {
        int rowStart = y * (stride + 1);
        byte filter = raw[rowStart];
        Buffer.BlockCopy(raw, rowStart + 1, cur, 0, stride);
        Unfilter(filter, cur, prev, bpp);
        Buffer.BlockCopy(cur, 0, pixels, y * stride, stride);
        var t = prev; prev = cur; cur = t;
      }

      var result = new Color32[width * height];
      int maxSample = (1 << bitDepth) - 1;
      for (int y = 0; y < height; y++)
      {
        int dstRow = (height - 1 - y) * width; // flip: PNG is top-down, Unity is bottom-up
        int srcRow = y * stride;
        for (int x = 0; x < width; x++)
        {
          Color32 c;
          switch (colorType)
          {
            case 0:
            {
              int v = Sample(pixels, srcRow, x, bitDepth);
              byte g = (byte)(v * 255 / maxSample);
              byte a = (byte)(transparentKey != null && transparentKey[0] == v ? 0 : 255);
              c = new Color32(g, g, g, a);
              break;
            }
            case 3:
            {
              int idx = Sample(pixels, srcRow, x, bitDepth);
              if (palette == null || idx * 3 + 2 >= palette.Length) { c = new Color32(0, 0, 0, 0); break; }
              byte a = (byte)(paletteAlpha != null && idx < paletteAlpha.Length ? paletteAlpha[idx] : 255);
              c = new Color32(palette[idx * 3], palette[idx * 3 + 1], palette[idx * 3 + 2], a);
              break;
            }
            case 2:
            {
              int i = srcRow + x * 3;
              byte r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
              bool clear = transparentKey != null && transparentKey[0] == r && transparentKey[1] == g && transparentKey[2] == b;
              c = new Color32(r, g, b, (byte)(clear ? 0 : 255));
              break;
            }
            case 4:
            {
              int i = srcRow + x * 2;
              c = new Color32(pixels[i], pixels[i], pixels[i], pixels[i + 1]);
              break;
            }
            default:
            {
              int i = srcRow + x * 4;
              c = new Color32(pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
              break;
            }
          }
          result[dstRow + x] = c;
        }
      }

      return result;
    }

    private static int Sample(byte[] pixels, int rowStart, int x, int bitDepth)
    {
      if (bitDepth == 8) return pixels[rowStart + x];
      int bitIndex = x * bitDepth;
      int b = pixels[rowStart + bitIndex / 8];
      int shift = 8 - bitDepth - (bitIndex % 8);
      return (b >> shift) & ((1 << bitDepth) - 1);
    }

    private static void Unfilter(byte filter, byte[] cur, byte[] prev, int bpp)
    {
      for (int i = 0; i < cur.Length; i++)
      {
        int a = i >= bpp ? cur[i - bpp] : 0;
        int b = prev[i];
        int c = i >= bpp ? prev[i - bpp] : 0;
        switch (filter)
        {
          case 0: break;
          case 1: cur[i] = (byte)(cur[i] + a); break;
          case 2: cur[i] = (byte)(cur[i] + b); break;
          case 3: cur[i] = (byte)(cur[i] + ((a + b) >> 1)); break;
          case 4: cur[i] = (byte)(cur[i] + Paeth(a, b, c)); break;
          default: throw new InvalidDataException("Bad PNG filter type " + filter);
        }
      }
    }

    private static int Paeth(int a, int b, int c)
    {
      int p = a + b - c;
      int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
      if (pa <= pb && pa <= pc) return a;
      return pb <= pc ? b : c;
    }

    private static byte[] Inflate(byte[] zlib, int expectedLength)
    {
      // Skip the 2-byte zlib header; DeflateStream wants raw deflate data.
      using (var input = new MemoryStream(zlib, 2, zlib.Length - 2))
      using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
      {
        var output = new byte[expectedLength];
        int read = 0;
        while (read < expectedLength)
        {
          int n = deflate.Read(output, read, expectedLength - read);
          if (n <= 0) break;
          read += n;
        }
        if (read < expectedLength) throw new InvalidDataException("PNG image data is truncated.");
        return output;
      }
    }

    private static int ReadInt(byte[] d, int i) => (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];
    private static int ReadShort(byte[] d, int i) => (d[i] << 8) | d[i + 1];
  }
}
