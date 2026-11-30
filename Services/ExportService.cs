using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Keepsake.Common;
using Keepsake.Models.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using QDocument = QuestPDF.Fluent.Document;
using WDocument = DocumentFormat.OpenXml.Wordprocessing.Document;

namespace Keepsake.Services;

public sealed class ExportService : IExportService
{
    private const string PdfContentType = "application/pdf";
    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private readonly IJournalService _journals;
    private readonly IEntryService _entries;
    private readonly IPhotoService _photos;

    public ExportService(IJournalService journals, IEntryService entries, IPhotoService photos)
    {
        _journals = journals;
        _entries = entries;
        _photos = photos;
    }

    public async Task<ServiceResult<ExportFile>> ExportEntryPdfAsync(Guid entryId)
    {
        var payload = await LoadEntryBundleAsync(entryId);
        if (!payload.Success || payload.Data is null)
        {
            return ServiceResult<ExportFile>.Fail(payload.ErrorMessage ?? "Could not load entry.");
        }

        var (journalTitle, entry, photos) = payload.Data;
        return TryBuildFile($"{Slugify(entry.Title)}.pdf", PdfContentType, () => BuildPdf(journalTitle, [(entry, photos)]));
    }

    public async Task<ServiceResult<ExportFile>> ExportEntryDocxAsync(Guid entryId)
    {
        var payload = await LoadEntryBundleAsync(entryId);
        if (!payload.Success || payload.Data is null)
        {
            return ServiceResult<ExportFile>.Fail(payload.ErrorMessage ?? "Could not load entry.");
        }

        var (journalTitle, entry, photos) = payload.Data;
        return TryBuildFile($"{Slugify(entry.Title)}.docx", DocxContentType, () => BuildDocx(journalTitle, [(entry, photos)]));
    }

    public async Task<ServiceResult<ExportFile>> ExportJournalPdfAsync(Guid journalId)
    {
        var payload = await LoadJournalBundleAsync(journalId);
        if (!payload.Success || payload.Data is null)
        {
            return ServiceResult<ExportFile>.Fail(payload.ErrorMessage ?? "Could not load journal.");
        }

        var (journal, items) = payload.Data;
        return TryBuildFile($"{Slugify(journal.Title)}.pdf", PdfContentType, () => BuildPdf(journal.Title, items));
    }

    public async Task<ServiceResult<ExportFile>> ExportJournalDocxAsync(Guid journalId)
    {
        var payload = await LoadJournalBundleAsync(journalId);
        if (!payload.Success || payload.Data is null)
        {
            return ServiceResult<ExportFile>.Fail(payload.ErrorMessage ?? "Could not load journal.");
        }

        var (journal, items) = payload.Data;
        return TryBuildFile($"{Slugify(journal.Title)}.docx", DocxContentType, () => BuildDocx(journal.Title, items));
    }

    private static ServiceResult<ExportFile> TryBuildFile(string fileName, string contentType, Func<byte[]> build)
    {
        try
        {
            return ServiceResult<ExportFile>.Ok(new ExportFile
            {
                FileName = fileName,
                ContentType = contentType,
                Bytes = build()
            });
        }
        catch (Exception ex)
        {
            return ServiceResult<ExportFile>.Fail($"Could not generate export file: {ex.Message}");
        }
    }

    private async Task<ServiceResult<EntryBundle>> LoadEntryBundleAsync(Guid entryId)
    {
        var entryRes = await _entries.GetByIdAsync(entryId);
        if (!entryRes.Success || entryRes.Data is null)
        {
            return ServiceResult<EntryBundle>.Fail(entryRes.ErrorMessage ?? "Entry not found.");
        }

        var entry = entryRes.Data;
        var journalRes = await _journals.GetByIdAsync(entry.JournalId);
        var journalTitle = journalRes.Success && journalRes.Data is not null ? journalRes.Data.Title : "Journal";

        var photosRes = await _photos.GetForEntryAsync(entryId);
        if (!photosRes.Success || photosRes.Data is null)
        {
            return ServiceResult<EntryBundle>.Fail(photosRes.ErrorMessage ?? "Could not load entry photos.");
        }

        var downloaded = await DownloadPhotosAsync(photosRes.Data);
        if (!downloaded.Success || downloaded.Data is null)
        {
            return ServiceResult<EntryBundle>.Fail(downloaded.ErrorMessage ?? "Could not download photos.");
        }

        return ServiceResult<EntryBundle>.Ok(new EntryBundle(journalTitle, entry, downloaded.Data));
    }

