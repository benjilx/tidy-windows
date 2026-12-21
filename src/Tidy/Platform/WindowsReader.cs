#if WINDOWS
using Tidy.Core;
using Windows.Data.Pdf;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Tidy.Platform;

/// Reads the words in pictures and PDFs with the text reader built into Windows. Nothing leaves the PC.
public sealed class WindowsReader : IPageReader
{
    const uint LongestSide = 2400;
    readonly OcrEngine? _reader = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));

    /// Whether Windows has a text reader for any of your languages. Without one, names stay as they are.
    public bool CanRead => _reader is not null;

    public async Task<IReadOnlyList<TextLine>?> ReadImage(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read, StorageOpenOptions.AllowReadersAndWriters);
        return await Read(stream);
    }

    public async Task<IReadOnlyList<TextLine>?> ReadPdf(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        var doc = await PdfDocument.LoadFromFileAsync(file);
        if (doc.PageCount == 0) return null;
        using var page = doc.GetPage(0);
        using var picture = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(picture, new PdfPageRenderOptions { DestinationWidth = 1700 });
        return await Read(picture);
    }

    async Task<IReadOnlyList<TextLine>?> Read(IRandomAccessStream stream)
    {
        if (_reader is null) return null;
        var picture = await BitmapDecoder.CreateAsync(stream);
        var most = Math.Min(LongestSide, OcrEngine.MaxImageDimension);
        var scale = Math.Min(1.0, (double)most / Math.Max(picture.PixelWidth, picture.PixelHeight));
        var fit = new BitmapTransform
        {
            ScaledWidth = Math.Max(1, (uint)(picture.PixelWidth * scale)), ScaledHeight = Math.Max(1, (uint)(picture.PixelHeight * scale)),
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        using var bitmap = await picture.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, fit, ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        double w = bitmap.PixelWidth, h = bitmap.PixelHeight;
        var read = await _reader.RecognizeAsync(bitmap);
        return [.. read.Lines.Where(l => l.Words.Count > 0).Select(l => new TextLine(l.Text, l.Words.Max(x => x.BoundingRect.Height) / h, l.Words.Min(x => x.BoundingRect.Top) / h, l.Words[0].BoundingRect.Left / w))];
    }
}
#endif
