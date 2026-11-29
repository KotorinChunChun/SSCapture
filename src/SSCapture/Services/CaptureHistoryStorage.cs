using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SSCapture.Services;

internal sealed class CaptureHistoryStorage(string directory)
{
    internal IReadOnlyList<HistoryEntry> ReadEntries()
    {
        if (!OpenDirectory()) return [];
        var entries = new List<HistoryEntry>();
        foreach (string file in Directory.EnumerateFiles(directory, "*.json"))
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out Guid id) || !RegularFile(file)) continue;
            try
            {
                using var input = File.OpenRead(file);
                if (input.Length <= 16 * 1024 && JsonSerializer.Deserialize<HistoryEntry>(input) is { } entry && entry.Id == id
                    && entry.Size.Width > 0 && entry.Size.Height > 0 && entry.Size.Width <= 32768 && entry.Size.Height <= 32768)
                {
                    entries.Add(entry);
                    continue;
                }
            }
            catch (JsonException) { }
            Remove(id);
        }
        var committed = entries.Select(entry => entry.Id).ToHashSet();
        foreach (string file in Directory.EnumerateFiles(directory, "*.png"))
        {
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out Guid id) && !committed.Contains(id))
                DeleteRegular(file);
        }
        foreach (string file in Directory.EnumerateFiles(directory, "*.tmp"))
        {
            if (IsTemporary(file)) DeleteRegular(file);
        }
        return entries;
    }

    internal Bitmap? ReadImage(HistoryEntry entry, long byteLimit)
    {
        string file = EntryPath(entry.Id, ".png");
        if (!OpenDirectory() || !RegularFile(file)) return null;
        using var input = File.OpenRead(file);
        Span<byte> header = stackalloc byte[26];
        if (input.Length < header.Length || input.Length > byteLimit + 1024 * 1024) return null;
        input.ReadExactly(header);
        if (!header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            || !header[12..16].SequenceEqual("IHDR"u8)
            || BinaryPrimitives.ReadInt32BigEndian(header[16..20]) != entry.Size.Width
            || BinaryPrimitives.ReadInt32BigEndian(header[20..24]) != entry.Size.Height) return null;
        input.Position = 0;
        try
        {
            if (header[25] == 3 && header[24] is 4 or 8)
                return ReadIndexedImage(input, entry.Size, header[24]);
            using var image = new Bitmap(input);
            return image.Size == entry.Size ? (Bitmap)image.Clone() : null;
        }
        catch (ArgumentException) { return null; }
    }

    private static Bitmap? ReadIndexedImage(Stream input, Size size, int bitsPerPixel)
    {
        // GDI+はtRNS付きPNGを32ビットへ展開する。透明度だけ別に読み、色索引はPNGデコーダーに任せる。
        Span<byte> chunk = stackalloc byte[8];
        input.Position = 8;
        while (input.Length - input.Position >= chunk.Length)
        {
            long start = input.Position;
            input.ReadExactly(chunk);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(chunk[..4]);
            long end = input.Position + length + 4; // CRC
            if (end > input.Length) return null;
            if (chunk[4..].SequenceEqual("IDAT"u8)) break;
            if (chunk[4..].SequenceEqual("tRNS"u8))
            {
                if (length == 0 || length > 1 << bitsPerPixel) return null;
                var alpha = new byte[length];
                input.ReadExactly(alpha);
                int prefixLength = checked((int)start);
                int opaqueLength = checked((int)(input.Length - (end - start)));
                using var opaque = new MemoryStream(opaqueLength);
                opaque.SetLength(opaqueLength);
                Span<byte> bytes = opaque.GetBuffer().AsSpan(0, opaqueLength);
                input.Position = 0;
                input.ReadExactly(bytes[..prefixLength]);
                input.Position = end;
                input.ReadExactly(bytes[prefixLength..]);
                return DecodeIndexed(opaque, alpha);
            }
            input.Position = end;
        }
        input.Position = 0;
        return DecodeIndexed(input, []);

        Bitmap? DecodeIndexed(Stream png, ReadOnlySpan<byte> alpha)
        {
            using var image = new Bitmap(png);
            var format = bitsPerPixel == 4 ? PixelFormat.Format4bppIndexed : PixelFormat.Format8bppIndexed;
            return image.Size == size && image.PixelFormat == format ? CopyIndexedPixels(image, alpha) : null;
        }
    }

    private static Bitmap CopyIndexedPixels(Bitmap image, ReadOnlySpan<byte> alpha)
    {
        // PNGデコーダーから独立したパレット画像にして、復元後もPNG・DIBへ書き出せるようにする。
        PixelFormat format = image.PixelFormat;
        var bounds = new Rectangle(Point.Empty, image.Size);
        int bitsPerPixel = Image.GetPixelFormatSize(format);
        var row = new byte[(image.Width * bitsPerPixel + 7) / 8];
        var copy = new Bitmap(image.Width, image.Height, format);
        try
        {
            ColorPalette palette = image.Palette;
            for (int i = 0; i < alpha.Length; i++)
                palette.Entries[i] = Color.FromArgb(alpha[i], palette.Entries[i]);
            copy.Palette = palette;
            BitmapData source = image.LockBits(bounds, ImageLockMode.ReadOnly, format);
            try
            {
                BitmapData target = copy.LockBits(bounds, ImageLockMode.WriteOnly, format);
                try
                {
                    for (int y = 0; y < image.Height; y++)
                    {
                        Marshal.Copy(source.Scan0 + y * source.Stride, row, 0, row.Length);
                        Marshal.Copy(row, 0, target.Scan0 + y * target.Stride, row.Length);
                    }
                }
                finally { copy.UnlockBits(target); }
            }
            finally { image.UnlockBits(source); }
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    internal void Save(HistoryEntry entry, Bitmap image)
    {
        OpenDirectory(create: true);
        string path = EntryPath(entry.Id, ".png");
        if (!RegularFile(path))
            AtomicFile.Write(path, stream => image.Save(stream, ImageFormat.Png), overwrite: false);
        Update(entry);
    }

    internal void Update(HistoryEntry entry)
    {
        if (OpenDirectory() && RegularFile(EntryPath(entry.Id, ".png")))
            AtomicFile.Write(EntryPath(entry.Id, ".json"), stream => JsonSerializer.Serialize(stream, entry));
    }

    internal void Remove(Guid id)
    {
        if (!OpenDirectory()) return;
        DeleteRegular(EntryPath(id, ".json"));
        DeleteRegular(EntryPath(id, ".png"));
    }

    internal void Clear()
    {
        if (!OpenDirectory()) return;
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            if (IsTemporary(file) || Path.GetExtension(file) is ".json" or ".png"
                && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _))
                DeleteRegular(file);
        }
    }

    private bool OpenDirectory(bool create = false)
    {
        if (create) Directory.CreateDirectory(directory);
        if (!Directory.Exists(directory)) return false;
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("履歴フォルダを参照できません。");
        return true;
    }

    private string EntryPath(Guid id, string extension) => Path.Combine(directory, id.ToString("N") + extension);

    private static bool IsTemporary(string path) => Path.GetFileName(path).Split('.') is ["", var id, "json" or "png", var nonce, "tmp"]
        && Guid.TryParseExact(id, "N", out _) && Guid.TryParseExact(nonce, "N", out _);

    private static bool RegularFile(string path) => File.Exists(path)
        && (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0;

    private static void DeleteRegular(string path)
    {
        if (RegularFile(path)) File.Delete(path);
    }
}