    private async Task<ServiceResult<JournalBundle>> LoadJournalBundleAsync(Guid journalId)
    {
        var journalRes = await _journals.GetByIdAsync(journalId);
        if (!journalRes.Success || journalRes.Data is null)
        {
            return ServiceResult<JournalBundle>.Fail(journalRes.ErrorMessage ?? "Journal not found.");
        }

        var entriesRes = await _entries.GetAllByJournalAsync(journalId);
        if (!entriesRes.Success || entriesRes.Data is null)
        {
            return ServiceResult<JournalBundle>.Fail(entriesRes.ErrorMessage ?? "Could not load journal entries.");
        }

        if (entriesRes.Data.Count == 0)
        {
            return ServiceResult<JournalBundle>.Fail("Add at least one entry before exporting this journal.");
        }

        var entryIds = entriesRes.Data.Select(e => e.Id).ToList();
        var photosMapRes = await _photos.GetForEntriesAsync(entryIds);
        if (!photosMapRes.Success || photosMapRes.Data is null)
        {
            return ServiceResult<JournalBundle>.Fail(photosMapRes.ErrorMessage ?? "Could not load journal photos.");
        }

        var items = new List<(Entry Entry, List<DownloadedPhoto> Photos)>();
        foreach (var entry in entriesRes.Data)
        {
            var entryPhotos = photosMapRes.Data.GetValueOrDefault(entry.Id, []);
            var downloaded = await DownloadPhotosAsync(entryPhotos);
            if (!downloaded.Success || downloaded.Data is null)
            {
                return ServiceResult<JournalBundle>.Fail(downloaded.ErrorMessage ?? "Could not download photos.");
            }
            items.Add((entry, downloaded.Data));
        }

        return ServiceResult<JournalBundle>.Ok(new JournalBundle(journalRes.Data, items));
    }

    private async Task<ServiceResult<List<DownloadedPhoto>>> DownloadPhotosAsync(List<EntryPhoto> photos)
    {
        if (photos.Count == 0) return ServiceResult<List<DownloadedPhoto>>.Ok([]);

        var tasks = photos.Select(async photo =>
        {
            var bytesResult = await _photos.DownloadBytesAsync(photo.StoragePath);
            return (Photo: photo, Result: bytesResult);
        });

        var completed = await Task.WhenAll(tasks);
        var list = new List<DownloadedPhoto>();
        foreach (var item in completed)
        {
            if (!item.Result.Success || item.Result.Data is null)
            {
                return ServiceResult<List<DownloadedPhoto>>.Fail(
                    item.Result.ErrorMessage ?? $"Could not download photo {item.Photo.FileName}.");
            }
            list.Add(new DownloadedPhoto(item.Photo, item.Result.Data));
        }

        return ServiceResult<List<DownloadedPhoto>>.Ok(list);
    }

    private static byte[] BuildPdf(string journalTitle, IReadOnlyList<(Entry Entry, List<DownloadedPhoto> Photos)> entries)
    {
        var doc = QDocument.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.8f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontFamily("Arial").FontSize(11.5f).LineHeight(1.5f).FontColor("#141B24"));

                page.Header()
                    .BorderBottom(1)
                    .BorderColor("#D1D8E0")
                    .PaddingBottom(6)
                    .Row(row =>
                    {
                        row.RelativeItem().Text($"Keepsake · {journalTitle}").FontSize(9.5f).FontColor("#4B5868");
                        row.ConstantItem(140).AlignRight().Text(Dates.ShortDate(DateTimeOffset.UtcNow)).FontSize(9.5f).FontColor("#4B5868");
                    });

                page.Content().PaddingTop(14).Column(column =>
                {
                    column.Spacing(10);

                    for (var i = 0; i < entries.Count; i++)
                    {
                        var (entry, photos) = entries[i];
                        if (i > 0)
                        {
                            column.Item().PageBreak();
                        }

                        column.Item().Text(entry.Title).FontFamily("Georgia").FontSize(20).SemiBold().FontColor("#141B24");
                        column.Item().Text($"{Dates.ShortDateTime(entry.CreatedAt)} · {Labels.Count(entry.WordCount, "word", "words")}")
                            .FontSize(9.5f).FontColor("#4B5868");

                        column.Item().LineHorizontal(0.75f).LineColor("#D1D8E0");

                        var photoById = photos.ToDictionary(p => p.Meta.Id);
                        var renderedPhotos = new HashSet<Guid>();
                        var blocks = HtmlContentHelper.ParseBlocks(entry.ContentHtml);

                        if (blocks.Count == 0 && photos.Count == 0)
                        {
                            column.Item().Text("(Empty entry)").Italic().FontColor("#4B5868");
                        }
                        else
                        {
                            foreach (var block in blocks)
                            {
                                if (block.Kind == ExportBlockKind.Image && block.PhotoId is { } photoId
                                    && photoById.TryGetValue(photoId, out var inlinePhoto))
                                {
                                    renderedPhotos.Add(photoId);
                                    RenderPdfPhoto(column, inlinePhoto, block.Caption);
                                    continue;
                                }

                                var topPad = block.Kind switch
                                {
                                    ExportBlockKind.Heading1 => 8f,
                                    ExportBlockKind.Heading2 => 6f,
                                    _ => 2f
                                };

                                column.Item().PaddingTop(topPad).Text(text =>
                                {
                                    foreach (var run in block.Runs)
                                    {
                                        var span = text.Span(run.Text)
                                            .FontFamily(MapFontName(run.Font))
                                            .FontSize(run.FontSizePt);
                                        if (run.Bold) span.Bold();
                                    }
                                });
                            }

                            foreach (var photo in photos.Where(p => !renderedPhotos.Contains(p.Meta.Id)))
                            {
                                RenderPdfPhoto(column, photo, null);
                            }
                        }
                    }
                });

