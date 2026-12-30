using DegPortal.Api.Data;
using QRCoder;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DegPortal.Api.Certificates;

/// <summary>PDF сертификата по макету (A4, альбомная, цвета DEG). Язык - язык курса.</summary>
public static class CertificatePdf
{
    private const string Violet = "#4B00A8";
    private const string Tint = "#ECECFF";
    private const string Text = "#26262C";
    private const string Muted = "#5C5960";
    private const string Border = "#D9D6EF";
    private const string Sans = "DejaVu Sans";
    private const string Serif = "DejaVu Serif";

    private record Labels(
        string Title, string Certifies, string Completed, string HoursFmt, string Signed, string SignedLegal,
        string Teacher, string Director, string IssueDate, string Verify, string Dates);

    private static readonly Dictionary<string, Labels> L = new()
    {
        ["ru"] = new("СЕРТИФИКАТ", "настоящим подтверждается, что", "успешно окончил(а) курс",
            "в объёме {0} академических часов", "Подписано ЭЦП", "Подписано ЭЦП юрлица",
            "Преподаватель", "Генеральный директор", "Дата выдачи", "Проверить подлинность", "Сроки обучения"),
        ["kk"] = new("СЕРТИФИКАТ", "осы сертификат мынаны растайды:", "курсын сәтті аяқтады",
            "{0} академиялық сағат көлемінде", "ЭЦҚ-мен қол қойылды", "Заңды тұлғаның ЭЦҚ-мен қол қойылды",
            "Оқытушы", "Бас директор", "Берілген күні", "Түпнұсқалығын тексеру", "Оқу мерзімі"),
        ["en"] = new("CERTIFICATE", "This is to certify that", "has successfully completed the course",
            "{0} academic hours", "Digitally signed", "Digitally signed (legal entity)",
            "Instructor", "General Director", "Date of issue", "Verify authenticity", "Training period"),
    };

    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) return;
        QuestPDF.Settings.License = LicenseType.Community;
        foreach (var f in new[] { "DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "DejaVuSerif.ttf", "DejaVuSerif-Bold.ttf" })
        {
            var path = Path.Combine("/usr/share/fonts/truetype/dejavu", f);
            if (File.Exists(path)) FontManager.RegisterFont(File.OpenRead(path));
        }
        // Noto Serif встроен в сборку - для сертификатов совместных курсов
        var asm = typeof(CertificatePdf).Assembly;
        foreach (var f in new[] { "font.NotoSerif-Regular", "font.NotoSerif-Bold" })
            using (var s = asm.GetManifestResourceStream(f)!) FontManager.RegisterFont(s);
        _initialized = true;
    }

    /// <summary>Картинка логотипа, встроенная в сборку (Certificates/Logos/имя.png).</summary>
    private static byte[]? Logo(string name)
    {
        using var s = typeof(CertificatePdf).Assembly.GetManifestResourceStream($"logo.{name}");
        if (s is null) return null;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <param name="partnerLogo">Логотип партнёра курса (Course.PartnerLogo). null - обычный сертификат DEG.</param>
    public static byte[] Generate(Certificate c, IReadOnlyList<CertificateSignature> signatures,
        string? partnerLogo = null, string? titleEn = null)
    {
        Init();
        var partner = partnerLogo is null ? null : Logo(partnerLogo);
        var l = L.GetValueOrDefault(c.Language) ?? L["ru"];
        var url = $"https://portal.digitalexgroup.kz/verify/{c.Number}";
        var qr = new PngByteQRCode(new QRCodeGenerator().CreateQrCode(url, QRCodeGenerator.ECCLevel.M)).GetGraphic(10);
        var issued = (c.IssuedAt ?? DateTimeOffset.UtcNow).ToOffset(TimeSpan.FromHours(5)).ToString("dd.MM.yyyy");
        var dates = c.StartDate is { } s && c.EndDate is { } e ? $"{s:dd.MM.yyyy} - {e:dd.MM.yyyy}" : null;

        // Сначала преподаватели, затем директор
        var ordered = signatures.OrderBy(x => x.Role).ThenBy(x => x.SignedAt).ToList();

        // Совместный курс на русском - двуязычный сертификат с рамкой и двумя логотипами
        if (partner is not null && c.Language == "ru")
            return PartnerCertificatePdf.Generate(c, ordered, Logo("deg")!, partner, titleEn, qr, issued);

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(0);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily(Sans).FontSize(11).FontColor(Text));

                // Фирменные полосы слева - на всю высоту страницы
                page.Background().Row(bars =>
                {
                    bars.ConstantItem(14).ExtendVertical().Background(Violet);
                    bars.ConstantItem(5).ExtendVertical().Background(Tint);
                    bars.RelativeItem();
                });

                // Шапка: логотип и номер. Есть партнёр - DEG слева, номер по центру, партнёр справа
                page.Header().PaddingTop(30).PaddingLeft(64).PaddingRight(46).Row(head =>
                {
                    if (partner is not null)
                    {
                        head.RelativeItem().Height(68).AlignLeft().Image(Logo("deg")!).FitArea();
                        head.RelativeItem().AlignMiddle().Column(num =>
                        {
                            num.Item().AlignCenter().Text($"№ {c.Number}").FontSize(10).FontColor(Muted);
                            num.Item().AlignCenter().Text($"{l.IssueDate}: {issued}").FontSize(10).FontColor(Muted);
                        });
                        head.RelativeItem().Height(68).AlignRight().Image(partner).FitArea();
                        return;
                    }
                    head.RelativeItem().Column(logo =>
                    {
                        logo.Item().Text("DEG").FontFamily(Serif).FontSize(30).FontColor(Violet);
                        logo.Item().Text("Digital experts group").FontSize(9).FontColor(Violet);
                    });
                    head.RelativeItem().AlignRight().Column(num =>
                    {
                        num.Item().AlignRight().Text($"№ {c.Number}").FontSize(10).FontColor(Muted);
                        num.Item().AlignRight().Text($"{l.IssueDate}: {issued}").FontSize(10).FontColor(Muted);
                    });
                });

                // Основной текст
                page.Content().PaddingLeft(64).PaddingRight(46).AlignMiddle().Column(col =>
                {
                    col.Item().AlignCenter().Text(l.Title).FontFamily(Serif).FontSize(34).FontColor(Violet);
                    col.Item().PaddingTop(6).AlignCenter().Text(l.Certifies).FontSize(12).FontColor(Muted);
                    col.Item().PaddingTop(8).AlignCenter().Text(c.FullName).FontFamily(Serif).FontSize(26);
                    col.Item().PaddingTop(4).AlignCenter().Width(300).LineHorizontal(2).LineColor(Violet);
                    col.Item().PaddingTop(10).AlignCenter().Text(l.Completed).FontSize(12).FontColor(Muted);
                    col.Item().PaddingTop(6).AlignCenter().Background(Tint).PaddingVertical(6).PaddingHorizontal(16)
                        .Text($"«{c.CourseTitle}»").FontSize(16).Bold().FontColor(Violet);
                    col.Item().PaddingTop(8).AlignCenter().Text(text =>
                    {
                        text.Span(string.Format(l.HoursFmt, c.Hours)).FontSize(12).FontColor(Muted);
                        if (dates is not null) text.Span($" · {dates}").FontSize(12).FontColor(Muted);
                    });
                });

                // Подписи ЭЦП и QR - внизу страницы
                page.Footer().PaddingLeft(64).PaddingRight(46).PaddingBottom(24).Column(foot =>
                {
                    foot.Item().Row(bottom =>
                    {
                        bottom.Spacing(12);
                        bottom.RelativeItem().AlignBottom().Row(sigs =>
                        {
                            sigs.Spacing(8);
                            foreach (var sig in ordered)
                            {
                                var director = sig.Role == SignerRole.Director;
                                sigs.RelativeItem()
                                    .Background(director ? Tint : Colors.White)
                                    .Border(1).BorderColor(director ? Violet : Border)
                                    .Padding(7)
                                    .Column(box =>
                                    {
                                        box.Item().Text(director && sig.SignerBin is not null ? l.SignedLegal : l.Signed).FontSize(8).FontColor(Violet);
                                        box.Item().Text(sig.SignerName).FontSize(9).Bold();
                                        var who = director ? l.Director : l.Teacher;
                                        box.Item().Text($"{who} · {sig.SignedAt.ToOffset(TimeSpan.FromHours(5)):dd.MM.yyyy}").FontSize(8).FontColor(Muted);
                                        if (director && sig.SignerBin is not null)
                                            box.Item().Text($"БИН {sig.SignerBin}").FontSize(8).FontColor(Muted);
                                    });
                            }
                        });
                        bottom.ConstantItem(78).Column(q =>
                        {
                            q.Item().Width(78).Height(78).Image(qr);
                            q.Item().AlignCenter().Text(l.Verify).FontSize(7).FontColor(Muted);
                        });
                    });
                    foot.Item().PaddingTop(6).AlignCenter().Text(url).FontSize(8).FontColor(Muted);
                });
            });
        }).GeneratePdf();
    }
}
