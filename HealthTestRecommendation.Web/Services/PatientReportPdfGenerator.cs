using HealthTestRecommendation.Core.Entities;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HealthTestRecommendation.Web.Services;

public class PatientReportPdfGenerator
{
    public byte[] Generate(UserSession session)
    {
        var patientName = session.User?.Name ?? "Patient";
        var email = session.User?.Email ?? "";
        var submitted = session.SubmittedAt?.ToLocalTime() ?? session.StartedAt.ToLocalTime();
        var severity = session.SeverityResult?.SeverityLevel.ToString() ?? "—";
        var guided = session.SessionSymptoms?.OrderBy(s => s.Source).ThenBy(s => s.Id).ToList()
            ?? new List<SessionSymptom>();
        var responses = session.UserResponses
            .OrderBy(r => r.Question.Symptom.DisplayOrder)
            .ThenBy(r => r.Question.OrderIndex)
            .ToList();
        var symptoms = guided.Count > 0
            ? guided.Select(s => s.Symptom.Name + (s.Source == SessionSymptomSource.FollowUp ? " (follow-up)" : "")).ToList()
            : responses.Select(r => r.Question.Symptom.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var tests = session.SeverityResult?.RecommendedTests
            .OrderBy(t => t.MedicalTest.Name)
            .ToList() ?? new List<RecommendedTest>();

        return Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10.5f));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("PredictHealth").Bold().FontSize(20)
                                .FontColor(Colors.Blue.Darken2);
                            c.Item().Text("Symptom assessment report").FontSize(11)
                                .FontColor(Colors.Grey.Darken1);
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingTop(16).Column(column =>
                {
                    column.Spacing(14);

                    column.Item().Background(Colors.Blue.Lighten5).Padding(12).Column(info =>
                    {
                        info.Spacing(4);
                        info.Item().Text("Patient").FontSize(9).FontColor(Colors.Grey.Darken1);
                        info.Item().Text(patientName).SemiBold().FontSize(12);
                        if (!string.IsNullOrWhiteSpace(email))
                            info.Item().Text(email).FontSize(10).FontColor(Colors.Grey.Darken2);
                        info.Item().PaddingTop(6).Text("Session & date").FontSize(9).FontColor(Colors.Grey.Darken1);
                        info.Item().Text($"Session #{session.Id} · Generated {submitted:MMMM d, yyyy h:mm tt}").FontSize(10);
                        info.Item().PaddingTop(6).Text("Severity assessment").FontSize(9).FontColor(Colors.Grey.Darken1);
                        info.Item().Text(severity).SemiBold().FontSize(11);
                        if (session.SeverityResult != null)
                            info.Item().Text(SeverityAdvice.For(session.SeverityResult.SeverityLevel)).FontSize(10);
                    });

                    if (symptoms.Count > 0)
                    {
                        column.Item().Text("Symptoms referenced").SemiBold().FontSize(11);
                        column.Item().Text(string.Join(", ", symptoms)).FontSize(10);
                    }

                    if (guided.Count > 0)
                    {
                        column.Item().Text("Reported symptoms").SemiBold().FontSize(12);
                        foreach (var item in guided)
                        {
                            var line = item.Source == SessionSymptomSource.FollowUp
                                ? $"{item.Symptom.Name} — follow-up: {item.Prompt}"
                                : item.Symptom.Name;
                            column.Item().Text(line).FontSize(10);
                        }
                    }

                    if (guided.Count > 0)
                    {
                        column.Item().Text(
                            $"Days {session.DurationDays?.ToString() ?? "—"}, intensity {session.Intensity?.ToString() ?? "—"}/10, frequency {AssessmentFlow.FrequencyLabel(session.Frequency)}")
                            .FontSize(10);
                    }
                    if (responses.Count > 0)
                    {
                    column.Item().Text("Your responses").SemiBold().FontSize(12);
                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(2.2f);
                            cols.RelativeColumn(2.5f);
                            cols.RelativeColumn(1.3f);
                        });

                        table.Header(header =>
                        {
                            void HeadCell(string t) =>
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(6)
                                    .Text(t).SemiBold().FontSize(9);

                            HeadCell("Question");
                            HeadCell("Your answer");
                            HeadCell("Symptom");
                        });

                        foreach (var r in responses)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6)
                                .Text(r.Question.QuestionText).FontSize(9);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6)
                                .Text(r.Value).FontSize(9);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6)
                                .Text(r.Question.Symptom.Name).FontSize(9);
                        }
                    });
                    }

                    column.Item().PaddingTop(4).Text("Recommended tests").SemiBold().FontSize(12);
                    if (tests.Count == 0)
                    {
                        column.Item().Text("No test recommendations recorded for this session.").Italic()
                            .FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        foreach (var t in tests)
                        {
                            column.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(tc =>
                            {
                                tc.Item().Text(t.MedicalTest.Name).SemiBold().FontSize(11);
                                tc.Item().PaddingTop(4).Text("Why this test?").FontSize(8)
                                    .FontColor(Colors.Grey.Darken1);
                                tc.Item().Text(t.Explanation).FontSize(9);
                                if (!string.IsNullOrWhiteSpace(t.Reason))
                                {
                                    tc.Item().PaddingTop(4).Text("Reason: " + t.Reason).FontSize(9)
                                        .FontColor(Colors.Grey.Darken2);
                                }
                            });
                        }
                    }

                    column.Item().PaddingTop(8).Background(Colors.Grey.Lighten4).Padding(10).Text(
                            "Disclaimer: This report is generated for informational purposes only and does not " +
                            "constitute medical advice, diagnosis, or treatment. Always consult a qualified " +
                            "healthcare professional for health concerns.")
                        .FontSize(8).FontColor(Colors.Grey.Darken2).Italic();
                });

                page.Footer().AlignCenter().PaddingTop(12).DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Medium))
                    .Text(t =>
                    {
                        t.Span("PredictHealth · Page ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
            });
        }).GeneratePdf();
    }
}
