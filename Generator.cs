// Static site generation and pre-publish checks.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CorridorCms
{
    public class GenerateResult
    {
        public List<string> Notices { get; set; }
        public List<string> Problems { get; set; }
        public int PageCount { get; set; }
        public GenerateResult()
        {
            Notices = new List<string>();
            Problems = new List<string>();
        }
    }

    internal class RenderContext
    {
        public Project Project { get; set; }
        public string PageDir { get; set; }     // output directory of current page, "" = root
        public string PageTitle { get; set; }
        public string PageUrlPath { get; set; } // e.g. about.html, news/2026/x.html
        public string Rel(string sitePath)
        {
            return TextUtil.RelativeUrl(PageDir, sitePath);
        }
    }

    internal static class Generator
    {
        public static string PageOutputPath(string slugText)
        {
            if (string.IsNullOrEmpty(slugText) || slugText == "index") return "index.html";
            return slugText.Trim('/') + ".html";
        }
        public static string NewsOutputPath(NewsItem news)
        {
            return "news/" + news.DateValue().ToString("yyyy") + "/" + news.Slug + ".html";
        }
        public static string AlbumOutputPath(AlbumItem album)
        {
            return "albums/" + album.Slug + ".html";
        }

        public static List<NewsItem> PublishedNews(Project project, GenerateResult result)
        {
            List<NewsItem> publishedList = new List<NewsItem>();
            foreach (NewsItem news in project.News)
            {
                if (news.Draft) continue;
                if (news.DateValue() > DateTime.Today)
                {
                    if (result != null)
                        result.Notices.Add("未来の日付のため除外: ニュース「" + news.Title
                            + "」(" + news.Date + ")");
                    continue;
                }
                publishedList.Add(news);
            }
            publishedList.Sort(delegate(NewsItem newsA, NewsItem newsB)
            {
                int dateCompare = newsB.DateValue().CompareTo(newsA.DateValue());
                return dateCompare != 0 ? dateCompare
                    : string.Compare(newsA.Title, newsB.Title, StringComparison.Ordinal);
            });
            return publishedList;
        }

        public static GenerateResult Generate(Project project)
        {
            GenerateResult result = new GenerateResult();
            string outputDir = project.OutputDir;
            // Clean previously generated files but keep the folder itself.
            if (Directory.Exists(outputDir))
            {
                foreach (string oldFile in new List<string>(FileUtil.AllFiles(outputDir)))
                    File.Delete(oldFile);
            }
            FileUtil.EnsureDir(outputDir);

            CopyAssets(project, result);
            FileUtil.WriteText(Path.Combine(outputDir, "assets", "corridor.css"), DefaultTemplates.CorridorCss);
            FileUtil.WriteText(Path.Combine(outputDir, "assets", "corridor.js"), DefaultTemplates.CorridorJs);

            List<NewsItem> publishedNews = PublishedNews(project, result);
            List<SearchEntry> searchEntries = new List<SearchEntry>();

            foreach (PageItem page in project.Pages)
            {
                if (page.Draft) continue;
                string outputPath = PageOutputPath(page.Slug);
                RenderContext context = NewContext(project, outputPath, page.Title);
                string contentHtml = !string.IsNullOrEmpty(page.RawHtml)
                    ? page.RawHtml
                    : RenderBlocks(project, page.Blocks, context);
                string pageHtml = ApplyTemplate(project, page.Template, context,
                    page.Title, page.Description, contentHtml, BreadcrumbHtml(project, context, page));
                WriteOutput(project, outputPath, pageHtml);
                result.PageCount++;
                searchEntries.Add(new SearchEntry
                {
                    Title = page.Title, Url = outputPath,
                    Text = BlocksPlainText(page.Blocks)
                });
            }

            GenerateNews(project, publishedNews, result, searchEntries);
            GenerateAlbums(project, result, searchEntries);
            GenerateFilesPage(project, result, searchEntries);
            GenerateSearchPage(project, searchEntries);
            GenerateSitemaps(project, publishedNews);
            GenerateRss(project, publishedNews);
            Generate404(project);
            return result;
        }

        private class SearchEntry
        {
            public string Title { get; set; }
            public string Url { get; set; }
            public string Text { get; set; }
        }

        private static RenderContext NewContext(Project project, string outputPath, string pageTitle)
        {
            return new RenderContext
            {
                Project = project,
                PageDir = TextUtil.DirOf(outputPath),
                PageTitle = pageTitle,
                PageUrlPath = outputPath
            };
        }

        private static void WriteOutput(Project project, string outputPath, string htmlText)
        {
            FileUtil.WriteText(Path.Combine(project.OutputDir, outputPath.Replace('/', '\\')), htmlText);
        }

        public static void CopyAssetsForPreview(Project project)
        {
            FileUtil.EnsureDir(project.OutputDir);
            CopyAssets(project, new GenerateResult());
        }

        private static void CopyAssets(Project project, GenerateResult result)
        {
            string assetsDir = project.AssetsDir;
            if (!Directory.Exists(assetsDir)) return;
            foreach (string assetFile in FileUtil.AllFiles(assetsDir))
            {
                string relativePath = FileUtil.ToSlash(
                    assetFile.Substring(project.Root.Length).TrimStart('\\', '/'));
                string destPath = Path.Combine(project.OutputDir, relativePath.Replace('/', '\\'));
                if (relativePath.StartsWith("assets/images/") && ImageUtil.IsRasterImage(assetFile))
                {
                    // Display-size copy + thumbnail; originals are not shipped.
                    string jpegDest = ChangeExtension(destPath, ".jpg");
                    if (!ImageUtil.ResizeJpeg(assetFile, jpegDest, project.Settings.ImageMaxWidth, 85))
                    {
                        FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                        File.Copy(assetFile, destPath, true);
                    }
                    string thumbDest = ThumbPath(destPath);
                    ImageUtil.ResizeJpeg(assetFile, thumbDest, project.Settings.ThumbWidth, 80);
                }
                else
                {
                    FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                    File.Copy(assetFile, destPath, true);
                }
            }
        }

        public static string DisplayImagePath(string projectRelativePath)
        {
            if (string.IsNullOrEmpty(projectRelativePath)) return "";
            if (projectRelativePath.StartsWith("assets/images/")
                && ImageUtil.IsRasterImage(projectRelativePath))
                return ChangeExtension(projectRelativePath, ".jpg");
            return projectRelativePath;
        }
        public static string ThumbImagePath(string projectRelativePath)
        {
            string displayPath = DisplayImagePath(projectRelativePath);
            int dotIndex = displayPath.LastIndexOf('.');
            if (dotIndex < 0) return displayPath + ".thumb.jpg";
            return displayPath.Substring(0, dotIndex) + ".thumb.jpg";
        }
        private static string ThumbPath(string destPath)
        {
            return ChangeExtension(destPath, ".thumb.jpg");
        }
        private static string ChangeExtension(string pathText, string newExtension)
        {
            int dotIndex = pathText.LastIndexOf('.');
            int slashIndex = Math.Max(pathText.LastIndexOf('/'), pathText.LastIndexOf('\\'));
            if (dotIndex > slashIndex) return pathText.Substring(0, dotIndex) + newExtension;
            return pathText + newExtension;
        }

        // ---------- template application ----------

        public static string ApplyTemplate(Project project, string templateName, RenderContext context,
            string pageTitle, string description, string contentHtml, string breadcrumbHtml)
        {
            string templateText = ProjectStore.LoadTemplate(project, templateName);
            string cssTags = CssTags(project, context);
            string ogpTags = OgpTags(project, context, pageTitle, description);
            string faviconTag = "";
            if (!string.IsNullOrEmpty(project.Settings.Favicon))
                faviconTag = "<link rel=\"icon\" href=\"" + context.Rel(project.Settings.Favicon) + "\">";
            string replacedText = templateText
                .Replace("{{title}}", TextUtil.Esc(pageTitle))
                .Replace("{{site_title}}", TextUtil.Esc(project.Settings.SiteTitle))
                .Replace("{{description}}", TextUtil.Esc(description ?? ""))
                .Replace("{{content}}", contentHtml)
                .Replace("{{menu}}", MenuHtml(project, context))
                .Replace("{{breadcrumb}}", breadcrumbHtml ?? "")
                .Replace("{{css}}", cssTags)
                .Replace("{{ogp}}", ogpTags)
                .Replace("{{favicon}}", faviconTag)
                .Replace("{{analytics}}", project.Settings.AnalyticsTag ?? "")
                .Replace("{{search_console}}", project.Settings.SearchConsoleTag ?? "")
                .Replace("{{home_url}}", context.Rel("index.html"))
                .Replace("{{news_latest}}", NewsLatestHtml(project, context,
                    project.Settings.TopNewsCount, ""))
                .Replace("{{share}}", ShareHtml(project, context));
            // Any leftover placeholders are removed so they never ship.
            replacedText = Regex.Replace(replacedText, "\\{\\{[a-z_]+\\}\\}", "");
            // Corridor helper assets for lightbox etc.
            string helperTags = "<link rel=\"stylesheet\" href=\"" + context.Rel("assets/corridor.css")
                + "\">\n<script src=\"" + context.Rel("assets/corridor.js") + "\" defer></script>\n";
            int headClose = replacedText.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headClose >= 0)
                replacedText = replacedText.Insert(headClose, helperTags);
            return replacedText;
        }

        private static string CssTags(Project project, RenderContext context)
        {
            StringBuilder cssBuilder = new StringBuilder();
            foreach (string cssPath in project.Settings.CssFiles)
            {
                if (string.IsNullOrWhiteSpace(cssPath)) continue;
                cssBuilder.Append("<link rel=\"stylesheet\" href=\"")
                          .Append(context.Rel(cssPath.Trim())).Append("\">\n");
            }
            return cssBuilder.ToString();
        }

        private static string OgpTags(Project project, RenderContext context,
            string pageTitle, string description)
        {
            StringBuilder ogpBuilder = new StringBuilder();
            ogpBuilder.Append("<meta property=\"og:title\" content=\"")
                      .Append(TextUtil.Esc(pageTitle)).Append("\">\n");
            ogpBuilder.Append("<meta property=\"og:description\" content=\"")
                      .Append(TextUtil.Esc(description ?? "")).Append("\">\n");
            ogpBuilder.Append("<meta property=\"og:type\" content=\"article\">\n");
            if (!string.IsNullOrEmpty(project.Settings.BaseUrl))
                ogpBuilder.Append("<meta property=\"og:url\" content=\"")
                          .Append(TextUtil.Esc(JoinUrl(project.Settings.BaseUrl, context.PageUrlPath)))
                          .Append("\">\n");
            return ogpBuilder.ToString();
        }

        public static string JoinUrl(string baseUrl, string pathText)
        {
            return baseUrl.TrimEnd('/') + "/" + pathText.TrimStart('/');
        }

        private static string MenuHtml(Project project, RenderContext context)
        {
            List<PageItem> menuPages = new List<PageItem>();
            foreach (PageItem page in project.Pages)
                if (page.InMenu && !page.Draft) menuPages.Add(page);
            menuPages.Sort(delegate(PageItem pageA, PageItem pageB)
            {
                int orderCompare = pageA.MenuOrder.CompareTo(pageB.MenuOrder);
                return orderCompare != 0 ? orderCompare
                    : string.Compare(pageA.Title, pageB.Title, StringComparison.Ordinal);
            });
            StringBuilder menuBuilder = new StringBuilder();
            menuBuilder.Append("<nav><ul class=\"site-menu\">\n");
            foreach (PageItem page in menuPages)
            {
                string pagePath = PageOutputPath(page.Slug);
                string currentClass = pagePath == context.PageUrlPath ? " class=\"current\"" : "";
                menuBuilder.Append("<li><a href=\"").Append(context.Rel(pagePath)).Append("\"")
                           .Append(currentClass).Append(">").Append(TextUtil.Esc(page.Title))
                           .Append("</a></li>\n");
            }
            menuBuilder.Append("<li><a href=\"").Append(context.Rel("news/index.html"))
                       .Append("\">ニュース</a></li>\n");
            menuBuilder.Append("<li><a href=\"").Append(context.Rel("albums/index.html"))
                       .Append("\">フォトアルバム</a></li>\n");
            menuBuilder.Append("<li><a href=\"").Append(context.Rel("files/index.html"))
                       .Append("\">ファイル</a></li>\n");
            menuBuilder.Append("<li><a href=\"").Append(context.Rel("search.html"))
                       .Append("\">検索</a></li>\n");
            menuBuilder.Append("</ul></nav>");
            return menuBuilder.ToString();
        }

        private static string BreadcrumbHtml(Project project, RenderContext context, PageItem page)
        {
            if (page == null || string.IsNullOrEmpty(page.Slug) || page.Slug == "index") return "";
            StringBuilder crumbBuilder = new StringBuilder();
            crumbBuilder.Append("<nav class=\"breadcrumb\"><a href=\"")
                        .Append(context.Rel("index.html")).Append("\">トップ</a>");
            string[] slugParts = page.Slug.Split('/');
            string accumulatedPath = "";
            for (int partIndex = 0; partIndex < slugParts.Length - 1; partIndex++)
            {
                accumulatedPath = accumulatedPath.Length == 0
                    ? slugParts[partIndex] : accumulatedPath + "/" + slugParts[partIndex];
                PageItem parentPage = FindPageBySlug(project, accumulatedPath);
                crumbBuilder.Append(" &gt; ");
                if (parentPage != null)
                    crumbBuilder.Append("<a href=\"")
                        .Append(context.Rel(PageOutputPath(parentPage.Slug))).Append("\">")
                        .Append(TextUtil.Esc(parentPage.Title)).Append("</a>");
                else
                    crumbBuilder.Append(TextUtil.Esc(slugParts[partIndex]));
            }
            crumbBuilder.Append(" &gt; ").Append(TextUtil.Esc(page.Title)).Append("</nav>");
            return crumbBuilder.ToString();
        }

        private static PageItem FindPageBySlug(Project project, string slugText)
        {
            foreach (PageItem page in project.Pages)
                if (page.Slug == slugText) return page;
            return null;
        }

        private static string ShareHtml(Project project, RenderContext context)
        {
            string pageUrl = !string.IsNullOrEmpty(project.Settings.BaseUrl)
                ? JoinUrl(project.Settings.BaseUrl, context.PageUrlPath) : context.PageUrlPath;
            string encodedUrl = Uri.EscapeDataString(pageUrl);
            string encodedTitle = Uri.EscapeDataString(context.PageTitle + " | " + project.Settings.SiteTitle);
            return "<div class=\"share-buttons\">"
                + "<a href=\"https://twitter.com/intent/tweet?url=" + encodedUrl + "&text=" + encodedTitle
                + "\" target=\"_blank\" rel=\"noopener\">Xで共有</a> "
                + "<a href=\"https://www.facebook.com/sharer/sharer.php?u=" + encodedUrl
                + "\" target=\"_blank\" rel=\"noopener\">Facebookで共有</a> "
                + "<a href=\"https://social-plugins.line.me/lineit/share?url=" + encodedUrl
                + "\" target=\"_blank\" rel=\"noopener\">LINEで共有</a></div>";
        }

        // ---------- block rendering ----------

        public static string RenderBlocks(Project project, List<Block> blocks, RenderContext context)
        {
            StringBuilder htmlBuilder = new StringBuilder();
            foreach (Block block in blocks)
                htmlBuilder.Append(RenderBlock(project, block, context)).Append("\n");
            return htmlBuilder.ToString();
        }

        public static string RenderBlock(Project project, Block block, RenderContext context)
        {
            switch (block.Type)
            {
                case "heading":
                    {
                        int headingLevel = Math.Max(1, Math.Min(6, block.Level));
                        return "<h" + headingLevel + ">" + InlineFormat.ToHtml(block.Text)
                               + "</h" + headingLevel + ">";
                    }
                case "paragraph":
                    return "<p>" + InlineFormat.ToHtml(block.Text) + "</p>";
                case "quote":
                    return "<blockquote><p>" + InlineFormat.ToHtml(block.Text) + "</p></blockquote>";
                case "code":
                    return "<pre><code>" + TextUtil.Esc(block.Text) + "</code></pre>";
                case "hr":
                    return "<hr>";
                case "list":
                    {
                        StringBuilder listBuilder = new StringBuilder();
                        listBuilder.Append(block.Ordered ? "<ol>" : "<ul>");
                        foreach (string itemText in block.Items)
                            listBuilder.Append("<li>").Append(InlineFormat.ToHtml(itemText)).Append("</li>");
                        listBuilder.Append(block.Ordered ? "</ol>" : "</ul>");
                        return listBuilder.ToString();
                    }
                case "image":
                    {
                        string displayPath = DisplayImagePath(block.Src);
                        string imageUrl = IsExternal(block.Src) ? block.Src : context.Rel(displayPath);
                        StringBuilder imageBuilder = new StringBuilder();
                        imageBuilder.Append("<figure><img src=\"").Append(TextUtil.Esc(imageUrl))
                            .Append("\" alt=\"").Append(TextUtil.Esc(block.Alt))
                            .Append("\" loading=\"lazy\">");
                        if (!string.IsNullOrEmpty(block.Caption))
                            imageBuilder.Append("<figcaption>").Append(TextUtil.Esc(block.Caption))
                                        .Append("</figcaption>");
                        imageBuilder.Append("</figure>");
                        return imageBuilder.ToString();
                    }
                case "table":
                    return TableHtml(block);
                case "button":
                    return "<p><a class=\"button-link\" href=\"" + TextUtil.Esc(block.Href) + "\">"
                           + TextUtil.Esc(block.Text) + "</a></p>";
                case "faq":
                    return "<details class=\"faq\"><summary>" + TextUtil.Esc(block.Text)
                           + "</summary><p>"
                           + InlineFormat.ToHtml(block.Items.Count > 0 ? block.Items[0] : "")
                           + "</p></details>";
                case "album":
                    {
                        AlbumItem album = project.FindAlbum(block.RefId);
                        return album == null ? "<!-- album not found -->" : AlbumGridHtml(project, album, context);
                    }
                case "news":
                    return NewsLatestHtml(project, context,
                        block.Count > 0 ? block.Count : project.Settings.TopNewsCount, block.RefId);
                case "files":
                    return FileListHtml(project, context, block.RefId);
                case "map":
                    return "<div class=\"map-embed\"><iframe src=\"https://www.google.com/maps?q="
                           + Uri.EscapeDataString(block.Text ?? "")
                           + "&output=embed\" width=\"100%\" height=\"360\" style=\"border:0\" "
                           + "loading=\"lazy\" title=\"地図\"></iframe></div>";
                case "video":
                    {
                        string videoId = ExtractYouTubeId(block.Src);
                        if (videoId.Length == 0)
                            return "<p><a href=\"" + TextUtil.Esc(block.Src) + "\">動画を見る</a></p>";
                        return "<div class=\"video-embed\"><iframe src=\"https://www.youtube-nocookie.com/embed/"
                               + videoId + "\" width=\"100%\" height=\"400\" style=\"border:0\" "
                               + "loading=\"lazy\" allowfullscreen title=\"動画\"></iframe></div>";
                    }
                case "share":
                    return ShareHtml(project, context);
                case "html":
                    return block.Text ?? "";
                default:
                    return "<p>" + InlineFormat.ToHtml(block.Text) + "</p>";
            }
        }

        public static bool IsExternal(string urlText)
        {
            return !string.IsNullOrEmpty(urlText)
                && (urlText.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || urlText.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                    || urlText.StartsWith("//") || urlText.StartsWith("data:"));
        }

        private static string ExtractYouTubeId(string sourceText)
        {
            if (string.IsNullOrEmpty(sourceText)) return "";
            Match idMatch = Regex.Match(sourceText,
                "(?:youtube\\.com/(?:watch\\?v=|embed/|shorts/)|youtu\\.be/)([A-Za-z0-9_\\-]{6,})");
            if (idMatch.Success) return idMatch.Groups[1].Value;
            if (Regex.IsMatch(sourceText.Trim(), "^[A-Za-z0-9_\\-]{6,}$")) return sourceText.Trim();
            return "";
        }

        private static string TableHtml(Block tableBlock)
        {
            StringBuilder tableBuilder = new StringBuilder();
            tableBuilder.Append("<div class=\"table-wrap\"><table>");
            for (int rowIndex = 0; rowIndex < tableBlock.Rows.Count; rowIndex++)
            {
                tableBuilder.Append("<tr>");
                bool headerRow = tableBlock.HeaderRow && rowIndex == 0;
                foreach (string cellText in tableBlock.Rows[rowIndex])
                    tableBuilder.Append(headerRow ? "<th>" : "<td>")
                                .Append(InlineFormat.ToHtml(cellText))
                                .Append(headerRow ? "</th>" : "</td>");
                tableBuilder.Append("</tr>");
            }
            tableBuilder.Append("</table></div>");
            return tableBuilder.ToString();
        }

        public static string AlbumGridHtml(Project project, AlbumItem album, RenderContext context)
        {
            int columnCount = Math.Max(1, project.Settings.AlbumColumns);
            StringBuilder gridBuilder = new StringBuilder();
            gridBuilder.Append("<div class=\"album-grid\" style=\"grid-template-columns:repeat(")
                       .Append(columnCount).Append(",1fr)\">");
            foreach (PhotoItem photo in album.Photos)
            {
                string thumbUrl = context.Rel(ThumbImagePath(photo.File));
                string fullUrl = context.Rel(DisplayImagePath(photo.File));
                gridBuilder.Append("<figure><img src=\"").Append(TextUtil.Esc(thumbUrl))
                    .Append("\" data-full=\"").Append(TextUtil.Esc(fullUrl))
                    .Append("\" data-caption=\"").Append(TextUtil.Esc(photo.Caption))
                    .Append("\" alt=\"").Append(TextUtil.Esc(photo.Alt))
                    .Append("\" loading=\"lazy\">");
                if (!string.IsNullOrEmpty(photo.Caption))
                    gridBuilder.Append("<figcaption>").Append(TextUtil.Esc(photo.Caption))
                               .Append("</figcaption>");
                gridBuilder.Append("</figure>");
            }
            gridBuilder.Append("</div>");
            return gridBuilder.ToString();
        }

        public static string NewsItemHtml(Project project, NewsItem news, RenderContext context)
        {
            string itemTemplate = null;
            if (!string.IsNullOrEmpty(project.Settings.NewsItemTemplate))
            {
                string itemTemplatePath = Path.Combine(project.TemplatesDir,
                    project.Settings.NewsItemTemplate + ".html");
                if (File.Exists(itemTemplatePath))
                    itemTemplate = FileUtil.ReadTextSmart(itemTemplatePath);
            }
            string newsUrl = context.Rel(NewsOutputPath(news));
            string thumbTag = "";
            if (!string.IsNullOrEmpty(news.Thumbnail))
                thumbTag = "<img class=\"news-thumb\" src=\""
                    + context.Rel(ThumbImagePath(news.Thumbnail))
                    + "\" alt=\"\" loading=\"lazy\">";
            if (itemTemplate != null)
            {
                return itemTemplate
                    .Replace("{{date}}", news.DateValue().ToString("yyyy/MM/dd"))
                    .Replace("{{title}}", TextUtil.Esc(news.Title))
                    .Replace("{{url}}", newsUrl)
                    .Replace("{{thumbnail}}", thumbTag)
                    .Replace("{{summary}}", TextUtil.Esc(news.Summary ?? ""))
                    .Replace("{{category}}", TextUtil.Esc(news.Category ?? ""));
            }
            return "<li>" + thumbTag + "<div><span class=\"news-date\">"
                + news.DateValue().ToString("yyyy/MM/dd") + "</span> "
                + (string.IsNullOrEmpty(news.Category) ? ""
                    : "<span class=\"news-category\">" + TextUtil.Esc(news.Category) + "</span> ")
                + "<a href=\"" + newsUrl + "\">" + TextUtil.Esc(news.Title) + "</a>"
                + (string.IsNullOrEmpty(news.Summary) ? ""
                    : "<p>" + TextUtil.Esc(news.Summary) + "</p>")
                + "</div></li>";
        }

        public static string NewsLatestHtml(Project project, RenderContext context,
            int countValue, string categoryFilter)
        {
            List<NewsItem> publishedNews = PublishedNews(project, null);
            StringBuilder listBuilder = new StringBuilder();
            listBuilder.Append("<ul class=\"news-list\">");
            int shownCount = 0;
            foreach (NewsItem news in publishedNews)
            {
                if (!string.IsNullOrEmpty(categoryFilter) && news.Category != categoryFilter) continue;
                if (shownCount >= countValue) break;
                listBuilder.Append(NewsItemHtml(project, news, context));
                shownCount++;
            }
            listBuilder.Append("</ul>");
            listBuilder.Append("<p><a href=\"").Append(context.Rel("news/index.html"))
                       .Append("\">ニュース一覧へ</a></p>");
            return listBuilder.ToString();
        }

        public static string FileListHtml(Project project, RenderContext context, string categoryFilter)
        {
            StringBuilder listBuilder = new StringBuilder();
            listBuilder.Append("<ul class=\"file-list\">");
            foreach (FileEntry entry in project.Files)
            {
                if (!string.IsNullOrEmpty(categoryFilter) && entry.Category != categoryFilter) continue;
                string filePath = Path.Combine(project.Root, entry.File.Replace('/', '\\'));
                long fileSize = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
                string extensionText = Path.GetExtension(entry.File).TrimStart('.').ToUpperInvariant();
                listBuilder.Append("<li><a href=\"").Append(context.Rel(entry.File))
                    .Append("\" download>").Append(TextUtil.Esc(entry.DisplayName)).Append("</a> ")
                    .Append("<span class=\"file-meta\">").Append(extensionText).Append(" / ")
                    .Append(TextUtil.FormatSize(fileSize));
                if (!string.IsNullOrEmpty(entry.Date))
                    listBuilder.Append(" / ").Append(TextUtil.Esc(entry.Date));
                listBuilder.Append("</span>");
                if (!string.IsNullOrEmpty(entry.Description))
                    listBuilder.Append("<p>").Append(TextUtil.Esc(entry.Description)).Append("</p>");
                listBuilder.Append("</li>");
            }
            listBuilder.Append("</ul>");
            return listBuilder.ToString();
        }

        public static string BlocksPlainText(List<Block> blocks)
        {
            StringBuilder textBuilder = new StringBuilder();
            foreach (Block block in blocks)
            {
                if (!string.IsNullOrEmpty(block.Text)) textBuilder.Append(block.Text).Append(" ");
                foreach (string itemText in block.Items) textBuilder.Append(itemText).Append(" ");
                foreach (List<string> rowCells in block.Rows)
                    foreach (string cellText in rowCells) textBuilder.Append(cellText).Append(" ");
            }
            string plainText = Regex.Replace(textBuilder.ToString(), "[*#`\\[\\]()]", "");
            return plainText.Length > 2000 ? plainText.Substring(0, 2000) : plainText;
        }

        // ---------- news / albums / files / search / sitemap / rss ----------

        private static void GenerateNews(Project project, List<NewsItem> publishedNews,
            GenerateResult result, List<SearchEntry> searchEntries)
        {
            foreach (NewsItem news in publishedNews)
            {
                string outputPath = NewsOutputPath(news);
                RenderContext context = NewContext(project, outputPath, news.Title);
                StringBuilder contentBuilder = new StringBuilder();
                contentBuilder.Append("<p class=\"news-date\">")
                    .Append(news.DateValue().ToString("yyyy年M月d日"));
                if (!string.IsNullOrEmpty(news.Category))
                    contentBuilder.Append(" / <a href=\"")
                        .Append(context.Rel("news/category/" + TextUtil.SlugOrHash(news.Category) + ".html"))
                        .Append("\">").Append(TextUtil.Esc(news.Category)).Append("</a>");
                contentBuilder.Append("</p>");
                if (!string.IsNullOrEmpty(news.Thumbnail))
                    contentBuilder.Append("<p><img src=\"")
                        .Append(context.Rel(DisplayImagePath(news.Thumbnail)))
                        .Append("\" alt=\"\" loading=\"lazy\"></p>");
                contentBuilder.Append(!string.IsNullOrEmpty(news.RawHtml)
                    ? news.RawHtml : RenderBlocks(project, news.Blocks, context));
                if (news.Tags.Count > 0)
                {
                    contentBuilder.Append("<p class=\"news-tags\">タグ: ");
                    foreach (string tagText in news.Tags)
                        contentBuilder.Append("<a href=\"")
                            .Append(context.Rel("news/tag/" + TextUtil.SlugOrHash(tagText) + ".html"))
                            .Append("\">").Append(TextUtil.Esc(tagText)).Append("</a> ");
                    contentBuilder.Append("</p>");
                }
                string breadcrumb = "<nav class=\"breadcrumb\"><a href=\""
                    + context.Rel("index.html") + "\">トップ</a> &gt; <a href=\""
                    + context.Rel("news/index.html") + "\">ニュース</a> &gt; "
                    + TextUtil.Esc(news.Title) + "</nav>";
                WriteOutput(project, outputPath, ApplyTemplate(project, "", context,
                    news.Title, news.Summary, contentBuilder.ToString(), breadcrumb));
                result.PageCount++;
                searchEntries.Add(new SearchEntry
                {
                    Title = news.Title, Url = outputPath, Text = BlocksPlainText(news.Blocks)
                });
            }

            GenerateNewsList(project, publishedNews, "news/index", "ニュース", result);
            HashSet<string> categorySet = new HashSet<string>();
            HashSet<string> tagSet = new HashSet<string>();
            foreach (NewsItem news in publishedNews)
            {
                if (!string.IsNullOrEmpty(news.Category)) categorySet.Add(news.Category);
                foreach (string tagText in news.Tags) tagSet.Add(tagText);
            }
            foreach (string categoryName in categorySet)
            {
                List<NewsItem> filteredNews = publishedNews.FindAll(
                    delegate(NewsItem news) { return news.Category == categoryName; });
                GenerateNewsList(project, filteredNews,
                    "news/category/" + TextUtil.SlugOrHash(categoryName),
                    "ニュース: " + categoryName, result);
            }
            foreach (string tagName in tagSet)
            {
                List<NewsItem> filteredNews = publishedNews.FindAll(
                    delegate(NewsItem news) { return news.Tags.Contains(tagName); });
                GenerateNewsList(project, filteredNews,
                    "news/tag/" + TextUtil.SlugOrHash(tagName), "タグ: " + tagName, result);
            }
        }

        private static void GenerateNewsList(Project project, List<NewsItem> newsList,
            string baseSlug, string listTitle, GenerateResult result)
        {
            int perPage = Math.Max(1, project.Settings.NewsPerPage);
            int pageTotal = Math.Max(1, (int)Math.Ceiling(newsList.Count / (double)perPage));
            for (int pageNumber = 1; pageNumber <= pageTotal; pageNumber++)
            {
                string outputPath = pageNumber == 1
                    ? baseSlug + ".html"
                    : baseSlug + "-page" + pageNumber + ".html";
                if (baseSlug == "news/index" && pageNumber > 1)
                    outputPath = "news/page" + pageNumber + ".html";
                RenderContext context = NewContext(project, outputPath, listTitle);
                StringBuilder contentBuilder = new StringBuilder();
                contentBuilder.Append("<ul class=\"news-list\">");
                int startIndex = (pageNumber - 1) * perPage;
                int endIndex = Math.Min(startIndex + perPage, newsList.Count);
                for (int newsIndex = startIndex; newsIndex < endIndex; newsIndex++)
                    contentBuilder.Append(NewsItemHtml(project, newsList[newsIndex], context));
                contentBuilder.Append("</ul>");
                if (pageTotal > 1)
                {
                    contentBuilder.Append("<nav class=\"pagination\">");
                    for (int linkPage = 1; linkPage <= pageTotal; linkPage++)
                    {
                        string linkPath = linkPage == 1 ? baseSlug + ".html"
                            : (baseSlug == "news/index"
                                ? "news/page" + linkPage + ".html"
                                : baseSlug + "-page" + linkPage + ".html");
                        if (linkPage == pageNumber)
                            contentBuilder.Append("<span>").Append(linkPage).Append("</span> ");
                        else
                            contentBuilder.Append("<a href=\"").Append(context.Rel(linkPath))
                                         .Append("\">").Append(linkPage).Append("</a> ");
                    }
                    contentBuilder.Append("</nav>");
                }
                string templateName = !string.IsNullOrEmpty(project.Settings.NewsListTemplate)
                    ? project.Settings.NewsListTemplate : "";
                WriteOutput(project, outputPath, ApplyTemplate(project, templateName, context,
                    listTitle, "", contentBuilder.ToString(), ""));
                result.PageCount++;
            }
        }

        private static void GenerateAlbums(Project project, GenerateResult result,
            List<SearchEntry> searchEntries)
        {
            RenderContext indexContext = NewContext(project, "albums/index.html", "フォトアルバム");
            StringBuilder indexBuilder = new StringBuilder();
            indexBuilder.Append("<ul class=\"album-list\">");
            foreach (AlbumItem album in project.Albums)
            {
                indexBuilder.Append("<li>");
                if (album.Photos.Count > 0)
                    indexBuilder.Append("<a href=\"").Append(indexContext.Rel(AlbumOutputPath(album)))
                        .Append("\"><img src=\"")
                        .Append(indexContext.Rel(ThumbImagePath(album.Photos[0].File)))
                        .Append("\" alt=\"\" loading=\"lazy\"></a> ");
                indexBuilder.Append("<a href=\"").Append(indexContext.Rel(AlbumOutputPath(album)))
                    .Append("\">").Append(TextUtil.Esc(album.Title)).Append("</a> ")
                    .Append("<span class=\"news-date\">").Append(TextUtil.Esc(album.Date))
                    .Append(" / ").Append(album.Photos.Count).Append("枚</span></li>");
            }
            indexBuilder.Append("</ul>");
            WriteOutput(project, "albums/index.html", ApplyTemplate(project, "", indexContext,
                "フォトアルバム", "", indexBuilder.ToString(), ""));
            result.PageCount++;

            foreach (AlbumItem album in project.Albums)
            {
                string outputPath = AlbumOutputPath(album);
                RenderContext context = NewContext(project, outputPath, album.Title);
                StringBuilder contentBuilder = new StringBuilder();
                if (!string.IsNullOrEmpty(album.Description))
                    contentBuilder.Append("<p>").Append(InlineFormat.ToHtml(album.Description)).Append("</p>");
                contentBuilder.Append(AlbumGridHtml(project, album, context));
                WriteOutput(project, outputPath, ApplyTemplate(project, "", context,
                    album.Title, album.Description, contentBuilder.ToString(), ""));
                result.PageCount++;
                searchEntries.Add(new SearchEntry
                {
                    Title = album.Title, Url = outputPath, Text = album.Description ?? ""
                });
            }
        }

        private static void GenerateFilesPage(Project project, GenerateResult result,
            List<SearchEntry> searchEntries)
        {
            RenderContext context = NewContext(project, "files/index.html", "ファイル");
            string contentHtml = FileListHtml(project, context, "");
            WriteOutput(project, "files/index.html", ApplyTemplate(project, "", context,
                "ファイル", "ダウンロードできるファイルの一覧です。", contentHtml, ""));
            result.PageCount++;
        }

        private static void GenerateSearchPage(Project project, List<SearchEntry> searchEntries)
        {
            StringBuilder indexBuilder = new StringBuilder();
            indexBuilder.Append("var CORRIDOR_SEARCH_INDEX = ");
            indexBuilder.Append(JsonUtil.Serialize(searchEntries));
            indexBuilder.Append(";\n");
            FileUtil.WriteText(Path.Combine(project.OutputDir, "assets", "search-index.js"),
                indexBuilder.ToString());

            RenderContext context = NewContext(project, "search.html", "サイト内検索");
            string contentHtml =
                "<form id=\"corridor-search-form\"><input type=\"search\" id=\"corridor-search-input\" "
                + "placeholder=\"検索語\" style=\"width:70%;padding:8px\"> "
                + "<button type=\"submit\">検索</button></form>"
                + "<ul id=\"corridor-search-results\"></ul>"
                + "<script src=\"assets/search-index.js\"></script>"
                + "<script>(function(){"
                + "var form=document.getElementById('corridor-search-form');"
                + "form.addEventListener('submit',function(e){e.preventDefault();"
                + "var q=document.getElementById('corridor-search-input').value.trim().toLowerCase();"
                + "var ul=document.getElementById('corridor-search-results');ul.innerHTML='';"
                + "if(!q)return;"
                + "CORRIDOR_SEARCH_INDEX.forEach(function(entry){"
                + "if((entry.Title+' '+entry.Text).toLowerCase().indexOf(q)>=0){"
                + "var li=document.createElement('li');"
                + "var a=document.createElement('a');a.href=entry.Url;a.textContent=entry.Title;"
                + "li.appendChild(a);ul.appendChild(li);}});"
                + "if(ul.children.length===0)ul.innerHTML='<li>見つかりませんでした。</li>';"
                + "});})();</script>";
            WriteOutput(project, "search.html", ApplyTemplate(project, "", context,
                "サイト内検索", "", contentHtml, ""));
        }

        private static void GenerateSitemaps(Project project, List<NewsItem> publishedNews)
        {
            List<string> urlPaths = new List<string>();
            foreach (PageItem page in project.Pages)
                if (!page.Draft) urlPaths.Add(PageOutputPath(page.Slug));
            urlPaths.Add("news/index.html");
            foreach (NewsItem news in publishedNews) urlPaths.Add(NewsOutputPath(news));
            urlPaths.Add("albums/index.html");
            foreach (AlbumItem album in project.Albums) urlPaths.Add(AlbumOutputPath(album));
            urlPaths.Add("files/index.html");

            StringBuilder xmlBuilder = new StringBuilder();
            xmlBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            xmlBuilder.Append("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
            foreach (string urlPath in urlPaths)
            {
                string fullUrl = !string.IsNullOrEmpty(project.Settings.BaseUrl)
                    ? JoinUrl(project.Settings.BaseUrl, urlPath) : urlPath;
                xmlBuilder.Append("<url><loc>").Append(TextUtil.Esc(fullUrl)).Append("</loc></url>\n");
            }
            xmlBuilder.Append("</urlset>\n");
            WriteOutput(project, "sitemap.xml", xmlBuilder.ToString());

            RenderContext context = NewContext(project, "sitemap.html", "サイトマップ");
            StringBuilder htmlBuilder = new StringBuilder();
            htmlBuilder.Append("<ul>");
            foreach (PageItem page in project.Pages)
            {
                if (page.Draft) continue;
                htmlBuilder.Append("<li><a href=\"")
                    .Append(context.Rel(PageOutputPath(page.Slug))).Append("\">")
                    .Append(TextUtil.Esc(page.Title)).Append("</a></li>");
            }
            htmlBuilder.Append("<li><a href=\"news/index.html\">ニュース</a></li>");
            htmlBuilder.Append("<li><a href=\"albums/index.html\">フォトアルバム</a></li>");
            htmlBuilder.Append("<li><a href=\"files/index.html\">ファイル</a></li>");
            htmlBuilder.Append("</ul>");
            WriteOutput(project, "sitemap.html", ApplyTemplate(project, "", context,
                "サイトマップ", "", htmlBuilder.ToString(), ""));
        }

        private static void GenerateRss(Project project, List<NewsItem> publishedNews)
        {
            StringBuilder rssBuilder = new StringBuilder();
            rssBuilder.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            rssBuilder.Append("<rss version=\"2.0\"><channel>\n");
            rssBuilder.Append("<title>").Append(TextUtil.Esc(project.Settings.SiteTitle))
                      .Append(" ニュース</title>\n");
            rssBuilder.Append("<link>").Append(TextUtil.Esc(
                !string.IsNullOrEmpty(project.Settings.BaseUrl)
                    ? JoinUrl(project.Settings.BaseUrl, "news/index.html") : "news/index.html"))
                .Append("</link>\n");
            rssBuilder.Append("<description>").Append(TextUtil.Esc(project.Settings.SiteTitle))
                      .Append("のニュース</description>\n");
            rssBuilder.Append("<language>ja</language>\n");
            int rssShown = 0;
            foreach (NewsItem news in publishedNews)
            {
                if (rssShown >= Math.Max(1, project.Settings.RssCount)) break;
                string newsUrl = !string.IsNullOrEmpty(project.Settings.BaseUrl)
                    ? JoinUrl(project.Settings.BaseUrl, NewsOutputPath(news)) : NewsOutputPath(news);
                rssBuilder.Append("<item><title>").Append(TextUtil.Esc(news.Title)).Append("</title>");
                rssBuilder.Append("<link>").Append(TextUtil.Esc(newsUrl)).Append("</link>");
                rssBuilder.Append("<guid>").Append(TextUtil.Esc(newsUrl)).Append("</guid>");
                rssBuilder.Append("<pubDate>")
                    .Append(news.DateValue().ToString("ddd, dd MMM yyyy 00:00:00 +0900",
                        System.Globalization.CultureInfo.InvariantCulture))
                    .Append("</pubDate>");
                rssBuilder.Append("<description>").Append(TextUtil.Esc(news.Summary ?? ""))
                          .Append("</description>");
                if (!string.IsNullOrEmpty(news.Category))
                    rssBuilder.Append("<category>").Append(TextUtil.Esc(news.Category)).Append("</category>");
                rssBuilder.Append("</item>\n");
                rssShown++;
            }
            rssBuilder.Append("</channel></rss>\n");
            WriteOutput(project, "rss.xml", rssBuilder.ToString());
        }

        private static void Generate404(Project project)
        {
            RenderContext context = NewContext(project, "404.html", "ページが見つかりません");
            string contentHtml = "<p>お探しのページは見つかりませんでした。</p>"
                + "<p><a href=\"index.html\">トップページへ戻る</a></p>";
            WriteOutput(project, "404.html", ApplyTemplate(project, "", context,
                "ページが見つかりません", "", contentHtml, ""));
        }

        // ---------- pre-publish checks ----------

        public static List<string> RunChecks(Project project)
        {
            List<string> problemList = new List<string>();
            HashSet<string> slugSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PageItem page in project.Pages)
            {
                string outputPath = PageOutputPath(page.Slug);
                if (!slugSet.Add(outputPath))
                    problemList.Add("URL重複: " + outputPath + " (「" + page.Title + "」)");
                if (string.IsNullOrWhiteSpace(page.Title))
                    problemList.Add("タイトル未入力: ページ " + page.Slug);
                if (!page.Draft && string.IsNullOrWhiteSpace(page.Description))
                    problemList.Add("説明文未入力: 「" + page.Title + "」");
                if (page.Draft)
                    problemList.Add("下書きのまま: 「" + page.Title + "」");
                CheckBlocks(project, page.Blocks, "「" + page.Title + "」", problemList);
            }
            foreach (NewsItem news in project.News)
            {
                if (string.IsNullOrWhiteSpace(news.Title))
                    problemList.Add("タイトル未入力: ニュース " + news.Slug);
                if (news.Draft)
                    problemList.Add("下書きのまま: ニュース「" + news.Title + "」");
                if (news.DateValue() > DateTime.Today)
                    problemList.Add("未来の日付: ニュース「" + news.Title + "」(" + news.Date + ")");
                CheckBlocks(project, news.Blocks, "ニュース「" + news.Title + "」", problemList);
            }
            foreach (AlbumItem album in project.Albums)
                foreach (PhotoItem photo in album.Photos)
                    if (string.IsNullOrWhiteSpace(photo.Alt))
                        problemList.Add("alt未入力: アルバム「" + album.Title + "」の " + photo.File);
            foreach (FileEntry entry in project.Files)
            {
                string filePath = Path.Combine(project.Root, entry.File.Replace('/', '\\'));
                if (!File.Exists(filePath))
                    problemList.Add("ファイルが見つかりません: " + entry.DisplayName + " (" + entry.File + ")");
            }
            // Broken internal links / missing assets in generated output.
            if (Directory.Exists(project.OutputDir))
            {
                foreach (string htmlFile in Directory.GetFiles(project.OutputDir, "*.html",
                             SearchOption.AllDirectories))
                {
                    string htmlText = FileUtil.ReadTextSmart(htmlFile);
                    string htmlDir = Path.GetDirectoryName(htmlFile);
                    long pageWeight = new FileInfo(htmlFile).Length;
                    foreach (Match linkMatch in Regex.Matches(htmlText,
                                 "(?:href|src)=\"([^\"]+)\""))
                    {
                        string linkUrl = linkMatch.Groups[1].Value;
                        if (IsExternal(linkUrl) || linkUrl.StartsWith("#")
                            || linkUrl.StartsWith("mailto:") || linkUrl.StartsWith("tel:"))
                            continue;
                        string linkPathOnly = linkUrl.Split('#')[0].Split('?')[0];
                        if (linkPathOnly.Length == 0) continue;
                        string targetPath = Path.GetFullPath(Path.Combine(htmlDir,
                            Uri.UnescapeDataString(linkPathOnly).Replace('/', '\\')));
                        if (!File.Exists(targetPath) && !Directory.Exists(targetPath))
                            problemList.Add("リンク切れ: "
                                + FileUtil.ToSlash(htmlFile.Substring(project.OutputDir.Length).TrimStart('\\'))
                                + " -> " + linkUrl);
                        else if (File.Exists(targetPath))
                            pageWeight += new FileInfo(targetPath).Length;
                    }
                    if (pageWeight > 5 * 1024 * 1024)
                        problemList.Add("ページ容量が大きい: "
                            + FileUtil.ToSlash(htmlFile.Substring(project.OutputDir.Length).TrimStart('\\'))
                            + " (" + TextUtil.FormatSize(pageWeight) + ")");
                }
            }
            return problemList;
        }

        private static void CheckBlocks(Project project, List<Block> blocks,
            string ownerLabel, List<string> problemList)
        {
            foreach (Block block in blocks)
            {
                if (block.Type == "image")
                {
                    if (string.IsNullOrWhiteSpace(block.Alt))
                        problemList.Add("alt未入力: " + ownerLabel + "の画像 " + block.Src);
                    if (!IsExternal(block.Src))
                    {
                        string imagePath = Path.Combine(project.Root, block.Src.Replace('/', '\\'));
                        if (!File.Exists(imagePath))
                            problemList.Add("画像が見つかりません: " + ownerLabel + " " + block.Src);
                        else if (new FileInfo(imagePath).Length > 2 * 1024 * 1024)
                            problemList.Add("大きすぎる画像: " + ownerLabel + " " + block.Src
                                + " (" + TextUtil.FormatSize(new FileInfo(imagePath).Length)
                                + ")。生成時に縮小されますが、元画像の縮小も検討してください。");
                    }
                }
                if (!string.IsNullOrEmpty(block.Text)
                    && (block.Text.Contains("ここに") && block.Text.Contains("を入れる")
                        || block.Text.Contains("Lorem ipsum") || block.Text.Contains("仮置き")))
                    problemList.Add("仮置き文の可能性: " + ownerLabel + "「"
                        + (block.Text.Length > 30 ? block.Text.Substring(0, 30) + "…" : block.Text) + "」");
            }
        }
    }
}
