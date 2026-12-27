// Self tests: own button icon images (ButtonIconStore): import and its checks, the key gate, Load, List, Cleanup and the 200 cap. All in temp folders.
using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;

namespace OvrBasics;

internal static partial class SelfTestRunner
{
    private static Bitmap IconStoreSolid(int width, int height, Color color)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    private static string IconStoreFile(string folder, string name, int width, int height, Color color, ImageFormat format)
    {
        string path = Path.Combine(folder, name);
        using var bitmap = IconStoreSolid(width, height, color);
        bitmap.Save(path, format);
        return path;
    }

    private static byte[] IconStorePngBytes(int size, Color color)
    {
        using var bitmap = IconStoreSolid(size, size, color);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>A 32-bit DIB icon frame: header, bottom-up BGRA rows, an empty AND mask.</summary>
    private static byte[] IconStoreDib(int size, Color color)
    {
        int maskRow = (size + 31) / 32 * 4;
        var frame = new byte[40 + size * size * 4 + maskRow * size];
        BinaryPrimitives.WriteInt32LittleEndian(frame, 40);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), size);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(8), size * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(14), 32);
        for (int i = 0; i < size * size; i++)
            (frame[40 + i * 4], frame[41 + i * 4], frame[42 + i * 4], frame[43 + i * 4]) = (color.B, color.G, color.R, 255);
        return frame;
    }

    /// <summary>An ICO file with the given frames (size, data) in that order.</summary>
    private static byte[] IconStoreIco(params (int Size, byte[] Data)[] frames)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)frames.Length);
        int offset = 6 + 16 * frames.Length;
        foreach (var (size, data) in frames)
        {
            writer.Write((byte)(size & 0xFF)); writer.Write((byte)(size & 0xFF)); writer.Write((byte)0); writer.Write((byte)0);
            writer.Write((ushort)1); writer.Write((ushort)32); writer.Write(data.Length); writer.Write(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in frames) writer.Write(data);
        writer.Flush();
        return stream.ToArray();
    }

    private static string IconStoreHex(int number) => number.ToString("x32");

    private static void TestIconStoreImport()
    {
        string root = Folder("iconstore");
        string icons = Path.Combine(root, "icons"); // not there yet: Import creates it
        try
        {
            // PNG 300 x 100: 192 x 64, centred, transparent padding.
            string wide = IconStoreFile(root, "wide.png", 300, 100, Color.Red, ImageFormat.Png);
            var first = ButtonIconStore.Import(wide, icons);
            Check(first.Ok && ButtonIconStore.IsFileKey(first.Key) && first.Error == "", "PNG imports: " + first.Error);
            Check(File.Exists(Path.Combine(icons, first.Key[ButtonIconStore.FilePrefix.Length..] + ".png")), "Stored as <hash>.png in the icons folder (made when missing)");
            using (var loaded = ButtonIconStore.Load(first.Key, icons))
            {
                Check(loaded is { Width: ButtonIconStore.Size, Height: ButtonIconStore.Size, PixelFormat: PixelFormat.Format32bppArgb }, "Loaded image is 192 x 192 32bppArgb");
                if (loaded is not null)
                {
                    int top = -1, bottom = -1;
                    for (int y = 0; y < loaded.Height; y++)
                        if (loaded.GetPixel(96, y).A > 128) { if (top < 0) top = y; bottom = y; }
                    CheckEqual((top, bottom), (64, 127), "300 x 100 becomes 192 x 64, centred (aspect ratio kept)");
                    Check(loaded.GetPixel(96, 10).A == 0 && loaded.GetPixel(96, 180).A == 0 && loaded.GetPixel(0, 0).A == 0, "Padding is transparent");
                    var middle = loaded.GetPixel(96, 96);
                    Check(middle.A == 255 && middle.R > 240 && middle.G < 16 && middle.B < 16, "Colour kept");
                    Check(loaded.GetPixel(0, 96).A > 128 && loaded.GetPixel(191, 96).A > 128, "Full width used");
                }
            }
            var again = ButtonIconStore.Import(wide, icons);
            CheckEqual(again.Key, first.Key, "The same image again gives the same key");
            CheckEqual(Directory.GetFiles(icons).Length, 1, "The same image again: one file, no temp file left");
            bool free;
            try { using (new FileStream(wide, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) free = true; }
            catch (IOException) { free = false; }
            Check(free, "No lock is kept on the source file");
            string upper = Path.Combine(root, "WIDE2.PNG");
            File.Copy(wide, upper);
            CheckEqual(ButtonIconStore.Import(upper, icons).Key, first.Key, "Upper-case extension works");
            string pngNamedJpeg = Path.Combine(root, "png.jpeg");
            File.Copy(wide, pngNamedJpeg);
            CheckEqual(ButtonIconStore.Import(pngNamedJpeg, icons).Key, first.Key, "The content decides the decoder (PNG named .jpeg)");

            // JPG and BMP.
            var jpg = ButtonIconStore.Import(IconStoreFile(root, "photo.jpg", 200, 120, Color.Blue, ImageFormat.Jpeg), icons);
            using (var loaded = ButtonIconStore.Load(jpg.Key, icons))
                Check(jpg.Ok && loaded is not null && loaded.GetPixel(96, 96) is { A: 255, B: > 200, R: < 40 }, "JPG imports: " + jpg.Error);
            var bmp = ButtonIconStore.Import(IconStoreFile(root, "tall.bmp", 50, 100, Color.Lime, ImageFormat.Bmp), icons);
            using (var loaded = ButtonIconStore.Load(bmp.Key, icons))
                Check(bmp.Ok && loaded is not null && loaded.GetPixel(10, 96).A == 0 && loaded.GetPixel(96, 96) is { A: 255, G: > 200 }, "BMP imports, tall image padded left and right: " + bmp.Error);

            // ICO: the largest frame wins (PNG frame 64 over DIB frame 32); a DIB-only icon keeps its colour.
            string ico = Path.Combine(root, "two.ico");
            File.WriteAllBytes(ico, IconStoreIco((32, IconStoreDib(32, Color.Lime)), (64, IconStorePngBytes(64, Color.Yellow))));
            var two = ButtonIconStore.Import(ico, icons);
            using (var loaded = ButtonIconStore.Load(two.Key, icons))
                Check(two.Ok && loaded is not null && loaded.GetPixel(96, 96) is { A: 255, R: > 200, G: > 200, B: < 60 }, "ICO: largest frame (64 px PNG) used: " + two.Error);
            string dibIco = Path.Combine(root, "dib.ico");
            File.WriteAllBytes(dibIco, IconStoreIco((48, IconStoreDib(48, Color.Magenta))));
            var dib = ButtonIconStore.Import(dibIco, icons);
            using (var loaded = ButtonIconStore.Load(dib.Key, icons))
                Check(dib.Ok && loaded is not null && loaded.GetPixel(96, 96) is { A: 255, R: > 200, G: < 60, B: > 200 }, "ICO with a 32-bit DIB frame imports: " + dib.Error);
            string broken = Path.Combine(root, "broken.ico");
            byte[] cut = IconStoreIco((48, IconStoreDib(48, Color.Magenta)));
            File.WriteAllBytes(broken, cut[..(cut.Length - 200)]);
            CheckEqual(ButtonIconStore.Import(broken, icons).Error, ButtonIconStore.ErrorUnreadable, "ICO whose frame runs past the end");
            byte[] shortFrame = IconStoreIco((48, IconStoreDib(48, Color.Magenta)[..2000]));
            File.WriteAllBytes(broken, shortFrame);
            CheckEqual(ButtonIconStore.Import(broken, icons).Error, ButtonIconStore.ErrorUnreadable, "ICO whose DIB frame is too short for its size");

            // EXE: the program's own icon (read as data, never run). Skipped quietly when no usable exe is found.
            string?[] programs = [Environment.ProcessPath, Path.Combine(Environment.SystemDirectory, "notepad.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")];
            var exe = programs.Where(path => path is not null && File.Exists(path)).Select(path => ButtonIconStore.Import(path!, icons)).FirstOrDefault(result => result.Ok);
            if (exe.Ok)
                using (var loaded = ButtonIconStore.Load(exe.Key, icons))
                {
                    int seen = 0;
                    for (int y = 0; loaded is not null && y < loaded.Height; y += 4)
                        for (int x = 0; x < loaded.Width; x += 4)
                            if (loaded.GetPixel(x, y).A > 0) seen++;
                    Check(seen > 100, "EXE icon has visible pixels");
                }
            string fakeExe = Path.Combine(root, "fake.exe");
            File.WriteAllBytes(fakeExe, [.. Enumerable.Range(0, 4000).Select(i => (byte)(i * 7))]);
            CheckEqual(ButtonIconStore.Import(fakeExe, icons).Error, ButtonIconStore.ErrorNoIcon, "A file that is no program: no icon");
            string pngExe = Path.Combine(root, "picture.exe");
            File.Copy(wide, pngExe);
            CheckEqual(ButtonIconStore.Import(pngExe, icons).Error, ButtonIconStore.ErrorNoIcon, "A picture named .exe is not decoded as a picture");
            string icoExe = Path.Combine(root, "icon.exe");
            File.WriteAllBytes(icoExe, IconStoreIco((48, IconStoreDib(48, Color.Magenta))));
            CheckEqual(ButtonIconStore.Import(icoExe, icons).Error, ButtonIconStore.ErrorNoIcon, "An ICO named .exe never reaches user32 (no \"MZ\")");
            var pinned = System.Runtime.InteropServices.GCHandle.Alloc(new byte[64], System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                IntPtr at = pinned.AddrOfPinnedObject();
                Check(ButtonIconStore.IsReadable(at, 64), "Readable check: live memory is readable");
                Check(!ButtonIconStore.IsReadable(IntPtr.Zero, 1) && !ButtonIconStore.IsReadable(0x1000, 4) && !ButtonIconStore.IsReadable(at, -1) && !ButtonIconStore.IsReadable(at, 1L << 46),
                    "Readable check: null, the unmapped first page, a negative or a huge size are refused (a resource size past the image never reaches Marshal.Copy)");
            }
            finally { pinned.Free(); }

            // Side chunks are dropped before GDI+ decodes: zTXt, iCCP and unknown chunks (a packed one could unpack to gigabytes).
            byte[] plain = File.ReadAllBytes(wide);
            static byte[] Chunk(string type, int length)
            {
                var chunk = new byte[12 + length];
                BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)length);
                System.Text.Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
                for (int i = 0; i < length; i++) chunk[8 + i] = (byte)(0x78 + i);
                return chunk; // CRC left at 0: the chunk is dropped unread
            }
            byte[] sides = [.. plain[..33], .. Chunk("zTXt", 4000), .. Chunk("iCCP", 3000), .. Chunk("teSt", 50), .. plain[33..]];
            string sidesPath = Path.Combine(root, "sides.png");
            File.WriteAllBytes(sidesPath, sides);
            CheckEqual(ButtonIconStore.Import(sidesPath, icons).Key, first.Key, "PNG with zTXt, iCCP and unknown side chunks imports as the same picture");
            byte[]? core = ButtonIconStore.PngCore(sides);
            Check(core is not null && core.SequenceEqual(ButtonIconStore.PngCore(plain)!) && core.Length < plain.Length + 1, "The side chunks are gone before decoding");
            byte[] longChunk = [.. plain];
            BinaryPrimitives.WriteUInt32BigEndian(longChunk.AsSpan(33), 0x7FFF_FFF0);
            Check(ButtonIconStore.PngCore(longChunk) is null && ButtonIconStore.PngCore(plain[..^12]) is null, "A chunk past the end or no IEND: broken");

            // Bad paths and types.
            File.WriteAllText(Path.Combine(root, "anim.gif"), "GIF89a");
            File.WriteAllText(Path.Combine(root, "notes.txt"), "x");
            File.WriteAllText(Path.Combine(root, "noext"), "x");
            foreach (string name in new[] { "anim.gif", "notes.txt", "noext" })
                CheckEqual(ButtonIconStore.Import(Path.Combine(root, name), icons).Error, ButtonIconStore.ErrorType, "Wrong type: " + name);
            string[] badPaths =
            [
                null!, "", "wide.png", @"..\wide.png", Path.Combine(root, "nothere.png"), Path.Combine(root, "a\tb.png"), root + "\\" + new string('a', 1100) + ".png",
                @"\\.\C:\x.png", @"\\?\C:\x.png", "//./pipe/x.png", wide + ":x.png", Path.Combine(root, "*.png"), Path.Combine(root, "missing", "x.png")
            ];
            foreach (string path in badPaths)
                CheckEqual(ButtonIconStore.Import(path, icons).Error, ButtonIconStore.ErrorNotFound, "Not a usable file: " + (path is null ? "null" : path.Length > 60 ? path[..60] : path));
            CheckEqual(ButtonIconStore.Import(wide, "relative").Error, ButtonIconStore.ErrorSave, "A relative icons folder is refused");

            // Too big and broken pictures.
            CheckEqual(ButtonIconStore.Import(IconStoreFile(root, "long.png", 5000, 10, Color.Red, ImageFormat.Png), icons).Error, ButtonIconStore.ErrorImageTooBig, "5000 x 10 is too big");
            byte[] header = File.ReadAllBytes(wide)[..33];
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16), 100_000);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(20), 100_000);
            File.WriteAllBytes(Path.Combine(root, "bomb.png"), header);
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "bomb.png"), icons).Error, ButtonIconStore.ErrorImageTooBig, "A header claiming 100000 x 100000 is refused before decoding");
            File.WriteAllBytes(Path.Combine(root, "garbage.png"), [.. Enumerable.Range(0, 500).Select(i => (byte)(i * 13 + 5))]);
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "garbage.png"), icons).Error, ButtonIconStore.ErrorUnreadable, "Garbage named .png");
            File.WriteAllBytes(Path.Combine(root, "empty.png"), []);
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "empty.png"), icons).Error, ButtonIconStore.ErrorUnreadable, "Empty file");
            File.WriteAllBytes(Path.Combine(root, "cut.png"), File.ReadAllBytes(wide)[..60]);
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "cut.png"), icons).Error, ButtonIconStore.ErrorUnreadable, "Cut-off PNG");
            File.WriteAllText(Path.Combine(root, "gif.png"), "GIF89a\x01\x00\x01\x00");
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "gif.png"), icons).Error, ButtonIconStore.ErrorUnreadable, "GIF data named .png is not decoded");
            using (var big = File.Create(Path.Combine(root, "huge.png"))) big.SetLength(ButtonIconStore.MaxSourceBytes + 1);
            CheckEqual(ButtonIconStore.Import(Path.Combine(root, "huge.png"), icons).Error, ButtonIconStore.ErrorFileTooBig, "Over 20 MB");

            // Many threads at once: same key, one file, nothing thrown.
            var keys = new string[8];
            Parallel.For(0, keys.Length, i =>
            {
                var result = ButtonIconStore.Import(wide, icons);
                keys[i] = result.Ok ? result.Key : result.Error;
                using var loaded = ButtonIconStore.Load(first.Key, icons);
                ButtonIconStore.List(icons, 10);
            });
            Check(keys.All(key => key == first.Key), "Parallel imports give the same key");
            Check(Directory.GetFiles(icons).All(path => Path.GetFileName(path).Length == 36 && path.EndsWith(".png")), "Only <hash>.png files in the icons folder after all imports (no temp files)");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void TestIconStoreFiles()
    {
        string root = Folder("iconfiles");
        try
        {
            Check(!string.Equals(ButtonIconImages.Folder, ButtonIconStore.DefaultFolder, StringComparison.OrdinalIgnoreCase), "Self tests never use the real icons folder");

            // The key gate.
            string valid = "file:" + IconStoreHex(4);
            Check(ButtonIconStore.IsFileKey(valid) && ButtonIconStore.IsFileKey("file:" + new string('f', 32)), "Valid file keys");
            string[] badKeys =
            [
                null!, "", IconStoreHex(4), "file:", "FILE:" + IconStoreHex(4), "file:" + new string('A', 32), "file:" + new string('a', 31), "file:" + new string('a', 33),
                ("file:" + string.Concat(Enumerable.Repeat("../", 11)))[..37], ("file:" + string.Concat(Enumerable.Repeat(@"..\", 11)))[..37], "file:" + new string('a', 30) + "/a",
                "file:" + new string('g', 32), " file:" + new string('a', 31), "file:" + IconStoreHex(4)[..31] + "\0", "file:C:" + new string('a', 30)
            ];
            foreach (string key in badKeys)
                Check(!ButtonIconStore.IsFileKey(key) && ButtonIconStore.Load(key, root) is null, "Bad key refused: " + (key ?? "null"));
            Check(ButtonIconStore.IsBuiltInKeySyntax("play-pause") && ButtonIconStore.IsBuiltInKeySyntax("a") && ButtonIconStore.IsBuiltInKeySyntax(new string('z', 24)), "Built-in key syntax");
            foreach (string key in new[] { null!, "", new string('z', 25), "Play", "a b", "a_b", "file:x", "a/b", "ä" })
                Check(!ButtonIconStore.IsBuiltInKeySyntax(key), "Not a built-in key: " + (key ?? "null"));

            // Load: only exactly 192 x 192 PNGs up to 2 MB, as a copy not tied to the file.
            using (var small = IconStoreSolid(100, 100, Color.Red)) small.Save(Path.Combine(root, IconStoreHex(1) + ".png"), ImageFormat.Png);
            Check(ButtonIconStore.Load("file:" + IconStoreHex(1), root) is null, "Wrong-size PNG under a valid name: null");
            File.WriteAllBytes(Path.Combine(root, IconStoreHex(2) + ".png"), [1, 2, 3, 4, 5]);
            Check(ButtonIconStore.Load("file:" + IconStoreHex(2), root) is null, "Garbage under a valid name: null");
            using (var big = File.Create(Path.Combine(root, IconStoreHex(3) + ".png"))) big.SetLength(ButtonIconStore.MaxStoredBytes + 1);
            Check(ButtonIconStore.Load("file:" + IconStoreHex(3), root) is null, "Over 2 MB: null");
            string good = Path.Combine(root, IconStoreHex(4) + ".png");
            using (var exact = IconStoreSolid(192, 192, Color.Cyan)) exact.Save(good, ImageFormat.Png);
            using (var one = ButtonIconStore.Load(valid, root))
            using (var two = ButtonIconStore.Load(valid, root))
            {
                Check(one is not null && two is not null && !ReferenceEquals(one, two), "Each Load gives a new bitmap");
                File.Delete(good);
                Check(one is not null && one.GetPixel(5, 5) is { A: 255, G: 255, B: 255, R: 0 }, "The loaded copy works after the file is gone (not tied to it)");
            }
            Check(ButtonIconStore.Load(valid, root) is null, "Missing file: null");
            Check(ButtonIconStore.Load(valid, "relative") is null && ButtonIconStore.Load(valid, Path.Combine(root, "nope")) is null, "Relative or missing folder: null");

            // List: newest first, only <32 lowercase hex>.png directly in the folder.
            string list = Path.Combine(root, "list");
            Directory.CreateDirectory(list);
            var now = DateTime.UtcNow;
            string[] names = [IconStoreHex(10), IconStoreHex(11), IconStoreHex(12)];
            int[] hoursAgo = [3, 1, 2];
            for (int i = 0; i < names.Length; i++)
            {
                string path = Path.Combine(list, names[i] + ".png");
                File.WriteAllBytes(path, [1]);
                File.SetLastWriteTimeUtc(path, now.AddHours(-hoursAgo[i]));
            }
            string[] others = ["notes.txt", new string('A', 32) + ".png", IconStoreHex(13)[..31] + ".png", IconStoreHex(14) + ".png.bak", ".import-x.tmp"];
            foreach (string name in others) File.WriteAllBytes(Path.Combine(list, name), [1]);
            Directory.CreateDirectory(Path.Combine(list, IconStoreHex(15) + ".png"));
            File.WriteAllBytes(Path.Combine(list, IconStoreHex(15) + ".png", IconStoreHex(16) + ".png"), [1]);
            File.WriteAllBytes(Path.Combine(list, ".import-" + IconStoreHex(17) + ".tmp"), [1]);
            CheckEqual(string.Join(",", ButtonIconStore.List(list, 10)), $"file:{names[1]},file:{names[2]},file:{names[0]}", "List: newest first, other files and subfolders left out");
            CheckEqual(ButtonIconStore.List(list, 2).Count, 2, "List: at most max");
            Check(ButtonIconStore.List(list, 0).Count == 0 && ButtonIconStore.List(Path.Combine(root, "nope"), 5).Count == 0 && ButtonIconStore.List("relative", 5).Count == 0, "List: max 0, missing or relative folder gives nothing");

            // Cleanup: only unused <hash>.png files and stale temp files of Import.
            CheckEqual(ButtonIconStore.Cleanup(list, null!), 0, "Cleanup without a key list deletes nothing");
            CheckEqual(ButtonIconStore.Cleanup(list, ["file:" + names[1], "play-pause", "", null!]), 2, "Cleanup deletes the two unused images");
            Check(File.Exists(Path.Combine(list, names[1] + ".png")) && !File.Exists(Path.Combine(list, names[0] + ".png")) && !File.Exists(Path.Combine(list, names[2] + ".png")), "The used image stays");
            Check(others.All(name => File.Exists(Path.Combine(list, name))), "Other files stay");
            Check(File.Exists(Path.Combine(list, IconStoreHex(15) + ".png", IconStoreHex(16) + ".png")), "Subfolders are never touched");
            Check(!File.Exists(Path.Combine(list, ".import-" + IconStoreHex(17) + ".tmp")), "Stale temp file of Import deleted");
            CheckEqual(ButtonIconStore.Cleanup(Path.Combine(root, "nope"), []), 0, "Cleanup of a missing folder");
            CheckEqual(ButtonIconStore.Cleanup("relative", []), 0, "Cleanup of a relative folder");

            // At most 200 stored images (placed as tiny files).
            string cap = Path.Combine(root, "cap");
            Directory.CreateDirectory(cap);
            for (int i = 0; i < ButtonIconStore.MaxStored; i++) File.WriteAllBytes(Path.Combine(cap, IconStoreHex(1000 + i) + ".png"), [1]);
            string source = IconStoreFile(root, "cap.png", 20, 20, Color.Orange, ImageFormat.Png);
            CheckEqual(ButtonIconStore.Import(source, cap).Error, ButtonIconStore.ErrorTooMany, "Full store: error");
            File.Delete(Path.Combine(cap, IconStoreHex(1000) + ".png"));
            Check(ButtonIconStore.Import(source, cap).Ok, "One free place: the import works");
            CheckEqual(Directory.GetFiles(cap).Length, ButtonIconStore.MaxStored, "200 files");

            // The drawing cache holds every stored image at once: 150 images (more than the 60 of the icon page plus a full watch) stay cached.
            string many = Path.Combine(root, "many");
            Directory.CreateDirectory(many);
            byte[] cyan = IconStorePngBytes(ButtonIconStore.Size, Color.Cyan);
            var manyKeys = Enumerable.Range(0, 150).Select(i => "file:" + IconStoreHex(5000 + i)).ToList();
            foreach (string key in manyKeys) File.WriteAllBytes(Path.Combine(many, key[5..] + ".png"), cyan);
            string savedImages = ButtonIconImages.Folder;
            ButtonIconImages.Folder = many;
            try
            {
                Check(manyKeys.All(ButtonIconImages.IsAvailable), "150 stored images load");
                foreach (string key in manyKeys) File.Delete(Path.Combine(many, key[5..] + ".png"));
                Check(manyKeys.All(ButtonIconImages.IsAvailable), "All 150 are still cached (no reload on every frame)");
            }
            finally { ButtonIconImages.Folder = savedImages; }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
