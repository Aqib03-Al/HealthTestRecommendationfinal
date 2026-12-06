using HealthTestRecommendation.Core.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HealthTestRecommendation.Web.Services;

public class PatientReportPdfGenerator
{
    private static readonly string BrandBlue = "#1e56c4";
    private static readonly string SoftBlue = "#e8f0fe";
    private static readonly string SoftBorder = "#d7e0ea";
    private static readonly string SoftRow = "#f7f9fc";

    public byte[] Generate(UserSession session)
    {
        var patientName = session.User?.Name ?? "Patient";
        var age = session.AssessmentAge ?? session.User?.Age;
        var gender = FirstNonEmpty(session.AssessmentGender, session.User?.Gender) ?? "—";
        var conditions = FormatConditions(session);
        var symptoms = GetYesSymptoms(session);
        var tests = session.SeverityResult?.RecommendedTests
            .OrderByDescending(t => t.Probability ?? 0)
            .ThenBy(t => t.MedicalTest.Name)
            .ToList() ?? new List<RecommendedTest>();
        var submitted = session.SubmittedAt?.ToLocalTime() ?? session.StartedAt.ToLocalTime();
        var severity = session.SeverityResult?.SeverityLevel.ToString() ?? "—";
        var severityAdvice = session.SeverityResult == null
            ? null
            : SeverityAdvice.For(session.SeverityResult.SeverityLevel);

        return Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor(Colors.Grey.Darken3));

