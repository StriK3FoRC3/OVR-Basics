// ButtonIconStore: the own button icon images. Import checks a picked file (PNG, JPG, BMP, ICO, or the icon of an EXE), scales it into a
// 192 x 192 PNG and stores it under its content hash in the icons folder; Load, List and Cleanup read that folder back. Nothing here throws.
// Safety: a key only becomes a file name after IsFileKey ("file:" + 32 lowercase hex), so no key can reach outside the folder. Only PNG, JPEG,
// BMP and ICO data ever reaches GDI+ (sniffed by content, never metafiles), and the pixel size is read from the header before any decode.
// An EXE is only mapped as data (LoadLibraryEx AS_DATAFILE) to read its icon resource; it never runs.
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace OvrBasics;

internal static class ButtonIconStore
{
    internal const int Size = 192;
    internal const string FilePrefix = "file:";
    /// <summary>Hex characters of a stored image name: the first 128 bits of the SHA-256 of its PNG bytes.</summary>
    internal const int HashLength = 32;
    internal const int MaxStored = 200, MaxSourceSide = 4096, MaxSourcePath = 1024, MaxBuiltInKey = 24;
    internal const long MaxSourceBytes = 20L * 1024 * 1024, MaxStoredBytes = 2L * 1024 * 1024;

    internal const string ErrorType = "This file type does not work. Use PNG, JPG, BMP, ICO or EXE.";
    internal const string ErrorNotFound = "File not found.";
    internal const string ErrorFileTooBig = "The file is too big (20 MB at most).";
    internal const string ErrorImageTooBig = "The image is too big (4096 x 4096 at most).";
    internal const string ErrorUnreadable = "This image could not be read.";
    internal const string ErrorNoIcon = "This program has no icon.";
    internal const string ErrorTooMany = "Too many stored images (200). Restart OVR Basics to clear unused ones.";
    internal const string ErrorSave = "The image could not be saved.";

    private const string StoredSuffix = ".png", TempPrefix = ".import-", TempSuffix = ".tmp";
    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp", ".ico", ".exe"];
    /// <summary>Guards every write and delete in the icons folder (Import's temp file and move, Cleanup), so Cleanup never deletes a temp file in flight.</summary>
    private static readonly Lock Gate = new();

    internal readonly record struct ImportResult(bool Ok, string Key, string Error);
    private readonly record struct Decoded(Bitmap? Image, string? Error);

    /// <summary>The folder "icons" next to settings.json, in the app folder.</summary>
    internal static string DefaultFolder => SettingsFile.ForAppFolder().IconFolder;

    /// <summary>"file:" + exactly 32 lowercase hex characters. The only gate before a key becomes a file name.</summary>
    internal static bool IsFileKey([NotNullWhen(true)] string? key) =>
        key is { Length: 5 + HashLength } && key.StartsWith(FilePrefix, StringComparison.Ordinal) && IsLowerHex(key.AsSpan(FilePrefix.Length));

    /// <summary>1..24 characters of a-z, 0-9 and "-" (whether the key is a known icon is the UI's business).</summary>
    internal static bool IsBuiltInKeySyntax([NotNullWhen(true)] string? key) =>
        key is { Length: >= 1 and <= MaxBuiltInKey } && key.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool IsLowerHex(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return text.Length > 0;
    }

    /// <summary>32 lowercase hex + ".png": the file name of a stored image.</summary>
    internal static bool IsStoredName(string name) =>
        name.Length == HashLength + StoredSuffix.Length && name.EndsWith(StoredSuffix, StringComparison.Ordinal) && IsLowerHex(name.AsSpan(0, HashLength));

    private static bool IsTempName(string name) =>
        name.Length == TempPrefix.Length + HashLength + TempSuffix.Length && name.StartsWith(TempPrefix, StringComparison.Ordinal)
        && name.EndsWith(TempSuffix, StringComparison.Ordinal) && IsLowerHex(name.AsSpan(TempPrefix.Length, HashLength));

