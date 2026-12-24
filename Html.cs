// Minimal HTML parser, HTML<->block conversion, Markdown<->block conversion,
// and inline formatting. Deliberately small: it handles the common subset
// that must round-trip between the three editors.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace CorridorCms
{
    public class HtmlNode
    {
        public string Tag { get; set; }         // lowercase tag, "#text", "#root"
        public string Text { get; set; }
        public Dictionary<string, string> Attrs { get; set; }
        public List<HtmlNode> Children { get; set; }
        public HtmlNode()
        {
            Tag = ""; Text = "";
            Attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Children = new List<HtmlNode>();
        }
        public string Attr(string attrName)
        {
            string attrValue;
            return Attrs.TryGetValue(attrName, out attrValue) ? attrValue : "";
        }
        public string InnerText()
        {
            if (Tag == "#text") return Text;
            StringBuilder textBuilder = new StringBuilder();
            foreach (HtmlNode childNode in Children)
            {
                if (childNode.Tag == "br") textBuilder.Append("\n");
                else textBuilder.Append(childNode.InnerText());
            }
            return textBuilder.ToString();
        }
        public IEnumerable<HtmlNode> Descendants(string wantedTag)
        {
            foreach (HtmlNode childNode in Children)
            {
                if (childNode.Tag == wantedTag) yield return childNode;
                foreach (HtmlNode deeperNode in childNode.Descendants(wantedTag))
                    yield return deeperNode;
            }
        }
        public HtmlNode FirstDescendant(string wantedTag)
        {
            foreach (HtmlNode foundNode in Descendants(wantedTag)) return foundNode;
            return null;
        }
        public string OuterHtml()
        {
            if (Tag == "#text") return TextUtil.Esc(Text);
            StringBuilder htmlBuilder = new StringBuilder();
            htmlBuilder.Append("<").Append(Tag);
            foreach (KeyValuePair<string, string> attrPair in Attrs)
                htmlBuilder.Append(" ").Append(attrPair.Key).Append("=\"")
                           .Append(TextUtil.Esc(attrPair.Value)).Append("\"");
            htmlBuilder.Append(">");
            foreach (HtmlNode childNode in Children) htmlBuilder.Append(childNode.OuterHtml());
            htmlBuilder.Append("</").Append(Tag).Append(">");
            return htmlBuilder.ToString();
        }
    }

    internal static class HtmlParser
    {
        private static readonly HashSet<string> VoidTags = new HashSet<string>
        {
            "br", "img", "hr", "meta", "link", "input", "source", "wbr", "col", "area", "base"
        };

        public static HtmlNode Parse(string htmlText)
        {
            HtmlNode rootNode = new HtmlNode { Tag = "#root" };
            List<HtmlNode> openStack = new List<HtmlNode> { rootNode };
            string sourceText = htmlText ?? "";
            int positionIndex = 0;
            while (positionIndex < sourceText.Length)
            {
                int tagStart = sourceText.IndexOf('<', positionIndex);
                if (tagStart < 0)
                {
                    AddText(openStack, sourceText.Substring(positionIndex));
                    break;
                }
                if (tagStart > positionIndex)
                    AddText(openStack, sourceText.Substring(positionIndex, tagStart - positionIndex));
                if (sourceText.Substring(tagStart).StartsWith("<!--"))
                {
                    int commentEnd = sourceText.IndexOf("-->", tagStart, StringComparison.Ordinal);
                    positionIndex = commentEnd < 0 ? sourceText.Length : commentEnd + 3;
                    continue;
                }
                int tagEnd = FindTagEnd(sourceText, tagStart);
                if (tagEnd < 0)
                {
                    AddText(openStack, sourceText.Substring(tagStart));
                    break;
                }
                string tagContent = sourceText.Substring(tagStart + 1, tagEnd - tagStart - 1).Trim();
                positionIndex = tagEnd + 1;
                if (tagContent.StartsWith("!") || tagContent.StartsWith("?")) continue;
                if (tagContent.StartsWith("/"))
                {
                    string closingTag = tagContent.Substring(1).Trim().ToLowerInvariant();
                    int spaceIndex = closingTag.IndexOf(' ');
                    if (spaceIndex > 0) closingTag = closingTag.Substring(0, spaceIndex);
                    for (int stackIndex = openStack.Count - 1; stackIndex >= 1; stackIndex--)
                    {
                        if (openStack[stackIndex].Tag == closingTag)
                        {
                            openStack.RemoveRange(stackIndex, openStack.Count - stackIndex);
                            break;
                        }
                    }
                    continue;
                }
                bool selfClosing = tagContent.EndsWith("/");
                if (selfClosing) tagContent = tagContent.Substring(0, tagContent.Length - 1).Trim();
                HtmlNode newNode = ParseTag(tagContent);
                if (newNode.Tag == "script" || newNode.Tag == "style")
                {
                    string closeMarker = "</" + newNode.Tag + ">";
                    int closeIndex = sourceText.IndexOf(closeMarker, positionIndex, StringComparison.OrdinalIgnoreCase);
                    string rawInner = closeIndex < 0
                        ? sourceText.Substring(positionIndex)
                        : sourceText.Substring(positionIndex, closeIndex - positionIndex);
                    newNode.Children.Add(new HtmlNode { Tag = "#text", Text = rawInner });
                    openStack[openStack.Count - 1].Children.Add(newNode);
                    positionIndex = closeIndex < 0 ? sourceText.Length : closeIndex + closeMarker.Length;
                    continue;
                }
                // Implicit closing for common cases.
                string topTag = openStack[openStack.Count - 1].Tag;
                if ((newNode.Tag == "li" && topTag == "li") || (newNode.Tag == "p" && topTag == "p")
                    || (newNode.Tag == "tr" && topTag == "tr")
                    || ((newNode.Tag == "td" || newNode.Tag == "th") && (topTag == "td" || topTag == "th")))
                    openStack.RemoveAt(openStack.Count - 1);
                openStack[openStack.Count - 1].Children.Add(newNode);
                if (!selfClosing && !VoidTags.Contains(newNode.Tag))
                    openStack.Add(newNode);
            }
            return rootNode;
        }

        private static int FindTagEnd(string sourceText, int tagStart)
        {
            bool inQuoteFlag = false;
            char quoteChar = '"';
            for (int scanIndex = tagStart + 1; scanIndex < sourceText.Length; scanIndex++)
            {
                char scanChar = sourceText[scanIndex];
                if (inQuoteFlag)
                {
                    if (scanChar == quoteChar) inQuoteFlag = false;
                }
                else if (scanChar == '"' || scanChar == '\'')
                {
                    inQuoteFlag = true; quoteChar = scanChar;
                }
                else if (scanChar == '>') return scanIndex;
            }
            return -1;
        }

        private static void AddText(List<HtmlNode> openStack, string rawText)
        {
            if (rawText.Length == 0) return;
            openStack[openStack.Count - 1].Children.Add(
                new HtmlNode { Tag = "#text", Text = DecodeEntities(rawText) });
        }

        private static HtmlNode ParseTag(string tagContent)
        {
            HtmlNode parsedNode = new HtmlNode();
            int nameEnd = 0;
            while (nameEnd < tagContent.Length && !char.IsWhiteSpace(tagContent[nameEnd]))
                nameEnd++;
            parsedNode.Tag = tagContent.Substring(0, nameEnd).ToLowerInvariant();
            string attrText = nameEnd < tagContent.Length ? tagContent.Substring(nameEnd) : "";
            MatchCollection attrMatches = Regex.Matches(attrText,
                "([a-zA-Z0-9_:\\-]+)(?:\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s\"'>]+)))?");
            foreach (Match attrMatch in attrMatches)
            {
                string attrName = attrMatch.Groups[1].Value.ToLowerInvariant();
                string attrValue = attrMatch.Groups[2].Success ? attrMatch.Groups[2].Value
                    : attrMatch.Groups[3].Success ? attrMatch.Groups[3].Value
                    : attrMatch.Groups[4].Success ? attrMatch.Groups[4].Value : "";
                parsedNode.Attrs[attrName] = DecodeEntities(attrValue);
            }
            return parsedNode;
        }

        public static string DecodeEntities(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return "";
            string decodedText = rawText
                .Replace("&nbsp;", " ").Replace("&lt;", "<").Replace("&gt;", ">")
                .Replace("&quot;", "\"").Replace("&#39;", "'").Replace("&apos;", "'")
                .Replace("&copy;", "©");
            decodedText = Regex.Replace(decodedText, "&#(\\d+);", delegate(Match entityMatch)
            {
                int codePoint;
                return int.TryParse(entityMatch.Groups[1].Value, out codePoint)
                    ? ((char)codePoint).ToString() : entityMatch.Value;
            });
            return decodedText.Replace("&amp;", "&");
        }
    }

    internal static class InlineFormat
    {
        // Block text uses a small Markdown-like inline notation:
        // **bold**, *italic*, ~~strike~~, `code`, [text](url), line breaks.
        public static string ToHtml(string inlineText)
        {
            if (string.IsNullOrEmpty(inlineText)) return "";
            string htmlText = TextUtil.Esc(inlineText);
            htmlText = Regex.Replace(htmlText, "`([^`]+)`", "<code>$1</code>");
            htmlText = Regex.Replace(htmlText, "\\*\\*([^*]+)\\*\\*", "<strong>$1</strong>");
            htmlText = Regex.Replace(htmlText, "~~([^~]+)~~", "<del>$1</del>");
            htmlText = Regex.Replace(htmlText, "(?<![*])\\*([^*\\n]+)\\*(?![*])", "<em>$1</em>");
            htmlText = Regex.Replace(htmlText, "\\[([^\\]]+)\\]\\(([^)\\s]+)\\)",
                delegate(Match linkMatch)
                {
                    string linkUrl = linkMatch.Groups[2].Value;
                    if (linkUrl.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                        return linkMatch.Groups[1].Value;
                    return "<a href=\"" + linkUrl + "\">" + linkMatch.Groups[1].Value + "</a>";
                });
            htmlText = htmlText.Replace("\r\n", "\n").Replace("\n", "<br>\n");
            return htmlText;
        }

        // Convert an inline HTML subtree back to the notation above.
        public static string FromHtml(HtmlNode parentNode)
        {
            StringBuilder inlineBuilder = new StringBuilder();
            foreach (HtmlNode childNode in parentNode.Children)
                AppendInline(inlineBuilder, childNode);
            return inlineBuilder.ToString().Trim();
        }

        private static void AppendInline(StringBuilder inlineBuilder, HtmlNode node)
        {
            switch (node.Tag)
            {
                case "#text":
                    inlineBuilder.Append(node.Text.Replace("\r", "").Replace("\n", " "));
                    break;
                case "br": inlineBuilder.Append("\n"); break;
                case "strong":
                case "b":
                    inlineBuilder.Append("**").Append(FromHtml(node)).Append("**"); break;
                case "em":
                case "i":
                    inlineBuilder.Append("*").Append(FromHtml(node)).Append("*"); break;
                case "del":
                case "s":
                case "strike":
                    inlineBuilder.Append("~~").Append(FromHtml(node)).Append("~~"); break;
                case "code":
                    inlineBuilder.Append("`").Append(node.InnerText()).Append("`"); break;
                case "a":
                    {
                        string linkText = FromHtml(node);
                        string linkHref = node.Attr("href");
                        if (linkHref.Length == 0) inlineBuilder.Append(linkText);
                        else inlineBuilder.Append("[").Append(linkText).Append("](").Append(linkHref).Append(")");
                        break;
                    }
                case "script":
                case "style":
                    break;
                default:
                    foreach (HtmlNode grandChild in node.Children)
                        AppendInline(inlineBuilder, grandChild);
                    break;
            }
        }
    }

    internal static class BlockConvert
    {
        // HTML (body fragment or full page) -> blocks. Word/Excel paste and
        // WYSIWYG save also go through here; Word classes/styles are dropped.
        public static List<Block> HtmlToBlocks(string htmlText, Func<string, string> imageMapper)
        {
            HtmlNode rootNode = HtmlParser.Parse(htmlText);
            HtmlNode bodyNode = rootNode.FirstDescendant("body");
            HtmlNode containerNode = bodyNode ?? rootNode;
            List<Block> resultBlocks = new List<Block>();
            ConvertChildren(containerNode, resultBlocks, imageMapper);
            return resultBlocks;
        }

        private static void ConvertChildren(HtmlNode parentNode, List<Block> resultBlocks,
            Func<string, string> imageMapper)
        {
            foreach (HtmlNode childNode in parentNode.Children)
                ConvertNode(childNode, resultBlocks, imageMapper);
        }

        private static void ConvertNode(HtmlNode node, List<Block> resultBlocks,
            Func<string, string> imageMapper)
        {
            switch (node.Tag)
            {
                case "#text":
                    {
                        string plainText = node.Text.Trim();
                        if (plainText.Length > 0)
                            resultBlocks.Add(new Block { Type = "paragraph", Text = plainText });
                        break;
                    }
                case "script":
                case "style":
                case "head":
                case "meta":
                case "link":
                case "title":
                    break;
                case "h1": case "h2": case "h3": case "h4": case "h5": case "h6":
                    resultBlocks.Add(new Block
                    {
                        Type = "heading",
                        Level = int.Parse(node.Tag.Substring(1)),
                        Text = InlineFormat.FromHtml(node)
                    });
                    break;
                case "p":
                    {
                        HtmlNode imageNode = node.FirstDescendant("img");
                        string paragraphText = InlineFormat.FromHtml(node);
                        if (imageNode != null && paragraphText.Length == 0)
                        {
                            resultBlocks.Add(ImageBlock(imageNode, imageMapper));
                        }
                        else if (paragraphText.Length > 0)
                        {
                            // Word heading styles arrive as p with class MsoTitle etc.
                            string classText = node.Attr("class");
                            if (classText.Contains("MsoTitle"))
                                resultBlocks.Add(new Block { Type = "heading", Level = 1, Text = paragraphText });
                            else if (classText.Contains("MsoHeading"))
                                resultBlocks.Add(new Block { Type = "heading", Level = 2, Text = paragraphText });
                            else
                                resultBlocks.Add(new Block { Type = "paragraph", Text = paragraphText });
                        }
                        break;
                    }
                case "ul":
                case "ol":
                    {
                        Block listBlock = new Block { Type = "list", Ordered = node.Tag == "ol" };
                        foreach (HtmlNode itemNode in node.Children)
                            if (itemNode.Tag == "li")
                                listBlock.Items.Add(InlineFormat.FromHtml(itemNode));
                        if (listBlock.Items.Count > 0) resultBlocks.Add(listBlock);
                        break;
                    }
                case "blockquote":
                    resultBlocks.Add(new Block { Type = "quote", Text = InlineFormat.FromHtml(node) });
                    break;
                case "pre":
                    resultBlocks.Add(new Block { Type = "code", Text = node.InnerText().Trim() });
                    break;
                case "hr":
                    resultBlocks.Add(new Block { Type = "hr" });
                    break;
                case "img":
                    resultBlocks.Add(ImageBlock(node, imageMapper));
                    break;
                case "figure":
                    {
                        HtmlNode figureImage = node.FirstDescendant("img");
                        HtmlNode figureCaption = node.FirstDescendant("figcaption");
                        if (figureImage != null)
                        {
                            Block figureBlock = ImageBlock(figureImage, imageMapper);
                            if (figureCaption != null) figureBlock.Caption = figureCaption.InnerText().Trim();
                            resultBlocks.Add(figureBlock);
                        }
                        break;
                    }
                case "table":
                    resultBlocks.Add(TableBlock(node));
                    break;
                case "details":
                    {
                        HtmlNode summaryNode = node.FirstDescendant("summary");
                        Block faqBlock = new Block
                        {
                            Type = "faq",
                            Text = summaryNode != null ? summaryNode.InnerText().Trim() : ""
                        };
                        StringBuilder answerBuilder = new StringBuilder();
                        foreach (HtmlNode faqChild in node.Children)
                            if (faqChild.Tag != "summary")
                                answerBuilder.Append(InlineFormat.FromHtml(
                                    new HtmlNode { Tag = "div", Children = new List<HtmlNode> { faqChild } }));
                        faqBlock.Items.Add(answerBuilder.ToString().Trim());
                        resultBlocks.Add(faqBlock);
                        break;
                    }
                case "div":
                case "section":
                case "article":
                case "main":
                case "span":
                case "center":
                case "font":
                    {
                        string blockId = node.Attr("data-corridor-block");
                        if (blockId.Length > 0)
                        {
                            // Locked/special block round-tripped from WYSIWYG.
                            Block specialBlock = SpecialBlockFromNode(node, blockId);
                            if (specialBlock != null) { resultBlocks.Add(specialBlock); break; }
                        }
                        ConvertChildren(node, resultBlocks, imageMapper);
                        break;
                    }
                default:
                    {
                        string fallbackText = InlineFormat.FromHtml(node);
                        if (fallbackText.Length > 0)
                            resultBlocks.Add(new Block { Type = "paragraph", Text = fallbackText });
                        break;
                    }
            }
        }

        private static Block SpecialBlockFromNode(HtmlNode node, string blockType)
        {
            Block specialBlock = new Block { Type = blockType };
            specialBlock.RefId = node.Attr("data-ref");
            specialBlock.Href = node.Attr("data-href");
            specialBlock.Src = node.Attr("data-src");
            int countValue;
            if (int.TryParse(node.Attr("data-count"), out countValue)) specialBlock.Count = countValue;
            if (blockType == "html")
                specialBlock.Text = node.Attr("data-raw");
            else
                specialBlock.Text = node.Attr("data-text");
            return specialBlock;
        }

        private static Block ImageBlock(HtmlNode imageNode, Func<string, string> imageMapper)
        {
            string imageSrc = imageNode.Attr("src");
            if (imageMapper != null) imageSrc = imageMapper(imageSrc);
            return new Block
            {
                Type = "image",
                Src = imageSrc,
                Alt = imageNode.Attr("alt"),
                Caption = imageNode.Attr("title")
            };
        }

        public static Block TableBlock(HtmlNode tableNode)
        {
            Block tableBlock = new Block { Type = "table" };
            foreach (HtmlNode rowNode in tableNode.Descendants("tr"))
            {
                List<string> rowCells = new List<string>();
                bool rowIsHeader = false;
                foreach (HtmlNode cellNode in rowNode.Children)
                {
                    if (cellNode.Tag != "td" && cellNode.Tag != "th") continue;
                    if (cellNode.Tag == "th") rowIsHeader = true;
                    string cellText = InlineFormat.FromHtml(cellNode);
                    int colSpan;
                    if (!int.TryParse(cellNode.Attr("colspan"), out colSpan)) colSpan = 1;
                    rowCells.Add(cellText);
                    for (int spanIndex = 1; spanIndex < colSpan; spanIndex++) rowCells.Add("");
                }
                if (rowCells.Count > 0)
                {
                    if (tableBlock.Rows.Count == 0 && rowIsHeader) tableBlock.HeaderRow = true;
                    tableBlock.Rows.Add(rowCells);
                }
            }
            return tableBlock;
        }

        // ---------- Markdown ----------

        public static string BlocksToMarkdown(List<Block> blocks)
        {
            StringBuilder mdBuilder = new StringBuilder();
            foreach (Block block in blocks)
            {
                switch (block.Type)
                {
                    case "heading":
                        mdBuilder.Append(new string('#', Math.Max(1, Math.Min(6, block.Level))))
                                 .Append(" ").Append(block.Text).Append("\n\n");
                        break;
                    case "paragraph":
                    case "quote":
                        if (block.Type == "quote")
                        {
                            foreach (string quoteLine in (block.Text ?? "").Split('\n'))
                                mdBuilder.Append("> ").Append(quoteLine.Trim()).Append("\n");
                            mdBuilder.Append("\n");
                        }
                        else mdBuilder.Append(block.Text).Append("\n\n");
                        break;
                    case "list":
                        for (int itemIndex = 0; itemIndex < block.Items.Count; itemIndex++)
                            mdBuilder.Append(block.Ordered ? (itemIndex + 1) + ". " : "- ")
                                     .Append(block.Items[itemIndex]).Append("\n");
                        mdBuilder.Append("\n");
                        break;
                    case "image":
                        mdBuilder.Append("![").Append(block.Alt).Append("](").Append(block.Src).Append(")");
                        if (!string.IsNullOrEmpty(block.Caption))
                            mdBuilder.Append("\n*").Append(block.Caption).Append("*");
                        mdBuilder.Append("\n\n");
                        break;
                    case "table":
                        AppendMarkdownTable(mdBuilder, block);
                        break;
                    case "hr": mdBuilder.Append("---\n\n"); break;
                    case "code":
                        mdBuilder.Append("```\n").Append(block.Text).Append("\n```\n\n");
                        break;
                    case "button":
                        mdBuilder.Append(":::button ").Append(block.Text).Append(" | ")
                                 .Append(block.Href).Append("\n\n");
                        break;
                    case "faq":
                        mdBuilder.Append(":::faq ").Append(block.Text).Append("\n")
                                 .Append(block.Items.Count > 0 ? block.Items[0] : "").Append("\n:::\n\n");
                        break;
                    case "album":
                        mdBuilder.Append(":::album ").Append(block.RefId).Append("\n\n");
                        break;
                    case "news":
                        mdBuilder.Append(":::news ").Append(block.Count).Append(" ")
                                 .Append(block.RefId).Append("\n\n");
                        break;
                    case "files":
                        mdBuilder.Append(":::files ").Append(block.RefId).Append("\n\n");
                        break;
                    case "map":
                        mdBuilder.Append(":::map ").Append(block.Text).Append("\n\n");
                        break;
                    case "video":
                        mdBuilder.Append(":::video ").Append(block.Src).Append("\n\n");
                        break;
                    case "share":
                        mdBuilder.Append(":::share\n\n");
                        break;
                    case "html":
                        mdBuilder.Append(":::html\n").Append(block.Text).Append("\n:::\n\n");
                        break;
                    default:
                        mdBuilder.Append(":::").Append(block.Type).Append(" ")
                                 .Append(block.Text).Append("\n\n");
                        break;
                }
            }
            return mdBuilder.ToString();
        }

        private static void AppendMarkdownTable(StringBuilder mdBuilder, Block tableBlock)
        {
            if (tableBlock.Rows.Count == 0) return;
            int columnCount = 0;
            foreach (List<string> rowCells in tableBlock.Rows)
                columnCount = Math.Max(columnCount, rowCells.Count);
            for (int rowIndex = 0; rowIndex < tableBlock.Rows.Count; rowIndex++)
            {
                mdBuilder.Append("|");
                for (int colIndex = 0; colIndex < columnCount; colIndex++)
                {
                    string cellText = colIndex < tableBlock.Rows[rowIndex].Count
                        ? tableBlock.Rows[rowIndex][colIndex].Replace("|", "\\|").Replace("\n", " ") : "";
                    mdBuilder.Append(" ").Append(cellText).Append(" |");
                }
                mdBuilder.Append("\n");
                if (rowIndex == 0)
                {
                    mdBuilder.Append("|");
                    for (int colIndex = 0; colIndex < columnCount; colIndex++) mdBuilder.Append(" --- |");
                    mdBuilder.Append("\n");
                }
            }
            mdBuilder.Append("\n");
        }

        public static List<Block> MarkdownToBlocks(string markdownText)
        {
            List<Block> resultBlocks = new List<Block>();
            string[] lines = (markdownText ?? "").Replace("\r\n", "\n").Split('\n');
            int lineIndex = 0;
            while (lineIndex < lines.Length)
            {
                string lineText = lines[lineIndex].TrimEnd();
                string trimmedLine = lineText.Trim();
                if (trimmedLine.Length == 0) { lineIndex++; continue; }

                Match headingMatch = Regex.Match(trimmedLine, "^(#{1,6})\\s+(.*)$");
                if (headingMatch.Success)
                {
                    resultBlocks.Add(new Block
                    {
                        Type = "heading",
                        Level = headingMatch.Groups[1].Value.Length,
                        Text = headingMatch.Groups[2].Value.Trim()
                    });
                    lineIndex++; continue;
                }
                if (trimmedLine == "---" || trimmedLine == "***")
                {
                    resultBlocks.Add(new Block { Type = "hr" });
                    lineIndex++; continue;
                }
                if (trimmedLine.StartsWith("```"))
                {
                    StringBuilder codeBuilder = new StringBuilder();
                    lineIndex++;
                    while (lineIndex < lines.Length && !lines[lineIndex].Trim().StartsWith("```"))
                    {
                        codeBuilder.Append(lines[lineIndex]).Append("\n");
                        lineIndex++;
                    }
                    lineIndex++;
                    resultBlocks.Add(new Block { Type = "code", Text = codeBuilder.ToString().TrimEnd() });
                    continue;
                }
                if (trimmedLine.StartsWith(":::"))
                {
                    string directiveText = trimmedLine.Substring(3).Trim();
                    string directiveName = directiveText.Split(' ')[0];
                    string directiveArg = directiveText.Length > directiveName.Length
                        ? directiveText.Substring(directiveName.Length).Trim() : "";
                    lineIndex++;
                    if (directiveName == "html" || directiveName == "faq")
                    {
                        StringBuilder bodyBuilder = new StringBuilder();
                        while (lineIndex < lines.Length && lines[lineIndex].Trim() != ":::")
                        {
                            bodyBuilder.Append(lines[lineIndex]).Append("\n");
                            lineIndex++;
                        }
                        lineIndex++;
                        if (directiveName == "html")
                            resultBlocks.Add(new Block { Type = "html", Text = bodyBuilder.ToString().TrimEnd() });
                        else
                        {
                            Block faqBlock = new Block { Type = "faq", Text = directiveArg };
                            faqBlock.Items.Add(bodyBuilder.ToString().Trim());
                            resultBlocks.Add(faqBlock);
                        }
                        continue;
                    }
                    Block directiveBlock = new Block { Type = directiveName };
                    switch (directiveName)
                    {
                        case "button":
                            {
                                string[] buttonParts = directiveArg.Split('|');
                                directiveBlock.Text = buttonParts[0].Trim();
                                directiveBlock.Href = buttonParts.Length > 1 ? buttonParts[1].Trim() : "";
                                break;
                            }
                        case "album": directiveBlock.RefId = directiveArg; break;
                        case "files": directiveBlock.RefId = directiveArg; break;
                        case "news":
                            {
                                string[] newsParts = directiveArg.Split(new char[] { ' ' }, 2);
                                int newsCount;
                                if (int.TryParse(newsParts[0], out newsCount)) directiveBlock.Count = newsCount;
                                if (newsParts.Length > 1) directiveBlock.RefId = newsParts[1].Trim();
                                break;
                            }
                        case "map": directiveBlock.Text = directiveArg; break;
                        case "video": directiveBlock.Src = directiveArg; break;
                        default: directiveBlock.Text = directiveArg; break;
                    }
                    resultBlocks.Add(directiveBlock);
                    continue;
                }
                Match imageMatch = Regex.Match(trimmedLine, "^!\\[([^\\]]*)\\]\\(([^)]+)\\)$");
                if (imageMatch.Success)
                {
                    Block imageBlock = new Block
                    {
                        Type = "image",
                        Alt = imageMatch.Groups[1].Value,
                        Src = imageMatch.Groups[2].Value
                    };
                    if (lineIndex + 1 < lines.Length)
                    {
                        Match captionMatch = Regex.Match(lines[lineIndex + 1].Trim(), "^\\*([^*]+)\\*$");
                        if (captionMatch.Success)
                        {
                            imageBlock.Caption = captionMatch.Groups[1].Value;
                            lineIndex++;
                        }
                    }
                    resultBlocks.Add(imageBlock);
                    lineIndex++; continue;
                }
                if (trimmedLine.StartsWith(">"))
                {
                    StringBuilder quoteBuilder = new StringBuilder();
                    while (lineIndex < lines.Length && lines[lineIndex].Trim().StartsWith(">"))
                    {
                        quoteBuilder.Append(lines[lineIndex].Trim().TrimStart('>').Trim()).Append("\n");
                        lineIndex++;
                    }
                    resultBlocks.Add(new Block { Type = "quote", Text = quoteBuilder.ToString().Trim() });
                    continue;
                }
                if (Regex.IsMatch(trimmedLine, "^([-*+]|\\d+\\.)\\s+"))
                {
                    Block listBlock = new Block
                    {
                        Type = "list",
                        Ordered = Regex.IsMatch(trimmedLine, "^\\d+\\.")
                    };
                    while (lineIndex < lines.Length
                           && Regex.IsMatch(lines[lineIndex].Trim(), "^([-*+]|\\d+\\.)\\s+"))
                    {
                        listBlock.Items.Add(Regex.Replace(lines[lineIndex].Trim(),
                            "^([-*+]|\\d+\\.)\\s+", ""));
                        lineIndex++;
                    }
                    resultBlocks.Add(listBlock);
                    continue;
                }
                if (trimmedLine.StartsWith("|"))
                {
                    Block tableBlock = new Block { Type = "table", HeaderRow = true };
                    while (lineIndex < lines.Length && lines[lineIndex].Trim().StartsWith("|"))
                    {
                        string tableLine = lines[lineIndex].Trim();
                        lineIndex++;
                        if (Regex.IsMatch(tableLine, "^\\|[\\s:|-]+\\|$")) continue;
                        List<string> rowCells = new List<string>();
                        foreach (string cellPart in tableLine.Trim('|').Split('|'))
                            rowCells.Add(cellPart.Trim().Replace("\\|", "|"));
                        tableBlock.Rows.Add(rowCells);
                    }
                    resultBlocks.Add(tableBlock);
                    continue;
                }
                // Paragraph: gather until blank line or next block starter.
                StringBuilder paragraphBuilder = new StringBuilder();
                while (lineIndex < lines.Length)
                {
                    string paragraphLine = lines[lineIndex].Trim();
                    if (paragraphLine.Length == 0) break;
                    if (paragraphBuilder.Length > 0
                        && (Regex.IsMatch(paragraphLine, "^#{1,6}\\s") || paragraphLine.StartsWith(":::")
                            || paragraphLine.StartsWith("|") || paragraphLine.StartsWith(">")))
                        break;
                    if (paragraphBuilder.Length > 0) paragraphBuilder.Append("\n");
                    paragraphBuilder.Append(paragraphLine);
                    lineIndex++;
                }
                resultBlocks.Add(new Block { Type = "paragraph", Text = paragraphBuilder.ToString() });
            }
            return resultBlocks;
        }

        // CSV text -> table block (delimiter auto-detected).
        public static Block CsvToTable(string csvText)
        {
            string[] csvLines = (csvText ?? "").Replace("\r\n", "\n").Split('\n');
            char delimiterChar = ',';
            if (csvLines.Length > 0)
            {
                if (csvLines[0].Contains("\t")) delimiterChar = '\t';
                else if (csvLines[0].Contains(";") && !csvLines[0].Contains(",")) delimiterChar = ';';
            }
            Block tableBlock = new Block { Type = "table", HeaderRow = true };
            foreach (string csvLine in csvLines)
            {
                if (csvLine.Trim().Length == 0) continue;
                List<string> rowCells = new List<string>();
                foreach (string cellPart in SplitCsvLine(csvLine, delimiterChar))
                    rowCells.Add(cellPart.Trim());
                tableBlock.Rows.Add(rowCells);
            }
            return tableBlock;
        }

        private static List<string> SplitCsvLine(string csvLine, char delimiterChar)
        {
            List<string> cellList = new List<string>();
            StringBuilder cellBuilder = new StringBuilder();
            bool inQuoteFlag = false;
            for (int charIndex = 0; charIndex < csvLine.Length; charIndex++)
            {
                char currentChar = csvLine[charIndex];
                if (inQuoteFlag)
                {
                    if (currentChar == '"')
                    {
                        if (charIndex + 1 < csvLine.Length && csvLine[charIndex + 1] == '"')
                        {
                            cellBuilder.Append('"'); charIndex++;
                        }
                        else inQuoteFlag = false;
                    }
                    else cellBuilder.Append(currentChar);
                }
                else if (currentChar == '"') inQuoteFlag = true;
                else if (currentChar == delimiterChar)
                {
                    cellList.Add(cellBuilder.ToString());
                    cellBuilder.Length = 0;
                }
                else cellBuilder.Append(currentChar);
            }
            cellList.Add(cellBuilder.ToString());
            return cellList;
        }
    }
}