                page.Content().Column(column =>
                {
                    // Brand header
                    column.Item().Background(Color.FromHex(SoftBlue)).Padding(12).Row(row =>
                    {
                        row.ConstantItem(34).Height(34)
                            .Background(Color.FromHex(BrandBlue))
                            .AlignCenter().AlignMiddle()
                            .Text("✓").FontColor(Colors.White).FontSize(16).Bold();

                        row.RelativeItem().PaddingLeft(10).AlignMiddle().Column(c =>
                        {
                            c.Item().Text("Pre-Check").Bold().FontSize(16).FontColor(Color.FromHex(BrandBlue));
                            c.Item().Text("Symptom assessment report").FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                        });

                        row.ConstantItem(150).AlignRight().AlignMiddle().Column(c =>
                        {
                            c.Item().AlignRight().Text($"Session #{session.Id}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            c.Item().AlignRight().Text(submitted.ToString("dd MMM yyyy, h:mm tt"))
                                .FontSize(8).FontColor(Colors.Grey.Medium);
                        });
                    });

                    // Patient details — 2x2 dense grid
                    column.Item().PaddingTop(12).Text("Patient details").SemiBold().FontSize(10.5f)
                        .FontColor(Color.FromHex(BrandBlue));
                    column.Item().PaddingTop(5).Border(1).BorderColor(Color.FromHex(SoftBorder)).Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn();
                            cols.RelativeColumn();
                        });

                        InfoCell(table, "Name", patientName, soft: true);
                        InfoCell(table, "Age", age?.ToString() ?? "—", soft: true);
                        InfoCell(table, "Gender", gender, soft: false);
                        InfoCell(table, "Pre-conditions", conditions, soft: false);
                    });

                    // Severity strip
                    column.Item().PaddingTop(8).Background(Color.FromHex(SoftBlue)).Padding(8).Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("Severity: ").SemiBold().FontSize(9);
                            t.Span(severity).SemiBold().FontSize(9).FontColor(Color.FromHex(BrandBlue));
                        });
                        if (!string.IsNullOrWhiteSpace(severityAdvice))
                        {
                            row.RelativeItem().AlignRight()
                                .Text(severityAdvice).FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                        }
                    });

                    // Symptoms
                    column.Item().PaddingTop(12).Text($"Symptoms (Yes) — {symptoms.Count}").SemiBold().FontSize(10.5f)
                        .FontColor(Color.FromHex(BrandBlue));
                    column.Item().PaddingTop(5).Element(e =>
                    {
                        if (symptoms.Count == 0)
                        {
                            e.Border(1).BorderColor(Color.FromHex(SoftBorder)).Padding(8)
                                .Text("No confirmed symptoms recorded.").Italic().FontSize(9)
                                .FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        e.Border(1).BorderColor(Color.FromHex(SoftBorder)).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(28);
                                cols.RelativeColumn();
                                cols.ConstantColumn(28);
                                cols.RelativeColumn();
                            });

                            for (var i = 0; i < symptoms.Count; i += 2)
                            {
                                var soft = (i / 2) % 2 == 0;
                                SymptomCell(table, i + 1, symptoms[i], soft);
                                if (i + 1 < symptoms.Count)
                                    SymptomCell(table, i + 2, symptoms[i + 1], soft);
                                else
                                {
                                    table.Cell().Background(soft ? Color.FromHex(SoftRow) : Colors.White).Padding(5);
                                    table.Cell().Background(soft ? Color.FromHex(SoftRow) : Colors.White).Padding(5);
                                }
                            }
                        });
                    });

                    // Recommended tests
                    column.Item().PaddingTop(12).Text($"Recommended tests — {tests.Count}").SemiBold().FontSize(10.5f)
                        .FontColor(Color.FromHex(BrandBlue));
                    column.Item().PaddingTop(5).Element(e =>
                    {
                        if (tests.Count == 0)
                        {
                            e.Border(1).BorderColor(Color.FromHex(SoftBorder)).Padding(8)
                                .Text("No test recommendations for this session.").Italic().FontSize(9)
                                .FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        e.Border(1).BorderColor(Color.FromHex(SoftBorder)).Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(24);
                                cols.RelativeColumn(1.5f);
                                cols.ConstantColumn(70);
                                cols.ConstantColumn(48);
                                cols.RelativeColumn(2.4f);
                            });

                            table.Header(header =>
                            {
                                Head(header, "#");
                                Head(header, "Test");
                                Head(header, "Priority");
                                Head(header, "Conf.");
                                Head(header, "Why this test");
                            });

                            for (var i = 0; i < tests.Count; i++)
                            {
                                var t = tests[i];
                                var soft = i % 2 == 0;
                                var why = Truncate(FirstNonEmpty(t.Explanation, t.Reason) ?? "—", 140);
                                var priority = string.IsNullOrWhiteSpace(t.Priority) ? "Suggested" : t.Priority!;
                                var conf = t.Probability.HasValue
                                    ? $"{t.Probability.Value * 100:0}%"
                                    : "—";

                                Body(table, (i + 1).ToString(), soft, bold: false, center: true);
                                Body(table, t.MedicalTest.Name, soft, bold: true);
                                Body(table, priority, soft);
                                Body(table, conf, soft, center: true);
                                Body(table, why, soft);
                            }
                        });
                    });

                    column.Item().PaddingTop(12).Border(1).BorderColor(Color.FromHex(SoftBorder))
                        .Background(Colors.Grey.Lighten4).Padding(8)
                        .Text("Disclaimer: This Pre-Check report is for informational purposes only and does not " +
                              "constitute medical advice, diagnosis, or treatment. Always consult a qualified " +
                              "healthcare professional.")
                        .FontSize(7.5f).Italic().FontColor(Colors.Grey.Darken2);
                });
            });
        }).GeneratePdf();
    }

    private static void InfoCell(TableDescriptor table, string label, string value, bool soft)
    {
        var bg = soft ? Color.FromHex(SoftRow) : Colors.White;
        table.Cell().Background(bg).Border(0.5f).BorderColor(Color.FromHex(SoftBorder)).Padding(7).Column(c =>
        {
            c.Item().Text(label.ToUpperInvariant()).FontSize(7).FontColor(Colors.Grey.Darken1);
            c.Item().PaddingTop(2).Text(value).SemiBold().FontSize(10);
        });
    }

    private static void SymptomCell(TableDescriptor table, int index, string name, bool soft)
    {
        var bg = soft ? Color.FromHex(SoftRow) : Colors.White;
        table.Cell().Background(bg).Padding(5).AlignMiddle()
            .Text(index.ToString()).FontSize(8).FontColor(Colors.Grey.Darken1);
        table.Cell().Background(bg).Padding(5).AlignMiddle()
            .Text(name).FontSize(9).SemiBold();
    }

    private static void Head(TableCellDescriptor header, string text) =>
        header.Cell().Background(Color.FromHex(BrandBlue)).Padding(5)
            .Text(text).SemiBold().FontSize(8).FontColor(Colors.White);

    private static void Body(TableDescriptor table, string text, bool soft, bool bold = false, bool center = false)
    {
        var cell = table.Cell()
            .Background(soft ? Color.FromHex(SoftRow) : Colors.White)
            .BorderBottom(0.5f).BorderColor(Color.FromHex(SoftBorder))
            .PaddingVertical(5).PaddingHorizontal(5);

        if (center) cell = cell.AlignCenter();
        var t = cell.Text(text).FontSize(8.5f);
        if (bold) t.SemiBold();
    }

    private static List<string> GetYesSymptoms(UserSession session)
    {
        var guided = session.SessionSymptoms?
            .Where(s => s.Symptom != null)
            .OrderBy(s => s.Source)
            .ThenBy(s => s.Symptom.DisplayOrder)
            .ThenBy(s => s.Id)
            .Select(s => s.Symptom.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? new List<string>();

        if (guided.Count > 0)
            return guided;

        return session.UserResponses?
            .Where(r => IsYesAnswer(r.Value) && r.Question?.Symptom != null)
            .Select(r => r.Question.Symptom.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n)
            .ToList() ?? new List<string>();
    }

    private static bool IsYesAnswer(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim();
        return v.Equals("Yes", StringComparison.OrdinalIgnoreCase)
               || v.Equals("Y", StringComparison.OrdinalIgnoreCase)
               || v.Equals("True", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatConditions(UserSession session)
    {
        var raw = session.Conditions;
        if (string.IsNullOrWhiteSpace(raw) || raw.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            var profile = session.User?.PreExistingConditions;
            if (string.IsNullOrWhiteSpace(profile))
                return "None";
            return profile.Trim();
        }

        var keys = raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(k => !k.Equals("none", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (keys.Count == 0)
            return "None";

        return string.Join(", ", keys.Select(AssessmentFlow.ConditionLabel));
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private static string Truncate(string value, int max)
    {
        var t = value.Trim();
        if (t.Length <= max) return t;
        return t[..(max - 1)].TrimEnd() + "…";
    }
}