    private static bool IsUsableFolder([NotNullWhen(true)] string? folder)
    {
        try { return !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder); }
        catch (ArgumentException) { return false; }
    }

    private static ImportResult Fail(string error) => new(false, "", error);

    /// <summary>
    /// The full source path, or null when the text is no usable full path: empty, over 1024 characters, control or wildcard characters,
    /// a device path (\\.\ or \\?\), a relative path, or a stream name ("a.txt:x.png").
    /// </summary>
    internal static string? CheckSource(string? path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > MaxSourcePath) return null;
        if (path.Any(c => char.IsControl(c) || c is '*' or '?' or '"' or '<' or '>' or '|')) return null;
        string slashes = path.Replace('/', '\\');
        if (slashes.StartsWith(@"\\.\", StringComparison.Ordinal) || slashes.StartsWith(@"\\?\", StringComparison.Ordinal)) return null;
        if (!Path.IsPathFullyQualified(slashes) || slashes.IndexOf(':', 2) >= 0) return null;
        try { return Path.GetFullPath(slashes); }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>Checks, scales and stores an own image. Never throws; the error texts are shown to the user as they are.</summary>
    internal static ImportResult Import(string sourcePath, string folder)
    {
        try
        {
            if (CheckSource(sourcePath) is not { } path) return Fail(ErrorNotFound);
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (!Extensions.Contains(extension)) return Fail(ErrorType);
            if (!File.Exists(path)) return Fail(ErrorNotFound);
            if (!IsUsableFolder(folder)) return Fail(ErrorSave);
            var decoded = extension == ".exe" ? ReadProgramIcon(path) : ReadImageFile(path);
            if (decoded.Image is not { } image) return Fail(decoded.Error ?? ErrorUnreadable);
            byte[] png;
            using (image) png = Normalise(image);
            return Save(png, folder);
        }
        catch (Exception) { return Fail(ErrorUnreadable); } // GDI+ throws ArgumentException, ExternalException and OutOfMemoryException for bad data
    }

    // ---- Image files ----

    private static Decoded ReadImageFile(string path)
    {
        byte[] data;
        try
        {
            // Read once into memory; the share flags keep no lock that would stop the user from moving or deleting the file.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            if (stream.Length > MaxSourceBytes) return new(null, ErrorFileTooBig);
            data = new byte[stream.Length];
            stream.ReadExactly(data);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) { return new(null, ErrorNotFound); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException) { return new(null, ErrorUnreadable); }
        return DecodeImage(data);
    }

    /// <summary>PNG, JPEG, BMP or ICO data (sniffed by content, not by name) as a new 32bppArgb bitmap. The size is checked before the full decode.</summary>
    private static Decoded DecodeImage(byte[] data)
    {
        if (IsIco(data)) return DecodeIco(data);
        bool known = PngSize(data, out int width, out int height) || JpegSize(data, out width, out height) || BmpSize(data, out width, out height);
        if (!known) return new(null, ErrorUnreadable);
        return SizeError(width, height) is { } error ? new(null, error) : DecodeGdi(data);
    }

    private static string? SizeError(int width, int height) =>
        width < 1 || height < 1 ? ErrorUnreadable : width > MaxSourceSide || height > MaxSourceSide ? ErrorImageTooBig : null;

    private static Decoded DecodeGdi(byte[] data)
    {
        if (IsPng(data))
        {
            if (PngCore(data) is not { } core) return new(null, ErrorUnreadable);
            data = core;
        }
        using var stream = new MemoryStream(data, writable: false);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
        if (SizeError(image.Width, image.Height) is { } error) return new(null, error);
        return image is Bitmap bitmap ? new(CopyPixels(bitmap), null) : new(null, ErrorUnreadable);
    }

    /// <summary>A new 32bppArgb bitmap with the same pixels, not tied to the source's stream.</summary>
    private static Bitmap CopyPixels(Bitmap source)
    {
        var rectangle = new Rectangle(0, 0, source.Width, source.Height);
        var copy = new Bitmap(rectangle.Width, rectangle.Height, PixelFormat.Format32bppArgb);
        try
        {
            var from = source.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var to = copy.LockBits(rectangle, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var row = new byte[rectangle.Width * 4];
                    for (int y = 0; y < rectangle.Height; y++)
                    {
                        Marshal.Copy(from.Scan0 + y * from.Stride, row, 0, row.Length);
                        Marshal.Copy(row, 0, to.Scan0 + y * to.Stride, row.Length);
                    }
                }
                finally { copy.UnlockBits(to); }
            }
            finally { source.UnlockBits(from); }
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The PNG with only the chunks the picture needs (IHDR, PLTE, tRNS, IDAT, IEND and the small colour chunks gAMA, cHRM, sRGB). Text, ICC profiles and
    /// unknown side chunks are dropped before GDI+ sees them: a zlib-packed one (zTXt, iTXt, iCCP) could unpack to gigabytes. Null when the chunk list is broken.
    /// </summary>
    internal static byte[]? PngCore(byte[] data)
    {
        if (!IsPng(data)) return null;
        using var output = new MemoryStream(data.Length);
        output.Write(data, 0, 8);
        int at = 8;
        while (at + 12 <= data.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));
            if (length > int.MaxValue || at + 12L + length > data.Length) return null;
            var type = data.AsSpan(at + 4, 4);
            int total = 12 + (int)length;
            if (IsCoreChunk(type)) output.Write(data, at, total);
            at += total;
            if (type.SequenceEqual("IEND"u8)) return output.ToArray();
        }
        return null;
    }

    private static bool IsCoreChunk(ReadOnlySpan<byte> type) =>
        type.SequenceEqual("IHDR"u8) || type.SequenceEqual("PLTE"u8) || type.SequenceEqual("tRNS"u8) || type.SequenceEqual("IDAT"u8) || type.SequenceEqual("IEND"u8)
        || type.SequenceEqual("gAMA"u8) || type.SequenceEqual("cHRM"u8) || type.SequenceEqual("sRGB"u8);

    private static bool IsPng(ReadOnlySpan<byte> data) => data.Length >= 8 && data[..8].SequenceEqual((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    private static bool IsIco(ReadOnlySpan<byte> data) => data.Length >= 6 && data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0;

    /// <summary>The size from the IHDR chunk, which a PNG must have first.</summary>
    private static bool PngSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (!IsPng(data) || data.Length < 24 || BinaryPrimitives.ReadUInt32BigEndian(data[8..]) != 13 || !data[12..16].SequenceEqual("IHDR"u8)) return false;
        uint w = BinaryPrimitives.ReadUInt32BigEndian(data[16..]), h = BinaryPrimitives.ReadUInt32BigEndian(data[20..]);
        (width, height) = ((int)Math.Min(w, int.MaxValue), (int)Math.Min(h, int.MaxValue));
        return true;
    }

    /// <summary>The size from the first SOF marker before the scan data.</summary>
    private static bool JpegSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8 || data[2] != 0xFF) return false;
        int at = 2;
        while (at + 4 <= data.Length)
        {
            if (data[at] != 0xFF) return false;
            byte marker = data[at + 1];
            if (marker == 0xFF) { at++; continue; } // fill byte
            if (marker is 0x01 or (>= 0xD0 and <= 0xD8)) { at += 2; continue; } // markers without a length
            if (marker is 0xD9 or 0xDA) return false; // end or scan data before any frame header
            int length = data[at + 2] << 8 | data[at + 3];
            if (length < 2) return false;
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (at + 9 > data.Length) return false;
                height = data[at + 5] << 8 | data[at + 6];
                width = data[at + 7] << 8 | data[at + 8];
                return true;
            }
            at += 2 + length;
        }
        return false;
    }

    private static bool BmpSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        if (data.Length < 26 || data[0] != 'B' || data[1] != 'M') return false;
        int header = BinaryPrimitives.ReadInt32LittleEndian(data[14..]);
        if (header == 12)
        {
            (width, height) = (BinaryPrimitives.ReadUInt16LittleEndian(data[18..]), BinaryPrimitives.ReadUInt16LittleEndian(data[20..]));
            return true;
        }
        if (header < 40) return false;
        width = BinaryPrimitives.ReadInt32LittleEndian(data[18..]);
        int raw = BinaryPrimitives.ReadInt32LittleEndian(data[22..]); // negative = top-down rows
        height = raw == int.MinValue ? int.MaxValue : Math.Abs(raw);
        return true;
    }

    // ---- ICO files and icon resources ----

    /// <summary>The largest frame of an ICO file (by pixel count, then colour depth).</summary>
    private static Decoded DecodeIco(byte[] data)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        if (count == 0 || data.Length < 6 + 16L * count) return new(null, ErrorUnreadable);
        int best = -1, bestArea = 0, bestBits = 0;
        for (int i = 0; i < count; i++)
        {
            var entry = data.AsSpan(6 + 16 * i, 16);
            int width = entry[0] == 0 ? 256 : entry[0], height = entry[1] == 0 ? 256 : entry[1], bits = BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);
            long size = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]), offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            if (size == 0 || offset + size > data.Length) continue;
            if (width * height > bestArea || (width * height == bestArea && bits > bestBits)) (best, bestArea, bestBits) = (i, width * height, bits);
        }
        if (best < 0) return new(null, ErrorUnreadable);
        var chosen = data.AsSpan(6 + 16 * best, 16);
        int frameSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(chosen[8..]), frameOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(chosen[12..]);
        return DecodeIconFrame(data.AsSpan(frameOffset, frameSize).ToArray());
    }

    /// <summary>One icon image: PNG data, or a DIB (BITMAPINFOHEADER, colour rows, then the AND mask) up to 256 x 256 whose data is complete.</summary>
    private static Decoded DecodeIconFrame(byte[] frame)
    {
        if (IsPng(frame))
        {
            if (!PngSize(frame, out int pngWidth, out int pngHeight)) return new(null, ErrorUnreadable);
            return SizeError(pngWidth, pngHeight) is { } error ? new(null, error) : DecodeGdi(frame);
        }
        var span = frame.AsSpan();
        if (span.Length < 40 || BinaryPrimitives.ReadInt32LittleEndian(span) < 40) return new(null, ErrorUnreadable);
        int width = BinaryPrimitives.ReadInt32LittleEndian(span[4..]), doubleHeight = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(span[14..]), compression = BinaryPrimitives.ReadInt32LittleEndian(span[16..]);
        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(span), colorsUsed = BinaryPrimitives.ReadInt32LittleEndian(span[32..]);
        int height = doubleHeight / 2;
        if (width is < 1 or > 256 || height is < 1 or > 256 || compression != 0 || bits is not (1 or 4 or 8 or 16 or 24 or 32)) return new(null, ErrorUnreadable);
        if (headerSize > 1024 || colorsUsed is < 0 or > 256) return new(null, ErrorUnreadable);
        long palette = bits <= 8 ? (colorsUsed == 0 ? 1 << bits : colorsUsed) * 4L : 0;
        long colorRow = (width * bits + 31) / 32 * 4L, maskRow = (width + 31) / 32 * 4L;
        if (headerSize + palette + (colorRow + maskRow) * height > frame.Length) return new(null, ErrorUnreadable);

        // A one-frame ICO in memory, read by Icon (which keeps the alpha of 32-bit frames).
        var ico = new byte[22 + frame.Length];
        var head = ico.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(head[2..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(head[4..], 1);
        head[6] = (byte)(width & 0xFF);
        head[7] = (byte)(height & 0xFF);
        BinaryPrimitives.WriteUInt16LittleEndian(head[10..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(head[12..], (ushort)bits);
        BinaryPrimitives.WriteUInt32LittleEndian(head[14..], (uint)frame.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(head[18..], 22);
        frame.CopyTo(ico, 22);
        using var stream = new MemoryStream(ico, writable: false);
        using var icon = new Icon(stream, width, height);
        return new(icon.ToBitmap(), null);
    }

    // ---- Program icons ----

    private const uint LoadAsDataFile = 0x2, LoadAsImageResource = 0x20;
    private static readonly IntPtr GroupIconType = 14, IconType = 3;

    private delegate bool EnumNameProc(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);
    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumResourceNamesW(IntPtr module, IntPtr type, EnumNameProc callback, IntPtr parameter);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindResourceW")]
    private static extern IntPtr FindResourceById(IntPtr module, IntPtr name, IntPtr type);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindResourceW")]
    private static extern IntPtr FindResourceByName(IntPtr module, string name, IntPtr type);
    [DllImport("kernel32.dll")]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIconsW(string file, int index, int width, int height, IntPtr[] icons, uint[] ids, uint count, uint flags);
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    /// <summary>
    /// The program's own icon (its first icon group, as Explorer shows it) at its largest size: the EXE is mapped as data only, never run.
    /// When that gives nothing, user32 extracts it at 256 px. Every module and icon handle is freed.
    /// </summary>
    private static Decoded ReadProgramIcon(string path)
    {
        // Only a real program file ("MZ") goes on: user32 would also parse ICO, BMP or cursor data named .exe, past the checks of the image path.
        if (!IsProgramFile(path)) return new(null, ErrorNoIcon);
        Bitmap? image = null;
        IntPtr module = LoadLibraryExW(path, IntPtr.Zero, LoadAsDataFile | LoadAsImageResource);
        if (module != IntPtr.Zero)
        {
            try { image = LargestGroupIcon(module); }
            catch (Exception) { image = null; } // a broken resource: try user32 below
            finally { FreeLibrary(module); }
        }
        image ??= ExtractedIcon(path);
        return image is null ? new(null, ErrorNoIcon) : new(image, null);
    }

    private static Bitmap? LargestGroupIcon(IntPtr module)
    {
        object? groupName = null;
        EnumNameProc callback = (_, _, name, _) =>
        {
            // A name is a number (IS_INTRESOURCE) or a string that is only valid inside the callback: copy it.
            groupName = (ulong)name >> 16 == 0 ? name : Marshal.PtrToStringUni(name);
            return false; // the first group is the program's icon
        };
        EnumResourceNamesW(module, GroupIconType, callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        byte[]? group = groupName switch
        {
            IntPtr id => ResourceBytes(module, FindResourceById(module, id, GroupIconType)),
            string text => ResourceBytes(module, FindResourceByName(module, text, GroupIconType)),
            _ => null
        };
        if (group is null || group.Length < 6 || BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(2)) != 1) return null;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(4));
        if (count == 0 || group.Length < 6 + 14 * count) return null;
        int best = -1, bestArea = 0, bestBits = 0;
        for (int i = 0; i < count; i++)
        {
            var entry = group.AsSpan(6 + 14 * i, 14);
            int area = (entry[0] == 0 ? 256 : entry[0]) * (entry[1] == 0 ? 256 : entry[1]), bits = BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);
            if (area > bestArea || (area == bestArea && bits > bestBits)) (best, bestArea, bestBits) = (i, area, bits);
        }
        int iconId = BinaryPrimitives.ReadUInt16LittleEndian(group.AsSpan(6 + 14 * best + 12));
        byte[]? frame = ResourceBytes(module, FindResourceById(module, iconId, IconType));
        return frame is null ? null : DecodeIconFrame(frame).Image;
    }

    /// <summary>A copy of a resource's bytes (at most 20 MB), or null.</summary>
    private static byte[]? ResourceBytes(IntPtr module, IntPtr resource)
    {
        if (resource == IntPtr.Zero) return null;
        uint size = SizeofResource(module, resource);
        if (size == 0 || size > MaxSourceBytes) return null;
        IntPtr loaded = LoadResource(module, resource);
        IntPtr data = loaded == IntPtr.Zero ? IntPtr.Zero : LockResource(loaded);
        if (data == IntPtr.Zero || !IsReadable(data, size)) return null; // a size past the mapped image would crash the app in Marshal.Copy (not catchable)
        var bytes = new byte[size];
        Marshal.Copy(data, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>True when the file starts with "MZ" (a Windows program). Never throws.</summary>
    private static bool IsProgramFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            Span<byte> head = stackalloc byte[2];
            return stream.ReadAtLeast(head, 2, throwOnEndOfStream: false) == 2 && head[0] == 'M' && head[1] == 'Z';
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException) { return false; }
    }

    private const uint MemCommit = 0x1000, PageNoAccess = 0x01, PageGuard = 0x100, PageReadable = 0x02 | 0x04 | 0x08 | 0x20 | 0x40 | 0x80;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize; // x64: PartitionId sits in the padding before it
        public uint State, Protect, Type;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr VirtualQuery(IntPtr address, out MemoryInfo info, IntPtr length);

    /// <summary>True when every byte of [start, start + length) is committed, readable memory (no guard page). Checked before copying a resource.</summary>
    internal static bool IsReadable(IntPtr start, long length)
    {
        if (start == IntPtr.Zero || length < 0) return false;
        ulong at = (ulong)start, end = at + (ulong)length;
        if (end < at) return false;
        while (at < end)
        {
            if (VirtualQuery((IntPtr)at, out var info, Marshal.SizeOf<MemoryInfo>()) == IntPtr.Zero) return false;
            if (info.State != MemCommit || (info.Protect & (PageNoAccess | PageGuard)) != 0 || (info.Protect & PageReadable) == 0) return false;
            ulong next = (ulong)info.BaseAddress + (ulong)info.RegionSize;
            if (next <= at) return false;
            at = next;
        }
        return true;
    }

    private static Bitmap? ExtractedIcon(string path)
    {
        var handles = new IntPtr[1];
        var ids = new uint[1];
        try
        {
            uint found = PrivateExtractIconsW(path, 0, 256, 256, handles, ids, 1, 0);
            if (found == 0 || found == uint.MaxValue || handles[0] == IntPtr.Zero) return null;
            using var icon = Icon.FromHandle(handles[0]);
            return icon.ToBitmap();
        }
        catch (Exception) { return null; }
        finally
        {
            foreach (IntPtr handle in handles)
                if (handle != IntPtr.Zero) DestroyIcon(handle);
        }
    }

    // ---- Normalise and store ----

    /// <summary>The picture scaled into 192 x 192 (aspect ratio kept, centred, transparent padding, high-quality filter) as PNG bytes.</summary>
    private static byte[] Normalise(Bitmap source)
    {
        double scale = Math.Min((double)Size / source.Width, (double)Size / source.Height);
        int width = Math.Clamp((int)Math.Round(source.Width * scale), 1, Size), height = Math.Clamp((int)Math.Round(source.Height * scale), 1, Size);
        var target = new Rectangle((Size - width) / 2, (Size - height) / 2, width, height);
        using var result = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(result))
        using (var attributes = new ImageAttributes())
        {
            graphics.Clear(Color.Transparent);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            attributes.SetWrapMode(WrapMode.TileFlipXY); // no dark seam at the edges
            graphics.DrawImage(source, target, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        }
        using var stream = new MemoryStream();
        result.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static ImportResult Save(byte[] png, string folder)
    {
        string hex = Convert.ToHexStringLower(SHA256.HashData(png))[..HashLength];
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, hex + StoredSuffix);
                if (SameContent(target, png))
                {
                    try { File.SetLastWriteTimeUtc(target, DateTime.UtcNow); } // picked again: first in the list
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
                    return new(true, FilePrefix + hex, "");
                }
                if (!File.Exists(target) && StoredFiles(folder).Count() >= MaxStored) return Fail(ErrorTooMany);
                string temporary = Path.Combine(folder, TempPrefix + Guid.NewGuid().ToString("N") + TempSuffix);
                try
                {
                    using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        file.Write(png);
                        file.Flush(flushToDisk: true);
                    }
                    File.Move(temporary, target, overwrite: true); // replaces a link or a bad file of that name, never writes through it
                }
                finally { TryDelete(temporary); }
                return new(true, FilePrefix + hex, "");
            }
            catch (Exception) { return Fail(ErrorSave); }
        }
    }

    private static bool SameContent(string path, byte[] png)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != png.Length) return false;
            return File.ReadAllBytes(path).AsSpan().SequenceEqual(png);
        }
        catch (Exception) { return false; }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The files directly in the folder (no subfolders) whose name is 32 lowercase hex + ".png".</summary>
    private static IEnumerable<FileInfo> StoredFiles(string folder) => TopFiles(folder).Where(file => IsStoredName(file.Name));

    private static IEnumerable<FileInfo> TopFiles(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = 0, MatchType = MatchType.Simple });

    // ---- Read back ----

    /// <summary>
    /// A new 192 x 192 32bppArgb bitmap of a stored image, owned by the caller and not tied to the file; null when the key is no file key,
    /// or the file is missing, a link, over 2 MB, no PNG or not exactly 192 x 192. Never throws.
    /// </summary>
    internal static Bitmap? Load(string key, string folder)
    {
        if (!IsFileKey(key) || !IsUsableFolder(folder)) return null;
        try
        {
            var info = new FileInfo(Path.Combine(folder, key[FilePrefix.Length..] + StoredSuffix));
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length is < 1 or > MaxStoredBytes) return null;
            byte[] data;
            using (var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length is < 1 or > MaxStoredBytes) return null;
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            if (!PngSize(data, out int width, out int height) || width != Size || height != Size || PngCore(data) is not { } core) return null;
            using var memory = new MemoryStream(core, writable: false);
            using var image = Image.FromStream(memory, useEmbeddedColorManagement: false, validateImageData: true);
            return image is Bitmap { Width: Size, Height: Size } bitmap ? CopyPixels(bitmap) : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>The keys of the stored images, newest first, at most <paramref name="max"/>. Never throws.</summary>
    internal static IReadOnlyList<string> List(string folder, int max)
    {
        if (max <= 0 || !IsUsableFolder(folder)) return [];
        try
        {
            return [.. StoredFiles(folder).Where(file => (file.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(file => file.LastWriteTimeUtc).ThenBy(file => file.Name, StringComparer.Ordinal)
                .Take(max).Select(file => FilePrefix + file.Name[..HashLength])];
        }
        catch (Exception) { return []; }
    }

    /// <summary>
    /// Deletes the stored images no key in <paramref name="keysInUse"/> names, and stale temp files of Import. Only files directly in the folder
    /// with exactly those name patterns; never subfolders, links or other files. Returns the number of deleted images. Never throws.
    /// </summary>
    internal static int Cleanup(string folder, IEnumerable<string> keysInUse)
    {
        if (keysInUse is null || !IsUsableFolder(folder)) return 0;
        int deleted = 0;
        lock (Gate)
        {
            try
            {
                var inUse = new HashSet<string>(keysInUse.Where(key => IsFileKey(key)).Select(key => key[FilePrefix.Length..]), StringComparer.Ordinal);
                if (!Directory.Exists(folder)) return 0;
                foreach (var file in TopFiles(folder).ToList())
                {
                    if ((file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) continue;
                    if (IsStoredName(file.Name))
                    {
                        if (!inUse.Contains(file.Name[..HashLength]) && TryDelete(file.FullName)) deleted++;
                    }
                    else if (IsTempName(file.Name)) TryDelete(file.FullName);
                }
            }
            catch (Exception) { }
        }
        return deleted;
    }
}
