using DegPortal.Api.Data;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace DegPortal.Api.Certificates;

/// <summary>
/// PDF сертификата совместного курса (DEG + партнёр): рамка, два логотипа, текст на русском и английском.
/// Вид - как у сертификатов GDAI 2026 года; вместо росписей и печатей - отметки об ЭЦП.
/// </summary>
internal static class PartnerCertificatePdf
{
    private const string Purple = "#7030A0";
    private const string Dark = "#0E302E";
    private const string Serif = "Noto Serif";

    // Рамка и полосы слева, A4 альбомная в пунктах
    private const string Frame = """
        <svg xmlns="http://www.w3.org/2000/svg" width="842" height="595" viewBox="0 0 842 595">
          <rect x="6.5" y="6.5" width="829" height="582" rx="4" fill="none" stroke="#7030A0" stroke-width="1.5"/>
          <rect x="14" y="14" width="814" height="567" fill="none" stroke="#7030A0" stroke-width="9.5"/>
          <rect x="21.5" y="21.5" width="799" height="552" fill="none" stroke="#7030A0" stroke-width="1.5"/>
          <polygon points="0,164 142,595 0,595" fill="#BB99E8"/>
          <polygon points="0,296 83,595 0,595" fill="#544066"/>
          <polygon points="0,383 38,595 0,595" fill="#352A3F"/>
        </svg>
        """;

    public static byte[] Generate(Certificate c, IReadOnlyList<CertificateSignature> ordered,
        byte[] degLogo, byte[] partnerLogo, string? titleEn, byte[] qr, string issued) => Document.Create(doc =>
    {
        var director = ordered.Where(s => s.Role == SignerRole.Director).ToList();
        var teachers = ordered.Where(s => s.Role == SignerRole.Teacher).ToList();
        var hasDates = c.StartDate is not null && c.EndDate is not null;

        doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(0);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(t => t.FontFamily(Serif).FontSize(14).Bold().FontColor(Dark));
            page.Background().Svg(Frame);

            page.Header().PaddingTop(36).PaddingLeft(40).PaddingRight(44).Row(head =>
            {
                head.RelativeItem().Height(62).AlignLeft().Image(degLogo).FitArea();
                head.RelativeItem().Height(54).AlignRight().Image(partnerLogo).FitArea();
            });

            page.Content().PaddingHorizontal(60).Column(col =>
            {
                void Line(string text, float size = 15, string color = Dark, float top = 3) =>
                    col.Item().PaddingTop(top).AlignCenter().Text(text).FontSize(size).FontColor(color).AlignCenter();

                col.Item().PaddingTop(8).AlignCenter().Text("СЕРТИФИКАТ / CERTIFICATE")
                    .FontSize(41).LetterSpacing(0.03f).LineHeight(1.1f).FontColor(Purple);
                Line("подтверждает, что / this is to certify that");
                Line(c.FullName, 25, top: 12);
                Line($"успешно завершил(-а) {c.Hours}-часовой курс", top: 14);
                Line($"«{c.CourseTitle}»", color: Purple);
                if (hasDates) Line($"с {c.StartDate:dd.MM.yyyy} по {c.EndDate:dd.MM.yyyy} /");
                Line($"has successfully completed the {c.Hours}-hour course");
                Line($"“{titleEn ?? c.CourseTitle}”", color: Purple);
                if (hasDates) Line($"held from {c.StartDate:dd.MM.yyyy} to {c.EndDate:dd.MM.yyyy}");
            });

            // Слева директор, в центре QR, справа преподаватели
            page.Footer().PaddingLeft(138).PaddingRight(38).PaddingBottom(30).Column(foot =>
            {
                foot.Item().Row(row =>
                {
                    row.ConstantItem(216).PaddingTop(24).Element(e => Signers(e, director, "Генеральный директор", "CEO, Digital Experts Group"));
                    row.ConstantItem(12);
                    row.ConstantItem(110).Column(q =>
                    {
                        q.Item().AlignCenter().Width(92).Image(qr);
                        q.Item().PaddingTop(3).AlignCenter().Text($"№ {c.Number}").FontSize(8).NormalWeight();
                        q.Item().AlignCenter().Text($"DATE: {issued}").FontSize(8).NormalWeight();
                    });
                    row.ConstantItem(12);
                    row.RelativeItem().PaddingTop(24).Element(e => Signers(e, teachers, "Преподаватель", "Instructor"));
                });
            });
        });
    }).GeneratePdf();

    private static void Signers(IContainer box, List<CertificateSignature> signers, string role, string roleEn) => box.Row(row =>
    {
        row.Spacing(10);
        foreach (var s in signers)
            row.RelativeItem().Column(col =>
            {
                var date = s.SignedAt.ToOffset(TimeSpan.FromHours(5)).ToString("dd.MM.yyyy");
                var eds = s.SignerBin is null || s.Role != SignerRole.Director ? "Подписано ЭЦП" : "Подписано ЭЦП юрлица";
                col.Item().AlignCenter().Text($"{eds} / Digitally signed").FontSize(7).NormalWeight().FontColor(Purple).AlignCenter();
                col.Item().AlignCenter().Text(date).FontSize(7).NormalWeight().FontColor(Purple);
                col.Item().PaddingVertical(3).LineHorizontal(1.2f).LineColor(Colors.Black);
                col.Item().AlignCenter().Text(s.SignerName).FontSize(9.5f).AlignCenter();
                col.Item().AlignCenter().Text(role).FontSize(8).NormalWeight();
                col.Item().AlignCenter().Text(roleEn).FontSize(8).NormalWeight();
                if (s.Role == SignerRole.Director && s.SignerBin is not null)
                    col.Item().AlignCenter().Text($"БИН {s.SignerBin}").FontSize(7).NormalWeight();
            });
    });
}
