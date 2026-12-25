#:property TargetFramework=net10.0-windows
#:property UseWPF=true
#:property PublishAot=false
// Renders the logo drawings in src/Gift/Themes/Logo.xaml into src/Gift/Assets/gift.ico.
// Run from the repository root:  dotnet run tools/MakeIcon.cs
// Optional: dotnet run tools/MakeIcon.cs -- <preview.png>   also writes a preview sheet.
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

string root = FindRepositoryRoot();
string logoXaml = Path.Combine(root, "src", "Gift", "Themes", "Logo.xaml");
string iconPath = Path.Combine(root, "src", "Gift", "Assets", "gift.ico");
string? previewPath = args.Length > 0 ? args[0] : null;

var thread = new Thread(() =>
{
    ResourceDictionary logo;
    using (var stream = File.OpenRead(logoXaml))
    {
        logo = (ResourceDictionary)XamlReader.Load(stream);
    }

    var large = (Drawing)logo["Logo.Drawing"];
    var small = (Drawing)logo["Logo.DrawingSmall"];
    int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
    var images = sizes.Select(size => Render(size <= 24 ? small : large, size)).ToArray();

    File.WriteAllBytes(iconPath, BuildIco(images));
    Console.WriteLine($"Wrote {iconPath} ({new FileInfo(iconPath).Length} bytes)");

    if (previewPath is not null)
    {
        SavePreview(images, previewPath);
        Console.WriteLine($"Wrote {previewPath}");
    }
});
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Gift.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Run this from inside the Gift repository.");
}

static BitmapSource Render(Drawing drawing, int size)
{
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
    {
        dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
        dc.DrawDrawing(drawing);
    }

    var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
    bitmap.Render(visual);
    bitmap.Freeze();
    return bitmap;
}

// ICO with 32-bit BMP entries below 256 px (most compatible) and a PNG entry for 256 px.
static byte[] BuildIco(BitmapSource[] images)
{
    var entries = images.Select(image => image.PixelWidth >= 256 ? EncodePng(image) : EncodeDib(image)).ToArray();
    using var output = new MemoryStream();
    using var writer = new BinaryWriter(output);
    writer.Write((short)0);
    writer.Write((short)1);
    writer.Write((short)images.Length);
    int offset = 6 + 16 * images.Length;
    for (int i = 0; i < images.Length; i++)
    {
        int size = images[i].PixelWidth;
        writer.Write((byte)(size >= 256 ? 0 : size));
        writer.Write((byte)(size >= 256 ? 0 : size));
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(entries[i].Length);
        writer.Write(offset);
        offset += entries[i].Length;
    }

    foreach (var entry in entries)
    {
        writer.Write(entry);
    }

    return output.ToArray();
}

static byte[] EncodePng(BitmapSource image)
{
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(image));
    using var stream = new MemoryStream();
    encoder.Save(stream);
    return stream.ToArray();
}

static byte[] EncodeDib(BitmapSource image)
{
    int size = image.PixelWidth;
    var pixels = new byte[size * size * 4];
    // ICO wants straight (not premultiplied) alpha.
    new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
    int maskStride = (size + 31) / 32 * 4;

    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write(40);
    writer.Write(size);
    writer.Write(size * 2); // XOR bitmap + AND mask
    writer.Write((short)1);
    writer.Write((short)32);
    writer.Write(0);
    writer.Write(size * size * 4 + maskStride * size);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    writer.Write(0);
    for (int y = size - 1; y >= 0; y--)
    {
        writer.Write(pixels, y * size * 4, size * 4); // bottom-up rows
    }

    writer.Write(new byte[maskStride * size]); // transparency comes from the alpha channel
    return stream.ToArray();
}

static void SavePreview(BitmapSource[] images, string path)
{
    int width = images.Sum(i => i.PixelWidth + 12) + 12;
    int height = 2 * (256 + 24);
    var visual = new DrawingVisual();
    using (var dc = visual.RenderOpen())
    {
        foreach (var (color, row) in new[] { (Color.FromRgb(0xF3, 0xF3, 0xF3), 0), (Color.FromRgb(0x20, 0x20, 0x20), 1) })
        {
            dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, row * (256 + 24), width, 256 + 24));
            double x = 12;
            foreach (var image in images)
            {
                dc.DrawImage(image, new Rect(x, row * (256 + 24) + 12 + 256 - image.PixelHeight, image.PixelWidth, image.PixelHeight));
                x += image.PixelWidth + 12;
            }
        }
    }

    var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
    bitmap.Render(visual);
    var encoder = new PngBitmapEncoder();
    encoder.Frames.Add(BitmapFrame.Create(bitmap));
    using var stream = File.Create(path);
    encoder.Save(stream);
}
