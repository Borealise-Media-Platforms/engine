// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-25.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Borealise.Engine.Graphics;

namespace Borealise.Engine.Build.ArtImport;

/// <summary>A file of a drawing program or a map editor that cannot be imported; the message is for whoever drew it.</summary>
public sealed class ArtImportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A named range of frames.</summary>
/// <param name="Direction">0 forward, 1 backward, 2 there and back, 3 there and back from the end.</param>
/// <param name="Repeat">How often it plays; 0: for ever.</param>
public sealed record AsepriteTag(string Name, int From, int To, int Direction, int Repeat);

/// <summary>An <c>.aseprite</c> file, read as its specification says: every frame as one picture of its visible layers.</summary>
public sealed class AsepriteFile
{
    private const int MaxSide = 4096, MaxFrames = 4096;
    private const long MaxPixels = 256L * 1024 * 1024;

    private readonly byte[] _data;
    private readonly List<Layer> _layers = [];
    private readonly List<AsepriteTag> _tags = [];
    private readonly List<Dictionary<int, Cel>> _cels = [];
    private readonly HashSet<string> _notes = [];
    private readonly uint[] _palette = new uint[256];
    private int _depth;
    private byte _transparent;

    private sealed record Layer(string Name, bool Visible, int Kind, int Blend, byte Opacity);

    private sealed record Cel(int X, int Y, byte Opacity, int Z, int Width, int Height, byte[] Pixels);

    private AsepriteFile(byte[] data) => _data = data;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The frames in order, each the size of the whole canvas.</summary>
    public IReadOnlyList<Image> Frames { get; private set; } = [];

    /// <summary>How long each frame shows, in milliseconds.</summary>
    public IReadOnlyList<int> Durations { get; private set; } = [];

    public IReadOnlyList<AsepriteTag> Tags => _tags;

    /// <summary>What of the file could not be kept.</summary>
    public IReadOnlyCollection<string> Notes => _notes;

