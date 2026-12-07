using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Ganss.Xss;
using Keepsake.Models.Entities;

namespace Keepsake.Common;

public enum ExportBlockKind { Paragraph, Heading1, Heading2, Image }
public enum ExportFont { Sans, Serif, Mono }

public sealed record ExportRun(string Text, bool Bold, float FontSizePt, ExportFont Font);
public sealed record ExportBlock(
    ExportBlockKind Kind,
    IReadOnlyList<ExportRun> Runs,
    Guid? PhotoId = null,
    string? Caption = null);

/// <summary>
/// Sanitizes rich-text entry HTML against a minimal whitelist before saving and before rendering,
/// and hydrates short-lived signed URLs for inline mounted photos by photo ID.
/// </summary>
public static class HtmlContentHelper
{
    public static readonly IReadOnlyList<(string Label, string CssValue)> CuratedFonts =
    [
        ("Serif", "\"Literata\", Georgia, serif"),
        ("Sans", "\"Hanken Grotesk\", ui-sans-serif, system-ui, sans-serif"),
        ("Handwritten", "\"Caveat\", cursive"),
        ("Typewriter", "\"Courier Prime\", ui-monospace, Menlo, monospace")
    ];

    public static readonly IReadOnlyList<(string Label, string CssValue)> CuratedSizes =
    [
        ("12", "12px"),
        ("14", "14px"),
        ("16", "16px"),
        ("18", "18px"),
        ("20", "20px"),
        ("24", "24px"),
        ("28", "28px"),
        ("32", "32px")
    ];

    private static readonly HtmlSanitizer Sanitizer = BuildSanitizer();
    private static readonly HtmlParser Parser = new();