                page.Footer()
                    .BorderTop(1)
                    .BorderColor("#D1D8E0")
                    .PaddingTop(6)
                    .AlignCenter()
                    .Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(9).FontColor("#4B5868"));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
            });
        });

        return doc.GeneratePdf();
    }

    private static void RenderPdfPhoto(ColumnDescriptor column, DownloadedPhoto photo, string? captionOverride)
    {
        column.Item().PaddingTop(8).PaddingBottom(4).Column(photoCol =>
        {
            photoCol.Spacing(4);
            photoCol.Item().MaxWidth(450).Image(photo.Bytes).FitArea();
            var label = !string.IsNullOrWhiteSpace(captionOverride)
                ? captionOverride
                : !string.IsNullOrWhiteSpace(photo.Meta.Caption)
                    ? photo.Meta.Caption
                    : photo.Meta.FileName;
            photoCol.Item().Text(label).FontSize(9f).FontColor("#4B5868");
        });
    }

    private static byte[] BuildDocx(string journalTitle, IReadOnlyList<(Entry Entry, List<DownloadedPhoto> Photos)> entries)
    {
        using var stream = new MemoryStream();
        using (var wordDoc = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            var mainPart = wordDoc.AddMainDocumentPart();
            mainPart.Document = new WDocument(new Body());
            var body = mainPart.Document.Body!;

            uint imageCounter = 1;

            body.AppendChild(CreateStyledParagraph(
                $"Keepsake · {journalTitle}",
                bold: true,
                fontSizePt: 10f,
                font: ExportFont.Sans,
                colorHex: "4B5868",
                spaceAfterTwips: "160"));

            for (var i = 0; i < entries.Count; i++)
            {
                var (entry, photos) = entries[i];
                if (i > 0)
                {
                    body.AppendChild(new Paragraph(new Run(new Break { Type = BreakValues.Page })));
                }

                body.AppendChild(CreateStyledParagraph(
                    entry.Title,
                    bold: true,
                    fontSizePt: 20f,
                    font: ExportFont.Serif,
                    colorHex: "141B24",
                    spaceAfterTwips: "60"));

                body.AppendChild(CreateStyledParagraph(
                    $"{Dates.ShortDateTime(entry.CreatedAt)} · {Labels.Count(entry.WordCount, "word", "words")}",
                    bold: false,
                    fontSizePt: 9.5f,
                    font: ExportFont.Sans,
                    colorHex: "4B5868",
                    spaceAfterTwips: "180"));

                var photoById = photos.ToDictionary(p => p.Meta.Id);
                var renderedPhotos = new HashSet<Guid>();
                var blocks = HtmlContentHelper.ParseBlocks(entry.ContentHtml);

                if (blocks.Count == 0 && photos.Count == 0)
                {
                    body.AppendChild(CreateStyledParagraph("(Empty entry)", false, 11f, ExportFont.Sans, "4B5868", "120"));
                }
                else
                {
                    foreach (var block in blocks)
                    {
                        if (block.Kind == ExportBlockKind.Image && block.PhotoId is { } photoId
                            && photoById.TryGetValue(photoId, out var inlinePhoto))
                        {
                            renderedPhotos.Add(photoId);
                            AppendDocxImage(mainPart, body, inlinePhoto, imageCounter++, block.Caption);
                            continue;
                        }

                        var spaceAfter = block.Kind switch
                        {
                            ExportBlockKind.Heading1 => "140",
                            ExportBlockKind.Heading2 => "110",
                            _ => "120"
                        };

                        var p = new Paragraph(new ParagraphProperties(
                            new SpacingBetweenLines { After = spaceAfter, Line = "300", LineRule = LineSpacingRuleValues.Auto }));

                        foreach (var runModel in block.Runs)
                        {
                            var runProps = new RunProperties(
                                new RunFonts { Ascii = MapFontName(runModel.Font), HighAnsi = MapFontName(runModel.Font) },
                                new DocumentFormat.OpenXml.Wordprocessing.FontSize
                                {
                                    Val = ((int)Math.Round(runModel.FontSizePt * 2)).ToString()
                                },
                                new DocumentFormat.OpenXml.Wordprocessing.Color { Val = "141B24" });

                            if (runModel.Bold)
                            {
                                runProps.AppendChild(new Bold());
                            }

                            var run = new Run(runProps);
                            var lines = runModel.Text.Split('\n');
                            for (var lineIdx = 0; lineIdx < lines.Length; lineIdx++)
                            {
                                if (lineIdx > 0) run.AppendChild(new Break());
                                if (!string.IsNullOrEmpty(lines[lineIdx]))
                                {
                                    run.AppendChild(new Text(lines[lineIdx]) { Space = SpaceProcessingModeValues.Preserve });
                                }
                            }
                            p.AppendChild(run);
                        }

                        body.AppendChild(p);
                    }

                    foreach (var photo in photos.Where(p => !renderedPhotos.Contains(p.Meta.Id)))
                    {
                        AppendDocxImage(mainPart, body, photo, imageCounter++, null);
                    }
                }
            }

            mainPart.Document.Save();
        }

        return stream.ToArray();
    }

    private static Paragraph CreateStyledParagraph(
        string text,
        bool bold,
        float fontSizePt,
        ExportFont font,
        string colorHex,
        string spaceAfterTwips)
    {
        var runProps = new RunProperties(
            new RunFonts { Ascii = MapFontName(font), HighAnsi = MapFontName(font) },
            new DocumentFormat.OpenXml.Wordprocessing.FontSize { Val = ((int)Math.Round(fontSizePt * 2)).ToString() },
            new DocumentFormat.OpenXml.Wordprocessing.Color { Val = colorHex });

        if (bold) runProps.AppendChild(new Bold());

        return new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines { After = spaceAfterTwips }),
            new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static void AppendDocxImage(MainDocumentPart mainPart, Body body, DownloadedPhoto photo, uint docPropId, string? captionOverride)
    {
        var partType = photo.Meta.ContentType.ToLowerInvariant() switch
        {
            "image/png" => ImagePartType.Png,
            "image/webp" => new PartTypeInfo("image/webp", ".webp"),
            _ => ImagePartType.Jpeg
        };

        var imagePart = mainPart.AddImagePart(partType);
        using (var imgStream = new MemoryStream(photo.Bytes))
        {
            imagePart.FeedData(imgStream);
        }

        var relationshipId = mainPart.GetIdOfPart(imagePart);
        var (pxW, pxH) = ImageDimensions.Read(photo.Bytes);

        // Fit image cleanly within 6.0 inches (5,486,400 EMUs) preserving original aspect ratio.
        const long maxWidthEmu = 5_486_400L;
        const long emusPerPixel = 9525L;
        var widthEmu = Math.Min(maxWidthEmu, pxW * emusPerPixel);
        var heightEmu = (long)Math.Round((double)widthEmu * pxH / Math.Max(1, pxW));

        var drawing = new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = widthEmu, Cy = heightEmu },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = docPropId, Name = photo.Meta.FileName },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = docPropId, Name = photo.Meta.FileName },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = widthEmu, Cy = heightEmu }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });

        body.AppendChild(new Paragraph(
            new ParagraphProperties(new SpacingBetweenLines { Before = "120", After = "60" }),
            new Run(drawing)));

        var caption = !string.IsNullOrWhiteSpace(captionOverride)
            ? captionOverride
            : !string.IsNullOrWhiteSpace(photo.Meta.Caption)
                ? photo.Meta.Caption
                : photo.Meta.FileName;
        body.AppendChild(CreateStyledParagraph(caption, false, 9f, ExportFont.Sans, "4B5868", "160"));
    }

    private static string MapFontName(ExportFont font) => font switch
    {
        ExportFont.Serif => "Georgia",
        ExportFont.Mono => "Courier New",
        _ => "Arial"
    };

    private static string Slugify(string value)
    {
        var sb = new StringBuilder();
        foreach (var ch in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        return string.IsNullOrEmpty(slug) ? "keepsake-export" : slug;
    }

    private sealed record DownloadedPhoto(EntryPhoto Meta, byte[] Bytes);
    private sealed record EntryBundle(string JournalTitle, Entry Entry, List<DownloadedPhoto> Photos);
    private sealed record JournalBundle(Journal Journal, List<(Entry Entry, List<DownloadedPhoto> Photos)> Entries);
}