    /// <exception cref="ArtImportException">Not an Aseprite file, or a damaged one.</exception>
    public static AsepriteFile Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            var file = new AsepriteFile(data);
            file.Read();
            return file;
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException or OverflowException)
        {
            throw new ArtImportException("The file is damaged or cut short.", ex);
        }
    }

    private int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at, 2));

    private int I16(int at) => BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(at, 2));

    private int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(at, 4));

    private string Text(int at) => Encoding.UTF8.GetString(_data.AsSpan(at + 2, U16(at)));

    private void Read()
    {
        if (_data.Length < 128 || U16(4) != 0xA5E0)
        {
            throw new ArtImportException("This is not an Aseprite file.");
        }

        var frames = U16(6);
        (Width, Height, _depth, _transparent) = (U16(8), U16(10), U16(12), _data[28]);
        if (Width is < 1 or > MaxSide || Height is < 1 or > MaxSide || frames is < 1 or > MaxFrames || (long)Width * Height * frames > MaxPixels)
        {
            throw new ArtImportException($"{frames} frames of {Width} x {Height} are too many to import.");
        }

        if (_depth is not (8 or 16 or 32))
        {
            throw new ArtImportException($"Pictures with {_depth} bits a pixel are not known here.");
        }

        var opacityCounts = (I32(14) & 1) != 0;
        var durations = new int[frames];
        var at = 128;
        for (var frame = 0; frame < frames; frame++)
        {
            var end = checked(at + I32(at));
            if (U16(at + 4) != 0xF1FA || end <= at || end > _data.Length)
            {
                throw new InvalidDataException();
            }

            durations[frame] = Math.Max(1, U16(at + 8));
            var chunks = I32(at + 12) is > 0 and var many ? many : U16(at + 6);
            _cels.Add([]);
            at += 16;
            for (var i = 0; i < chunks && at < end; i++)
            {
                var size = I32(at);
                if (size < 6 || at + size > end)
                {
                    throw new InvalidDataException();
                }

                Chunk(U16(at + 4), at + 6, at + size, frame, opacityCounts);
                at += size;
            }

            at = end;
        }

        Durations = durations;
        Frames = [.. Enumerable.Range(0, frames).Select(Draw)];
    }

    private void Chunk(int type, int at, int end, int frame, bool opacityCounts)
    {
        switch (type)
        {
            case 0x2004: // layer; hidden groups hide what is in them
                var (flags, kind, level) = (U16(at), U16(at + 2), U16(at + 4));
                while (_groups.Count > level)
                {
                    _groups.RemoveAt(_groups.Count - 1);
                }

                var visible = (flags & 1) != 0 && _groups.TrueForAll(g => g);
                _layers.Add(new Layer(Text(at + 16), visible && (flags & 64) == 0, kind, U16(at + 10), opacityCounts ? _data[at + 12] : (byte)255)); // 64: a reference picture
                if (kind == 1)
                {
                    _groups.Add(visible);
                }

                break;
            case 0x2005:
                ReadCel(at, end, frame);
                break;
            case 0x2018:
                var next = at + 10;
                for (var i = U16(at); i > 0; i--)
                {
                    _tags.Add(new AsepriteTag(Text(next + 17), U16(next), U16(next + 2), _data[next + 4], U16(next + 5)));
                    next += 19 + U16(next + 17);
                }

                break;
            case 0x2019:
                var entry = at + 20;
                for (int i = I32(at + 4), last = I32(at + 8); i <= last && i is >= 0 and < 256; i++)
                {
                    _palette[i] = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(entry + 2, 4));
                    entry += 6 + ((U16(entry) & 1) != 0 ? 2 + U16(entry + 6) : 0);
                }

                _hasPalette = true;
                break;
            case 0x0004 or 0x0011 when !_hasPalette: // the palette of old files
                var (color, packet) = (0, at + 2);
                for (var i = U16(at); i > 0; i--)
                {
                    color += _data[packet];
                    var count = _data[packet + 1] == 0 ? 256 : _data[packet + 1];
                    packet += 2;
                    for (var c = 0; c < count; c++, packet += 3, color++)
                    {
                        var scale = type == 0x0011 ? 255 / 63f : 1f;
                        _palette[color & 255] = (uint)(byte)(_data[packet] * scale) | ((uint)(byte)(_data[packet + 1] * scale) << 8) | ((uint)(byte)(_data[packet + 2] * scale) << 16) | 0xFF000000u;
                    }
                }

                break;
        }
    }

    private readonly List<bool> _groups = [];
    private bool _hasPalette;

    private void ReadCel(int at, int end, int frame)
    {
        var layer = U16(at);
        var (x, y, opacity, kind, z) = (I16(at + 2), I16(at + 4), _data[at + 6], U16(at + 7), I16(at + 9));
        var body = at + 16;
        if (kind == 1)
        {
            if (U16(body) < frame && _cels[U16(body)].TryGetValue(layer, out var linked))
            {
                _cels[frame][layer] = linked with { X = x, Y = y, Opacity = opacity, Z = z };
            }

            return;
        }

        if (kind is not (0 or 2))
        {
            _notes.Add("Tilemap layers are left out: turn them into normal layers first (Layer > Convert To).");
            return;
        }

        var (width, height) = (U16(body), U16(body + 2));
        if (width > MaxSide || height > MaxSide)
        {
            throw new InvalidDataException();
        }

        var pixels = new byte[width * height * (_depth / 8)];
        if (kind == 0)
        {
            _data.AsSpan(body + 4, pixels.Length).CopyTo(pixels);
        }
        else
        {
            using var packed = new ZLibStream(new MemoryStream(_data, body + 4, end - body - 4), CompressionMode.Decompress);
            packed.ReadExactly(pixels);
        }

        _cels[frame][layer] = new Cel(x, y, opacity, z, width, height, pixels);
    }

    private Image Draw(int frame)
    {
        var image = new byte[Width * Height * 4];
        foreach (var (index, cel) in _cels[frame].Where(c => c.Key < _layers.Count && _layers[c.Key].Visible).OrderBy(c => c.Key + c.Value.Z).ThenBy(c => c.Value.Z))
        {
            var layer = _layers[index];
            if (layer.Blend != 0)
            {
                _notes.Add($"The layer \"{layer.Name}\" is drawn as a normal one: its blend mode is not known here. Merge it down in Aseprite to keep the look.");
            }

            var opacity = cel.Opacity * layer.Opacity / 255;
            for (var y = Math.Max(0, -cel.Y); y < cel.Height && y + cel.Y < Height; y++)
            {
                for (var x = Math.Max(0, -cel.X); x < cel.Width && x + cel.X < Width; x++)
                {
                    Blend(image.AsSpan((((y + cel.Y) * Width) + x + cel.X) * 4, 4), Color(cel.Pixels, (y * cel.Width) + x), opacity);
                }
            }
        }

        return new Image(Width, Height, image);
    }

    private (byte R, byte G, byte B, byte A) Color(byte[] pixels, int at)
    {
        switch (_depth)
        {
            case 32:
                return (pixels[at * 4], pixels[(at * 4) + 1], pixels[(at * 4) + 2], pixels[(at * 4) + 3]);
            case 16:
                return (pixels[at * 2], pixels[at * 2], pixels[at * 2], pixels[(at * 2) + 1]);
            default:
                var color = pixels[at] == _transparent ? 0u : _palette[pixels[at]];
                return ((byte)color, (byte)(color >> 8), (byte)(color >> 16), (byte)(color >> 24));
        }
    }

    private static void Blend(Span<byte> under, (byte R, byte G, byte B, byte A) over, int opacity)
    {
        var alpha = over.A * opacity / 255;
        if (alpha == 0)
        {
            return;
        }

        var rest = under[3] * (255 - alpha) / 255;
        var all = alpha + rest;
        under[0] = (byte)(((over.R * alpha) + (under[0] * rest)) / all);
        under[1] = (byte)(((over.G * alpha) + (under[1] * rest)) / all);
        under[2] = (byte)(((over.B * alpha) + (under[2] * rest)) / all);
        under[3] = (byte)all;
    }
}
