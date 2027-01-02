using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AnnotationExportTests
{
    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    [Fact]
    public void BuildMarkdownSeparatesSectionsSortsByPageAndEscapesContent()
    {
        var previousLanguage = Strings.Current;
        try
        {
            Strings.Current = Languages.English;
            var annotations = new DocumentAnnotations
            {
                Highlights =
                [
                    new TextHighlight { PageIndex = 1, Start = 5, Length = 4, Color = HighlightColors.Yellow, Snippet = "Alpha *beta*\nsecond line" },
                    new TextHighlight { PageIndex = 0, Start = 3, Length = 4, Color = HighlightColors.Pink, Snippet = "First [note]" },
                ],
                Bookmarks =
                [
                    new PersonalBookmark { PageIndex = 2, Label = "Chapter _one_", CreatedUtcTicks = 2 },
                    new PersonalBookmark { PageIndex = 1, Label = "Page 2", CreatedUtcTicks = 1 },
                ],
            };

            var markdown = AnnotationExporter.BuildMarkdown("Report.md", annotations, includeHighlights: true, includeBookmarks: true);

            Assert.Equal(
                "# Annotations: Report.md\n\n"
                + "Highlights and personal bookmarks exported from CyberPDF. These annotations stay separate from the PDF; this file does not modify it.\n\n"
                + "## Highlights\n\n"
                + "- **Page 1** (Pink): “First \\[note\\]”\n"
                + "- **Page 2** (Yellow): “Alpha \\*beta\\* second line”\n\n"
                + "## Personal bookmarks\n\n"
                + "- **Page 2**\n"
                + "- **Page 3**: Chapter \\_one\\_\n",
                markdown);
        }
        finally
        {
            Strings.Current = previousLanguage;
        }
    }

    [Fact]
    public void BuildMarkdownHonorsEachSectionToggleAndUsesCurrentLanguage()
    {
        var previousLanguage = Strings.Current;
        try
        {
            Strings.Current = Languages.Spanish;
            var annotations = new DocumentAnnotations
            {
                Highlights =
                [
                    new TextHighlight { PageIndex = 0, Start = 0, Length = 4, Color = HighlightColors.Yellow, Snippet = "Hola mundo" },
                ],
                Bookmarks =
                [
                    new PersonalBookmark { PageIndex = 1, Label = "Capítulo", CreatedUtcTicks = 1 },
                ],
            };

            var withoutBookmarks = AnnotationExporter.BuildMarkdown("Informe.pdf", annotations, includeHighlights: true, includeBookmarks: false);
            Assert.StartsWith("# Anotaciones: Informe.pdf\n", withoutBookmarks);
            Assert.Contains("## Resaltados", withoutBookmarks);
            Assert.Contains("- **Página 1** (Amarillo): «Hola mundo»", withoutBookmarks);
            Assert.DoesNotContain("## Marcadores personales", withoutBookmarks);

            var withoutHighlights = AnnotationExporter.BuildMarkdown("Informe.pdf", annotations, includeHighlights: false, includeBookmarks: true);
            Assert.DoesNotContain("## Resaltados", withoutHighlights);
            Assert.Contains("## Marcadores personales", withoutHighlights);
            Assert.Contains("- **Página 2**: Capítulo", withoutHighlights);
        }
        finally
        {
            Strings.Current = previousLanguage;
        }
    }

    [Fact]
    public void ExportAnnotationsDialogTogglesSectionsRendersAcrossThemesAndHandlesKeys()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.English;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var dialog = new ExportAnnotationsDialog("Report.pdf", highlightCount: 2, bookmarkCount: 1);
                    Assert.True(dialog.IncludeHighlights);
                    Assert.True(dialog.IncludeBookmarks);
                    Assert.True(dialog.IsExportEnabledForTest);
                    Assert.True(dialog.IsHighlightsToggleEnabledForTest);
                    Assert.True(dialog.IsBookmarksToggleEnabledForTest);

                    dialog.ToggleHighlightsForTest();
                    Assert.False(dialog.IncludeHighlights);
                    Assert.True(dialog.IsExportEnabledForTest);

                    dialog.ToggleBookmarksForTest();
                    Assert.False(dialog.IsExportEnabledForTest);
                    Assert.Equal(Strings.Get("ExportAnnotationsSelectOne"), dialog.StatusTextForTest);

                    dialog.ToggleHighlightsForTest();
                    Assert.True(dialog.IsExportEnabledForTest);

                    using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                    dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
                }

                using (var bookmarksOnly = new ExportAnnotationsDialog("Report.pdf", highlightCount: 0, bookmarkCount: 2))
                {
                    Assert.False(bookmarksOnly.IsHighlightsToggleEnabledForTest);
                    Assert.False(bookmarksOnly.IncludeHighlights);
                    Assert.True(bookmarksOnly.IsBookmarksToggleEnabledForTest);
                    Assert.True(bookmarksOnly.IsExportEnabledForTest);
                }
                using (var empty = new ExportAnnotationsDialog("Report.pdf", highlightCount: 0, bookmarkCount: 0))
                {
                    Assert.False(empty.IsExportEnabledForTest);
                    Assert.Equal(Strings.Get("ExportAnnotationsSelectOne"), empty.StatusTextForTest);
                }

                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                var processCmdKey = typeof(ExportAnnotationsDialog).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
                using (var escDialog = new ExportAnnotationsDialog("Report.pdf", 1, 1))
                {
                    escDialog.StartPosition = FormStartPosition.Manual;
                    escDialog.Location = new Point(-4000, -4000);
                    escDialog.Show();
                    Application.DoEvents();
                    Assert.True((bool)processCmdKey.Invoke(escDialog, [new Message(), Keys.Escape])!);
                    Assert.Equal(DialogResult.Cancel, escDialog.DialogResult);
                }
                using (var enterDialog = new ExportAnnotationsDialog("Report.pdf", 1, 1))
                {
                    enterDialog.StartPosition = FormStartPosition.Manual;
                    enterDialog.Location = new Point(-4000, -4000);
                    enterDialog.Show();
                    Application.DoEvents();
                    Assert.True((bool)processCmdKey.Invoke(enterDialog, [new Message(), Keys.Enter])!);
                    Assert.Equal(DialogResult.OK, enterDialog.DialogResult);
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void AnnotationExportMenuItemEnablesWhenTheDocumentHasAnnotations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-export-menu-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "two-pages.pdf");
            WriteValidTwoPagePdf(pdfPath);
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.English;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1000, 700),
                    };
                    window.SuppressPersistenceOnClose();
                    window.Show();
                    window.OpenDocument(pdfPath);
                    Application.DoEvents();
                    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while (!window.HasDocument && DateTime.UtcNow < deadline)
                    {
                        Application.DoEvents();
                        Thread.Sleep(25);
                    }
                    Assert.True(window.HasDocument);

                    var before = window.BuildMoreMenuItems();
                    var beforeItem = Assert.Single(before, i => i.Text == Strings.Get("ExportAnnotations"));
                    Assert.False(beforeItem.Enabled);
                    Assert.Equal(IconKind.Save, beforeItem.Icon);
                    Assert.Null(window.ExportAnnotationsForProbe);

                    var annotations = Field<DocumentAnnotations>(window, "_currentAnnotations");
                    annotations.Highlights.Add(new TextHighlight
                    {
                        Id = "h1",
                        PageIndex = 0,
                        Start = 0,
                        Length = 5,
                        Color = HighlightColors.Yellow,
                        Snippet = "Hello",
                    });

                    var after = window.BuildMoreMenuItems();
                    var afterItem = Assert.Single(after, i => i.Text == Strings.Get("ExportAnnotations"));
                    Assert.True(afterItem.Enabled);
                    var pageItems = window.BuildPageContextMenuItems(new Point(100, 100));
                    var pageItem = Assert.Single(pageItems, i => i.Text == Strings.Get("ExportAnnotations"));
                    Assert.True(pageItem.Enabled);
                    Assert.Equal(("two-pages.pdf", 1, 0), window.ExportAnnotationsForProbe);

                    annotations.Bookmarks.Add(new PersonalBookmark { PageIndex = 1, Label = "Second", CreatedUtcTicks = 1 });
                    Assert.Equal(("two-pages.pdf", 1, 1), window.ExportAnnotationsForProbe);
                    var bothPath = Path.Combine(tempDir, "both.md");
                    Assert.True(window.TryWriteAnnotationsExport(bothPath, includeHighlights: true, includeBookmarks: true));
                    var both = File.ReadAllText(bothPath);
                    Assert.Contains("## Highlights", both);
                    Assert.Contains("- **Page 1** (Yellow): “Hello”", both);
                    Assert.Contains("## Personal bookmarks", both);
                    Assert.Contains("- **Page 2**: Second", both);
                    Assert.False(File.ReadAllText(bothPath).Contains('﻿'));

                    var bookmarksPath = Path.Combine(tempDir, "bookmarks.md");
                    Assert.True(window.TryWriteAnnotationsExport(bookmarksPath, includeHighlights: false, includeBookmarks: true));
                    var bookmarksOnly = File.ReadAllText(bookmarksPath);
                    Assert.DoesNotContain("## Highlights", bookmarksOnly);
                    Assert.DoesNotContain("Hello", bookmarksOnly);
                    Assert.Contains("- **Page 2**: Second", bookmarksOnly);
                    Assert.False(window.TryWriteAnnotationsExport(Path.Combine(tempDir, "none.md"), includeHighlights: false, includeBookmarks: false));
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void WriteValidTwoPagePdf(string path)
    {
        var objects = new[]
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R 5 0 R]/Count 2>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 7 0 R>>>>/Contents 4 0 R>>",
            "<</Length 36>>stream\nBT /F1 20 Tf 40 780 Td (one) Tj ET\nendstream",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 7 0 R>>>>/Contents 6 0 R>>",
            "<</Length 36>>stream\nBT /F1 20 Tf 40 780 Td (two) Tj ET\nendstream",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
        };
        var body = "%PDF-1.4\n";
        var offsets = new List<int>();
        foreach (var obj in objects)
        {
            offsets.Add(System.Text.Encoding.UTF8.GetByteCount(body));
            body += $"{offsets.Count} 0 obj\n{obj}\nendobj\n";
        }
        var xref = System.Text.Encoding.UTF8.GetByteCount(body);
        body += $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n";
        foreach (var offset in offsets)
        {
            body += $"{offset:D10} 00000 n \n";
        }
        body += $"trailer\n<</Size {objects.Length + 1}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n";
        File.WriteAllText(path, body, System.Text.Encoding.ASCII);
    }
}
