using Myria.Wpf.Services;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Myria.Wpf.View.Pages
{
    /// <summary>The start menu's credits (CREDITS.md): who made the art, fonts and libraries. The skill icons
    /// are CC-BY 3.0, so their attribution has to be visible in the client.</summary>
    public partial class Page_Credits : Page
    {
        public Page_Credits()
        {
            InitializeComponent();
            Viewer.Document = Build(CreditsDocument.Parse(CreditsDocument.LoadEmbedded()));
        }

        private FlowDocument Build(IEnumerable<CreditsDocument.Block> blocks)
        {
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(16, 12, 16, 12),
                FontFamily = (FontFamily)FindResource("Font.Body"),
                FontSize = 13,
                TextAlignment = TextAlignment.Left,
            };
            doc.SetResourceReference(FlowDocument.ForegroundProperty, "Brush.Foreground");

            List? list = null;
            foreach (var block in blocks)
            {
                if (block.Kind != CreditsDocument.BlockKind.Bullet) list = null;
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
                AddRuns(p.Inlines, block.Runs);

                switch (block.Kind)
                {
                    case CreditsDocument.BlockKind.Title:
                        p.FontFamily = (FontFamily)FindResource("Font.Heading");
                        p.FontSize = 26;
                        p.SetResourceReference(TextElement.ForegroundProperty, "Brush.GoldSoft");
                        doc.Blocks.Add(p);
                        break;
                    case CreditsDocument.BlockKind.Heading:
                        p.FontFamily = (FontFamily)FindResource("Font.Heading");
                        p.FontSize = 17;
                        p.Margin = new Thickness(0, 12, 0, 6);
                        p.SetResourceReference(TextElement.ForegroundProperty, "Brush.Gold");
                        doc.Blocks.Add(p);
                        break;
                    case CreditsDocument.BlockKind.Bullet:
                        if (list == null)
                        {
                            list = new List { Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(18, 0, 0, 0) };
                            doc.Blocks.Add(list);
                        }
                        p.Margin = new Thickness(0, 0, 0, 3);
                        list.ListItems.Add(new ListItem(p));
                        break;
                    default:
                        doc.Blocks.Add(p);
                        break;
                }
            }
            return doc;
        }

        private void AddRuns(InlineCollection inlines, IEnumerable<CreditsDocument.Run> runs)
        {
            foreach (var run in runs)
            {
                if (run.Url is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    var link = new Hyperlink(new System.Windows.Documents.Run(run.Text)) { NavigateUri = uri, ToolTip = url };
                    link.SetResourceReference(TextElement.ForegroundProperty, "Brush.GoldSoft");
                    link.RequestNavigate += (_, e) =>
                    {
                        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch { }
                        e.Handled = true;
                    };
                    inlines.Add(link);
                    continue;
                }
                var r = new System.Windows.Documents.Run(run.Text);
                if (run.Bold) r.FontWeight = FontWeights.Bold;
                if (run.Code)
                {
                    r.FontFamily = new FontFamily("Consolas");
                    r.SetResourceReference(TextElement.ForegroundProperty, "Brush.Muted");
                }
                inlines.Add(r);
            }
        }
    }
}