    private static HtmlSanitizer BuildSanitizer()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var tag in new[] { "p", "br", "strong", "b", "h1", "h2", "div", "span", "figure", "figcaption", "img" })
        {
            s.AllowedTags.Add(tag);
        }

        // Never persist img[src] so base64 data URIs and expiring signed URL tokens cannot enter Postgres.
        s.AllowedAttributes.Clear();
        s.AllowedAttributes.Add("style");
        s.AllowedAttributes.Add("data-photo-id");
        s.AllowedAttributes.Add("data-wrap");
        s.AllowedAttributes.Add("alt");

        s.AllowedCssProperties.Clear();
        s.AllowedCssProperties.Add("font-size");
        s.AllowedCssProperties.Add("font-family");

        s.AllowedSchemes.Clear();
        return s;
    }

    public static string SanitizeForSave(string? rawHtml) =>
        Sanitizer.Sanitize(rawHtml ?? string.Empty).Trim();

    public static string SanitizeForRender(string? storedHtml) =>
        Sanitizer.Sanitize(storedHtml ?? string.Empty);

    public static string HydratePhotoUrls(string? sanitizedHtml, IReadOnlyList<EntryPhoto> photos)
    {
        var clean = SanitizeForRender(sanitizedHtml);
        if (string.IsNullOrWhiteSpace(clean)) return string.Empty;

        var photoById = photos.ToDictionary(p => p.Id.ToString("D"), StringComparer.OrdinalIgnoreCase);
        var doc = Parser.ParseDocument(clean);
        var body = doc.Body;
        if (body is null) return clean;

        foreach (var uiEl in body.QuerySelectorAll("[data-editor-ui]").ToList())
        {
            uiEl.Remove();
        }

        foreach (var img in body.QuerySelectorAll("img").ToList())
        {
            var id = img.GetAttribute("data-photo-id")
                     ?? img.ParentElement?.GetAttribute("data-photo-id");

            if (string.IsNullOrWhiteSpace(id)
                || !photoById.TryGetValue(id, out var photo)
                || string.IsNullOrWhiteSpace(photo.SignedUrl))
            {
                var parentFigure = img.Closest("figure");
                if (parentFigure is not null) parentFigure.Remove();
                else img.Remove();
                continue;
            }

            img.SetAttribute("src", photo.SignedUrl);
            img.SetAttribute("data-photo-id", photo.Id.ToString("D"));
            if (string.IsNullOrWhiteSpace(img.GetAttribute("alt")))
            {
                img.SetAttribute("alt", string.IsNullOrWhiteSpace(photo.Caption) ? photo.FileName : photo.Caption);
            }
        }

        foreach (var fig in body.QuerySelectorAll("figure").ToList())
        {
            if (fig.QuerySelector("img") is null)
            {
                fig.Remove();
            }
        }

        return body.InnerHtml;
    }

    public static HashSet<Guid> ExtractPhotoIds(string? html)
    {
        var ids = new HashSet<Guid>();
        if (string.IsNullOrWhiteSpace(html)) return ids;

        var doc = Parser.ParseDocument(html);
        if (doc.Body is null) return ids;

        foreach (var el in doc.Body.QuerySelectorAll("[data-photo-id]"))
        {
            if (Guid.TryParse(el.GetAttribute("data-photo-id"), out var id))
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var doc = Parser.ParseDocument(html);
        if (doc.Body is null) return string.Empty;

        foreach (var nonProse in doc.Body.QuerySelectorAll("figure, [data-editor-ui]").ToList())
        {
            nonProse.Remove();
        }

        var text = doc.Body.TextContent ?? string.Empty;
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static int CountWords(string? html)
    {
        var text = ToPlainText(html);
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    public static string Excerpt(string? html, int maxLength = 140)
    {
        var text = ToPlainText(html);
        if (string.IsNullOrWhiteSpace(text))
        {
            var photoCount = ExtractPhotoIds(html).Count;
            return photoCount > 0 ? Labels.Count(photoCount, "mounted photo", "mounted photos") : string.Empty;
        }
        if (text.Length <= maxLength) return text;
        return text[..maxLength].TrimEnd() + "...";
    }

    public static IReadOnlyList<ExportBlock> ParseBlocks(string? rawHtml)
    {
        var clean = SanitizeForRender(rawHtml);
        if (string.IsNullOrWhiteSpace(clean)) return [];

        var doc = Parser.ParseDocument(clean);
        var body = doc.Body;
        if (body is null) return [];

        var blocks = new List<ExportBlock>();
        var looseRuns = new List<ExportRun>();

        void FlushLoose()
        {
            if (looseRuns.Count == 0) return;
            blocks.Add(new ExportBlock(ExportBlockKind.Paragraph, looseRuns.ToList()));
            looseRuns.Clear();
        }

        foreach (var child in body.ChildNodes)
        {
            if (TryReadPhotoBlock(child, out var imageBlock))
            {
                FlushLoose();
                blocks.Add(imageBlock);
                continue;
            }

            if (child is IElement el && el.TagName is "H1" or "H2" or "P" or "DIV")
            {
                FlushLoose();
                var kind = el.TagName switch
                {
                    "H1" => ExportBlockKind.Heading1,
                    "H2" => ExportBlockKind.Heading2,
                    _ => ExportBlockKind.Paragraph
                };
                var baseSize = kind switch
                {
                    ExportBlockKind.Heading1 => 17f,
                    ExportBlockKind.Heading2 => 13.5f,
                    _ => 11.5f
                };
                var baseBold = kind != ExportBlockKind.Paragraph;
                var baseFont = kind == ExportBlockKind.Paragraph ? ExportFont.Sans : ExportFont.Serif;

                var runs = new List<ExportRun>();
                foreach (var grand in el.ChildNodes)
                {
                    if (TryReadPhotoBlock(grand, out var nestedImage))
                    {
                        if (runs.Count > 0)
                        {
                            blocks.Add(new ExportBlock(kind, runs.ToList()));
                            runs.Clear();
                        }
                        blocks.Add(nestedImage);
                    }
                    else
                    {
                        CollectInlineRuns(grand, baseBold, baseSize, baseFont, runs);
                    }
                }

                if (runs.Count > 0)
                {
                    blocks.Add(new ExportBlock(kind, runs));
                }
            }
            else
            {
                CollectInlineRuns(child, bold: false, fontSizePt: 11.5f, ExportFont.Sans, looseRuns);
            }
        }

        FlushLoose();
        return blocks;
    }

    private static bool TryReadPhotoBlock(INode node, out ExportBlock block)
    {
        block = default!;
        if (node is not IElement el) return false;

        if (el.TagName == "FIGURE" || el.TagName == "IMG")
        {
            var rawId = el.GetAttribute("data-photo-id")
                        ?? el.QuerySelector("img[data-photo-id]")?.GetAttribute("data-photo-id");

            if (!Guid.TryParse(rawId, out var photoId)) return false;

            var caption = el.TagName == "FIGURE"
                ? el.QuerySelector("figcaption")?.TextContent?.Trim()
                : el.GetAttribute("alt")?.Trim();

            block = new ExportBlock(ExportBlockKind.Image, [], photoId, string.IsNullOrWhiteSpace(caption) ? null : caption);
            return true;
        }

        return false;
    }

    private static void CollectInlineRuns(
        INode node,
        bool bold,
        float fontSizePt,
        ExportFont font,
        List<ExportRun> output)
    {
        if (node is IText textNode)
        {
            var text = textNode.Data.Replace("\r", string.Empty);
            if (!string.IsNullOrEmpty(text))
            {
                output.Add(new ExportRun(text, bold, fontSizePt, font));
            }
            return;
        }

        if (node is not IElement element) return;

        if (element.TagName is "FIGURE" or "IMG" or "BUTTON") return;

        if (element.TagName == "BR")
        {
            output.Add(new ExportRun("\n", bold, fontSizePt, font));
            return;
        }

        var nextBold = bold || element.TagName is "STRONG" or "B";
        var nextSize = fontSizePt;
        var nextFont = font;

        var style = element.GetAttribute("style");
        if (!string.IsNullOrWhiteSpace(style))
        {
            foreach (var declaration in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = declaration.IndexOf(':');
                if (colon <= 0) continue;

                var prop = declaration[..colon].Trim().ToLowerInvariant();
                var val = declaration[(colon + 1)..].Trim();

                if (prop == "font-size")
                {
                    nextSize = ParseFontSizePt(val, nextSize);
                }
                else if (prop == "font-family")
                {
                    nextFont = ParseFontFamily(val, nextFont);
                }
            }
        }

        foreach (var child in element.ChildNodes)
        {
            CollectInlineRuns(child, nextBold, nextSize, nextFont, output);
        }
    }

    private static float ParseFontSizePt(string cssValue, float fallback)
    {
        var lower = cssValue.ToLowerInvariant().Replace("px", string.Empty).Trim();
        if (!float.TryParse(lower, NumberStyles.Float, CultureInfo.InvariantCulture, out var px))
        {
            return fallback;
        }

        // Convert CSS px (96 dpi) to typographic pt (72 dpi) with sensible bounds.
        var pt = px * 0.75f;
        return Math.Clamp(pt, 9f, 26f);
    }

    private static ExportFont ParseFontFamily(string cssValue, ExportFont fallback)
    {
        var lower = cssValue.ToLowerInvariant();
        if (lower.Contains("courier") || lower.Contains("mono") || lower.Contains("menlo") || lower.Contains("consolas") || lower.Contains("typewriter"))
            return ExportFont.Mono;
        if (lower.Contains("literata") || lower.Contains("source serif") || lower.Contains("georgia") || lower.Contains("caveat") || (lower.Contains("serif") && !lower.Contains("sans-serif")))
            return ExportFont.Serif;
        if (lower.Contains("instrument") || lower.Contains("onest") || lower.Contains("sans"))
            return ExportFont.Sans;
        return fallback;
    }
}
