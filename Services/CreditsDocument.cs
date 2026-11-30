using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace Myria.Wpf.Services
{
    /// <summary>
    /// The credits page's content: CREDITS.md (embedded, and shipped next to the exe) parsed into blocks.
    /// Only the markdown the file uses: "# " title, "## " heading, "- " bullet, paragraphs, **bold**,
    /// `code` and [text](url) links. The skill icons are CC-BY 3.0, so the attribution has to be visible.
    /// </summary>
    public static class CreditsDocument
    {
        public enum BlockKind { Title, Heading, Paragraph, Bullet }

        public sealed record Run(string Text, bool Bold = false, string? Url = null, bool Code = false);

        public sealed record Block(BlockKind Kind, IReadOnlyList<Run> Runs)
        {
            public string PlainText => string.Concat(Runs.Select(r => r.Text));
        }

        /// <summary>Names the assembly, so it doesn't depend on which assembly WPF takes as the application's.</summary>
        public static readonly string ResourceUri =
            $"pack://application:,,,/{typeof(CreditsDocument).Assembly.GetName().Name};component/CREDITS.md";

        /// <summary>The embedded CREDITS.md, or "" when it can't be read.</summary>
        public static string LoadEmbedded()
        {
            try
            {
                var info = Application.GetResourceStream(new Uri(ResourceUri));
                if (info == null) return "";
                using var reader = new StreamReader(info.Stream);
                return reader.ReadToEnd();
            }
            catch { return ""; }
        }

        public static List<Block> Parse(string markdown)
        {
            var blocks = new List<Block>();
            var paragraph = new List<string>();

            void Flush()
            {
                if (paragraph.Count == 0) return;
                blocks.Add(new Block(BlockKind.Paragraph, ParseInline(string.Join(" ", paragraph))));
                paragraph.Clear();
            }

            foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) { Flush(); continue; }
                if (line.StartsWith("## ")) { Flush(); blocks.Add(new Block(BlockKind.Heading, ParseInline(line[3..]))); continue; }
                if (line.StartsWith("# "))  { Flush(); blocks.Add(new Block(BlockKind.Title, ParseInline(line[2..]))); continue; }
                if (line.StartsWith("- "))  { Flush(); blocks.Add(new Block(BlockKind.Bullet, ParseInline(line[2..]))); continue; }
                paragraph.Add(line);
            }
            Flush();
            return blocks;
        }

        private static readonly Regex Inline = new(@"\*\*(?<b>.+?)\*\*|\[(?<lt>[^\]]+)\]\((?<lu>[^)\s]+)\)|`(?<c>[^`]+)`", RegexOptions.Compiled);

        /// <summary>Bold, links and code inside a line; a link inside bold text isn't needed by the file.</summary>
        public static List<Run> ParseInline(string text)
        {
            var runs = new List<Run>();
            int at = 0;
            foreach (Match m in Inline.Matches(text))
            {
                if (m.Index > at) runs.Add(new Run(text[at..m.Index]));
                if (m.Groups["b"].Success) runs.Add(new Run(m.Groups["b"].Value, Bold: true));
                else if (m.Groups["lt"].Success) runs.Add(new Run(m.Groups["lt"].Value, Url: m.Groups["lu"].Value));
                else runs.Add(new Run(m.Groups["c"].Value, Code: true));
                at = m.Index + m.Length;
            }
            if (at < text.Length) runs.Add(new Run(text[at..]));
            return runs;
        }
    }
}
