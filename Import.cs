// Import from a folder tree or a URL, with per-file classification,
// plus common-parts template extraction and external-link checking.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace CorridorCms
{
    public class ImportCandidate
    {
        public string Source { get; set; }      // file path or URL
        public string RelativePath { get; set; }
        public string Kind { get; set; }        // page/news/album/template/asset/skip
        public string ConvertMode { get; set; } // blocks/raw
        public string Title { get; set; }
        public string Date { get; set; }
        public string Category { get; set; }
        public bool Checked { get; set; }
        public string Note { get; set; }
        public string HtmlText { get; set; }    // filled for URL import
        public ImportCandidate()
        {
            Source = ""; RelativePath = ""; Kind = "page"; ConvertMode = "blocks";
            Title = ""; Date = ""; Category = ""; Checked = true; Note = ""; HtmlText = null;
        }
    }

    internal static class Importer
    {
        private static readonly HashSet<string> SkipDirs = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase)
            { ".git", ".svn", "node_modules", "output", ".history", "__MACOSX" };
        private static readonly HashSet<string> AssetExtensions = new HashSet<string>
        {
            ".css", ".js", ".png", ".jpg", ".jpeg", ".gif", ".svg", ".webp", ".ico",
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".zip", ".txt",
            ".mp4", ".mp3", ".woff", ".woff2", ".ttf", ".otf", ".eot", ".xml", ".json"
        };

        public static List<ImportCandidate> ScanFolder(string rootDir)
        {
            List<ImportCandidate> candidateList = new List<ImportCandidate>();
            foreach (string filePath in FileUtil.AllFiles(rootDir))
            {
                string relativePath = FileUtil.ToSlash(
                    filePath.Substring(rootDir.Length).TrimStart('\\', '/'));
                string topSegment = relativePath.Split('/')[0];
                ImportCandidate candidate = new ImportCandidate
                {
                    Source = filePath,
                    RelativePath = relativePath
                };
                if (SkipDirs.Contains(topSegment)
                    || relativePath.Contains("/.git/") || relativePath.EndsWith(".tmp"))
                {
                    candidate.Kind = "skip"; candidate.Checked = false;
                    candidate.Note = "除外候補";
                    candidateList.Add(candidate);
                    continue;
                }
                Classify(candidate, delegate { return FileUtil.ReadTextSmart(filePath); });
                candidateList.Add(candidate);
            }
            candidateList.Sort(delegate(ImportCandidate candA, ImportCandidate candB)
            {
                return string.Compare(candA.RelativePath, candB.RelativePath, StringComparison.Ordinal);
            });
            return candidateList;
        }

        public static void Classify(ImportCandidate candidate, Func<string> htmlLoader)
        {
            string extensionText = Path.GetExtension(candidate.RelativePath).ToLowerInvariant();
            string lowerPath = candidate.RelativePath.ToLowerInvariant();
            if (extensionText == ".html" || extensionText == ".htm")
            {
                string htmlText = "";
                try { htmlText = htmlLoader() ?? ""; } catch { }
                HtmlNode rootNode = HtmlParser.Parse(htmlText);
                HtmlNode titleNode = rootNode.FirstDescendant("title");
                candidate.Title = titleNode != null ? titleNode.InnerText().Trim() : "";
                int imageCount = 0;
                foreach (HtmlNode imgNode in rootNode.Descendants("img")) imageCount++;
                Match dateMatch = Regex.Match(lowerPath, "(20\\d\\d)[-_/]?(\\d{2})[-_/]?(\\d{2})");
                if (dateMatch.Success)
                    candidate.Date = dateMatch.Groups[1].Value + "-"
                        + dateMatch.Groups[2].Value + "-" + dateMatch.Groups[3].Value;
                if (lowerPath.Contains("template") || lowerPath.Contains("header")
                    || lowerPath.Contains("footer") || lowerPath.Contains("layout"))
                {
                    candidate.Kind = "template"; candidate.Note = "テンプレート候補";
                }
                else if (lowerPath.Contains("news") || lowerPath.Contains("blog")
                         || lowerPath.Contains("article") || dateMatch.Success)
                {
                    candidate.Kind = "news"; candidate.Note = "ニュース候補";
                    if (candidate.Date.Length == 0)
                        candidate.Date = ExtractDateFromHtml(htmlText);
                }
                else if (imageCount >= 6)
                {
                    candidate.Kind = "album"; candidate.Note = "画像が多いためアルバム候補";
                }
                else candidate.Kind = "page";
                if (htmlText.Contains("<script"))
                {
                    candidate.ConvertMode = "raw";
                    candidate.Note = (candidate.Note + " scriptを含むため元HTML保持を推奨").Trim();
                }
            }
            else if (AssetExtensions.Contains(extensionText))
            {
                candidate.Kind = "asset";
                // A folder of images only is offered as an album in the UI by
                // grouping; individual files stay assets here.
            }
            else
            {
                candidate.Kind = "skip"; candidate.Checked = false;
                candidate.Note = "未対応の形式";
            }
        }

        private static string ExtractDateFromHtml(string htmlText)
        {
            Match dateMatch = Regex.Match(htmlText ?? "",
                "(20\\d\\d)[-/年](\\d{1,2})[-/月](\\d{1,2})");
            if (!dateMatch.Success) return DateTime.Today.ToString("yyyy-MM-dd");
            return string.Format("{0}-{1:00}-{2:00}", dateMatch.Groups[1].Value,
                int.Parse(dateMatch.Groups[2].Value), int.Parse(dateMatch.Groups[3].Value));
        }

        // Apply checked candidates into the project. sourceRoot is used to
        // resolve relative asset references for folder import (null for URL).
        public static List<string> ApplyImport(Project project,
            List<ImportCandidate> candidateList, string sourceRoot)
        {
            List<string> reportLines = new List<string>();
            foreach (ImportCandidate candidate in candidateList)
            {
                if (!candidate.Checked || candidate.Kind == "skip") continue;
                try
                {
                    ApplyOne(project, candidate, sourceRoot, reportLines);
                }
                catch (Exception importEx)
                {
                    reportLines.Add("失敗: " + candidate.RelativePath + " (" + importEx.Message + ")");
                    Logger.Write("Import failed " + candidate.RelativePath + ": " + importEx);
                }
            }
            ProjectStore.Save(project);
            return reportLines;
        }

        private static string LoadCandidateHtml(ImportCandidate candidate)
        {
            if (candidate.HtmlText != null) return candidate.HtmlText;
            return FileUtil.ReadTextSmart(candidate.Source);
        }

        private static Func<string, string> ImageMapperFor(Project project,
            ImportCandidate candidate, string sourceRoot)
        {
            return delegate(string imageSrc)
            {
                if (string.IsNullOrEmpty(imageSrc) || Generator.IsExternal(imageSrc))
                    return imageSrc;
                if (sourceRoot == null) return imageSrc;
                string candidateDir = Path.GetDirectoryName(
                    Path.Combine(sourceRoot, candidate.RelativePath.Replace('/', '\\')));
                string resolvedPath = Path.GetFullPath(Path.Combine(candidateDir,
                    Uri.UnescapeDataString(imageSrc.Split('#')[0].Split('?')[0]).Replace('/', '\\')));
                if (File.Exists(resolvedPath) && ImageUtil.IsRasterImage(resolvedPath))
                    return ImageUtil.ImportImage(project, resolvedPath);
                return imageSrc;
            };
        }

        private static void ApplyOne(Project project, ImportCandidate candidate,
            string sourceRoot, List<string> reportLines)
        {
            switch (candidate.Kind)
            {
                case "asset":
                    {
                        if (candidate.HtmlText != null)
                        {
                            reportLines.Add("素材はURL取り込みでは未取得: " + candidate.RelativePath);
                            break;
                        }
                        string destRelative = MapAssetPath(candidate.RelativePath);
                        string destPath = FileUtil.UniquePath(
                            Path.Combine(project.Root, destRelative.Replace('/', '\\')));
                        FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                        File.Copy(candidate.Source, destPath, false);
                        string finalRelative = FileUtil.ToSlash(
                            destPath.Substring(project.Root.Length).TrimStart('\\', '/'));
                        if (finalRelative.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
                            && !project.Settings.CssFiles.Contains(finalRelative))
                            project.Settings.CssFiles.Add(finalRelative);
                        string extText = Path.GetExtension(finalRelative).ToLowerInvariant();
                        if (extText == ".pdf" || extText == ".doc" || extText == ".docx"
                            || extText == ".xls" || extText == ".xlsx")
                        {
                            project.Files.Add(new FileEntry
                            {
                                File = finalRelative,
                                DisplayName = Path.GetFileName(candidate.RelativePath)
                            });
                        }
                        reportLines.Add("素材: " + candidate.RelativePath + " -> " + finalRelative);
                        break;
                    }
                case "template":
                    {
                        string templateHtml = LoadCandidateHtml(candidate);
                        string templateName = TextUtil.Slugify(
                            Path.GetFileNameWithoutExtension(candidate.RelativePath));
                        if (templateName.Length == 0) templateName = "imported";
                        string templatePath = FileUtil.UniquePath(Path.Combine(
                            project.TemplatesDir, templateName + ".html"));
                        FileUtil.WriteText(templatePath, templateHtml);
                        reportLines.Add("テンプレート: " + Path.GetFileName(templatePath));
                        break;
                    }
                case "page":
                    {
                        string pageHtml = LoadCandidateHtml(candidate);
                        string slugText = SlugFromRelative(candidate.RelativePath);
                        PageItem page = new PageItem
                        {
                            Slug = slugText,
                            Title = candidate.Title.Length > 0 ? candidate.Title
                                : Path.GetFileNameWithoutExtension(candidate.RelativePath),
                            InMenu = slugText.IndexOf('/') < 0
                        };
                        if (candidate.ConvertMode == "raw") page.RawHtml = ExtractBodyHtml(pageHtml);
                        else page.Blocks = BlockConvert.HtmlToBlocks(pageHtml,
                            ImageMapperFor(project, candidate, sourceRoot));
                        project.Pages.Add(page);
                        reportLines.Add("ページ: " + candidate.RelativePath + " -> " + slugText);
                        break;
                    }
                case "news":
                    {
                        string newsHtml = LoadCandidateHtml(candidate);
                        NewsItem news = new NewsItem
                        {
                            Slug = SlugFromRelative(candidate.RelativePath).Replace('/', '-'),
                            Title = candidate.Title.Length > 0 ? candidate.Title
                                : Path.GetFileNameWithoutExtension(candidate.RelativePath),
                            Date = candidate.Date.Length > 0 ? candidate.Date
                                : DateTime.Today.ToString("yyyy-MM-dd"),
                            Category = candidate.Category
                        };
                        if (news.Slug.Length == 0)
                            news.Slug = "news-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                        if (candidate.ConvertMode == "raw") news.RawHtml = ExtractBodyHtml(newsHtml);
                        else news.Blocks = BlockConvert.HtmlToBlocks(newsHtml,
                            ImageMapperFor(project, candidate, sourceRoot));
                        if (news.Blocks.Count > 0 && news.Blocks[0].Type == "paragraph")
                            news.Summary = Truncate(news.Blocks[0].Text, 120);
                        project.News.Add(news);
                        reportLines.Add("ニュース: " + candidate.RelativePath + " -> " + news.Slug);
                        break;
                    }
                case "album":
                    {
                        string albumHtml = LoadCandidateHtml(candidate);
                        HtmlNode rootNode = HtmlParser.Parse(albumHtml);
                        AlbumItem album = new AlbumItem
                        {
                            Slug = SlugFromRelative(candidate.RelativePath).Replace('/', '-'),
                            Title = candidate.Title.Length > 0 ? candidate.Title
                                : Path.GetFileNameWithoutExtension(candidate.RelativePath),
                            Date = candidate.Date.Length > 0 ? candidate.Date
                                : DateTime.Today.ToString("yyyy-MM-dd")
                        };
                        Func<string, string> mapper = ImageMapperFor(project, candidate, sourceRoot);
                        foreach (HtmlNode imgNode in rootNode.Descendants("img"))
                        {
                            string mappedSrc = mapper(imgNode.Attr("src"));
                            if (string.IsNullOrEmpty(mappedSrc)) continue;
                            album.Photos.Add(new PhotoItem
                            {
                                File = mappedSrc,
                                Alt = imgNode.Attr("alt"),
                                Caption = imgNode.Attr("title")
                            });
                        }
                        project.Albums.Add(album);
                        reportLines.Add("アルバム: " + candidate.RelativePath
                            + " (" + album.Photos.Count + "枚)");
                        break;
                    }
            }
        }

        private static string Truncate(string textValue, int maxLength)
        {
            if (string.IsNullOrEmpty(textValue)) return "";
            string flatText = textValue.Replace("\n", " ");
            return flatText.Length <= maxLength ? flatText : flatText.Substring(0, maxLength) + "…";
        }

        public static string SlugFromRelative(string relativePath)
        {
            string withoutExt = relativePath;
            int dotIndex = withoutExt.LastIndexOf('.');
            if (dotIndex > 0) withoutExt = withoutExt.Substring(0, dotIndex);
            if (withoutExt.EndsWith("/index", StringComparison.OrdinalIgnoreCase))
                withoutExt = withoutExt.Substring(0, withoutExt.Length - "/index".Length);
            List<string> slugParts = new List<string>();
            foreach (string partText in withoutExt.Split('/'))
            {
                string slugPart = TextUtil.Slugify(partText);
                slugParts.Add(slugPart.Length > 0 ? slugPart : "page");
            }
            string slugText = string.Join("/", slugParts.ToArray());
            return slugText.Length == 0 ? "index" : slugText;
        }

        private static string MapAssetPath(string relativePath)
        {
            string lowerPath = relativePath.ToLowerInvariant();
            string fileName = Path.GetFileName(relativePath);
            if (lowerPath.EndsWith(".css")) return "assets/css/" + TextUtil.SafeFileName(fileName);
            if (lowerPath.EndsWith(".js")) return "assets/js/" + TextUtil.SafeFileName(fileName);
            if (ImageUtil.IsRasterImage(relativePath) || lowerPath.EndsWith(".svg")
                || lowerPath.EndsWith(".webp") || lowerPath.EndsWith(".ico"))
                return "assets/images/" + TextUtil.SafeFileName(fileName);
            return "assets/files/" + TextUtil.SafeFileName(fileName);
        }

        public static string ExtractBodyHtml(string htmlText)
        {
            HtmlNode rootNode = HtmlParser.Parse(htmlText);
            HtmlNode bodyNode = rootNode.FirstDescendant("body");
            if (bodyNode == null) return htmlText;
            StringBuilder bodyBuilder = new StringBuilder();
            foreach (HtmlNode childNode in bodyNode.Children)
                bodyBuilder.Append(childNode.OuterHtml());
            return bodyBuilder.ToString();
        }

        // ---------- common-parts template extraction ----------

        public class CommonTemplateResult
        {
            public string TemplateHtml { get; set; }
            public List<string> CommonParts { get; set; }
            public Dictionary<string, string> ContentBySource { get; set; }
            public CommonTemplateResult()
            {
                TemplateHtml = "";
                CommonParts = new List<string>();
                ContentBySource = new Dictionary<string, string>();
            }
        }

        // Compare pages; header/nav/footer/aside subtrees that are identical
        // across at least half the pages become the template frame, and the
        // remaining body becomes {{content}}. With a single page, the caller
        // picks the boundary tags manually (includeTags).
        public static CommonTemplateResult ExtractCommonTemplate(
            Dictionary<string, string> htmlBySource, HashSet<string> includeTags)
        {
            CommonTemplateResult result = new CommonTemplateResult();
            List<string> sourceKeys = new List<string>(htmlBySource.Keys);
            if (sourceKeys.Count == 0) return result;
            Dictionary<string, HtmlNode> rootBySource = new Dictionary<string, HtmlNode>();
            foreach (string sourceKey in sourceKeys)
                rootBySource[sourceKey] = HtmlParser.Parse(htmlBySource[sourceKey]);

            string[] frameTags = { "header", "nav", "footer", "aside" };
            Dictionary<string, string> commonFrame = new Dictionary<string, string>();
            foreach (string frameTag in frameTags)
            {
                if (includeTags != null && !includeTags.Contains(frameTag)) continue;
                Dictionary<string, int> variantCounts = new Dictionary<string, int>();
                foreach (string sourceKey in sourceKeys)
                {
                    HtmlNode frameNode = rootBySource[sourceKey].FirstDescendant(frameTag);
                    if (frameNode == null) continue;
                    string variantHtml = frameNode.OuterHtml();
                    int variantCount;
                    variantCounts.TryGetValue(variantHtml, out variantCount);
                    variantCounts[variantHtml] = variantCount + 1;
                }
                string bestVariant = null;
                int bestCount = 0;
                foreach (KeyValuePair<string, int> variantPair in variantCounts)
                    if (variantPair.Value > bestCount)
                    {
                        bestCount = variantPair.Value;
                        bestVariant = variantPair.Key;
                    }
                int thresholdCount = sourceKeys.Count == 1 ? 1
                    : Math.Max(2, (sourceKeys.Count + 1) / 2);
                if (bestVariant != null && bestCount >= thresholdCount)
                {
                    commonFrame[frameTag] = bestVariant;
                    result.CommonParts.Add(frameTag + " (" + bestCount + "/" + sourceKeys.Count + "ページで共通)");
                }
            }

            // Head assets (css links) from the first page.
            HtmlNode firstRoot = rootBySource[sourceKeys[0]];
            StringBuilder headBuilder = new StringBuilder();
            foreach (HtmlNode linkNode in firstRoot.Descendants("link"))
                if (linkNode.Attr("rel").Contains("stylesheet"))
                    headBuilder.Append(linkNode.OuterHtml()).Append("\n");

            StringBuilder templateBuilder = new StringBuilder();
            templateBuilder.Append("<!DOCTYPE html>\n<html lang=\"ja\">\n<head>\n")
                .Append("<meta charset=\"utf-8\">\n")
                .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
                .Append("<title>{{title}} | {{site_title}}</title>\n")
                .Append("<meta name=\"description\" content=\"{{description}}\">\n")
                .Append("{{ogp}}\n{{favicon}}\n").Append(headBuilder).Append("{{css}}\n</head>\n<body>\n");
            if (commonFrame.ContainsKey("header")) templateBuilder.Append(commonFrame["header"]).Append("\n");
            if (commonFrame.ContainsKey("nav")) templateBuilder.Append(commonFrame["nav"]).Append("\n");
            templateBuilder.Append("{{breadcrumb}}\n<main class=\"content\">\n<h1>{{title}}</h1>\n{{content}}\n</main>\n");
            if (commonFrame.ContainsKey("aside")) templateBuilder.Append(commonFrame["aside"]).Append("\n");
            if (commonFrame.ContainsKey("footer")) templateBuilder.Append(commonFrame["footer"]).Append("\n");
            templateBuilder.Append("{{analytics}}\n</body>\n</html>\n");
            result.TemplateHtml = templateBuilder.ToString();

            foreach (string sourceKey in sourceKeys)
            {
                HtmlNode bodyNode = rootBySource[sourceKey].FirstDescendant("body")
                                    ?? rootBySource[sourceKey];
                HtmlNode mainNode = bodyNode.FirstDescendant("main")
                                    ?? bodyNode.FirstDescendant("article");
                StringBuilder contentBuilder = new StringBuilder();
                IEnumerable<HtmlNode> contentNodes = mainNode != null
                    ? (IEnumerable<HtmlNode>)mainNode.Children : bodyNode.Children;
                foreach (HtmlNode contentNode in contentNodes)
                {
                    if (commonFrame.ContainsKey(contentNode.Tag)) continue;
                    contentBuilder.Append(contentNode.OuterHtml());
                }
                result.ContentBySource[sourceKey] = contentBuilder.ToString();
            }
            return result;
        }

        // ---------- URL import ----------

        public class UrlCandidateSet
        {
            public List<ImportCandidate> Internal { get; set; }
            public List<string> ExternalLinks { get; set; }
            public List<string> Notices { get; set; }
            public UrlCandidateSet()
            {
                Internal = new List<ImportCandidate>();
                ExternalLinks = new List<string>();
                Notices = new List<string>();
            }
        }

        public static string FetchUrl(string urlText, string userAgent)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(urlText);
            request.UserAgent = userAgent;
            request.Timeout = 30000;
            request.AllowAutoRedirect = true;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream responseStream = response.GetResponseStream())
            using (MemoryStream memoryStream = new MemoryStream())
            {
                responseStream.CopyTo(memoryStream);
                return FileUtil.DecodeSmart(memoryStream.ToArray());
            }
        }

        public static HashSet<string> RobotsDisallowed(string baseUrlText, string userAgent)
        {
            HashSet<string> disallowedSet = new HashSet<string>();
            try
            {
                Uri baseUri = new Uri(baseUrlText);
                string robotsUrl = baseUri.Scheme + "://" + baseUri.Host + "/robots.txt";
                string robotsText = FetchUrl(robotsUrl, userAgent);
                bool appliesToUs = false;
                foreach (string robotsLine in robotsText.Split('\n'))
                {
                    string trimmedLine = robotsLine.Trim();
                    if (trimmedLine.StartsWith("User-agent:", StringComparison.OrdinalIgnoreCase))
                    {
                        string agentValue = trimmedLine.Substring("User-agent:".Length).Trim();
                        appliesToUs = agentValue == "*"
                            || userAgent.IndexOf(agentValue, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    else if (appliesToUs
                             && trimmedLine.StartsWith("Disallow:", StringComparison.OrdinalIgnoreCase))
                    {
                        string disallowPath = trimmedLine.Substring("Disallow:".Length).Trim();
                        if (disallowPath.Length > 0) disallowedSet.Add(disallowPath);
                    }
                }
            }
            catch { }
            return disallowedSet;
        }

        public static bool IsDisallowed(string urlText, HashSet<string> disallowedSet)
        {
            try
            {
                string urlPath = new Uri(urlText).AbsolutePath;
                foreach (string disallowPath in disallowedSet)
                    if (urlPath.StartsWith(disallowPath)) return true;
            }
            catch { }
            return false;
        }

        // Discover candidates from the start page (and sitemap.xml when
        // present). Only the start page and sitemap are fetched here;
        // selected pages are fetched later, throttled.
        public static UrlCandidateSet DiscoverUrlCandidates(string startUrl, string userAgent,
            Action<string> progressCallback)
        {
            UrlCandidateSet candidateSet = new UrlCandidateSet();
            Uri startUri = new Uri(startUrl);
            HashSet<string> disallowedSet = RobotsDisallowed(startUrl, userAgent);
            if (disallowedSet.Count > 0)
                candidateSet.Notices.Add("robots.txt の禁止パスを " + disallowedSet.Count + " 件尊重します。");

            HashSet<string> seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> seedUrls = new List<string> { startUrl };
            try
            {
                string sitemapUrl = startUri.Scheme + "://" + startUri.Host + "/sitemap.xml";
                string sitemapText = FetchUrl(sitemapUrl, userAgent);
                foreach (Match locMatch in Regex.Matches(sitemapText, "<loc>([^<]+)</loc>"))
                    seedUrls.Add(locMatch.Groups[1].Value.Trim());
                candidateSet.Notices.Add("sitemap.xml から候補を読みました。");
            }
            catch { }

            string startHtml = FetchUrl(startUrl, userAgent);
            HtmlNode startRoot = HtmlParser.Parse(startHtml);
            foreach (HtmlNode anchorNode in startRoot.Descendants("a"))
            {
                string hrefText = anchorNode.Attr("href");
                if (string.IsNullOrEmpty(hrefText) || hrefText.StartsWith("#")
                    || hrefText.StartsWith("mailto:") || hrefText.StartsWith("tel:")
                    || hrefText.StartsWith("javascript:"))
                    continue;
                string absoluteUrl;
                try { absoluteUrl = new Uri(startUri, hrefText).ToString(); }
                catch { continue; }
                Uri absoluteUri = new Uri(absoluteUrl);
                if (!string.Equals(absoluteUri.Host, startUri.Host, StringComparison.OrdinalIgnoreCase))
                {
                    if (!candidateSet.ExternalLinks.Contains(absoluteUrl))
                        candidateSet.ExternalLinks.Add(absoluteUrl);
                    continue;
                }
                seedUrls.Add(absoluteUrl.Split('#')[0]);
            }

            foreach (string seedUrl in seedUrls)
            {
                string normalizedUrl = seedUrl.Split('#')[0];
                if (!seenUrls.Add(normalizedUrl)) continue;
                Uri seedUri;
                try { seedUri = new Uri(normalizedUrl); } catch { continue; }
                if (!string.Equals(seedUri.Host, startUri.Host, StringComparison.OrdinalIgnoreCase))
                {
                    if (!candidateSet.ExternalLinks.Contains(normalizedUrl))
                        candidateSet.ExternalLinks.Add(normalizedUrl);
                    continue;
                }
                if (IsDisallowed(normalizedUrl, disallowedSet))
                {
                    candidateSet.Notices.Add("robots.txt により除外: " + normalizedUrl);
                    continue;
                }
                string relativePath = seedUri.AbsolutePath.TrimStart('/');
                if (relativePath.Length == 0) relativePath = "index.html";
                if (relativePath.EndsWith("/")) relativePath += "index.html";
                ImportCandidate candidate = new ImportCandidate
                {
                    Source = normalizedUrl,
                    RelativePath = Uri.UnescapeDataString(relativePath)
                };
                if (normalizedUrl == startUrl)
                {
                    candidate.HtmlText = startHtml;
                    Classify(candidate, delegate { return startHtml; });
                }
                else
                {
                    // Classify by path only until fetched.
                    Classify(candidate, delegate { return ""; });
                }
                candidateSet.Internal.Add(candidate);
            }
            if (progressCallback != null)
                progressCallback("候補 " + candidateSet.Internal.Count + " 件、他サイトリンク "
                    + candidateSet.ExternalLinks.Count + " 件");
            return candidateSet;
        }

        // Fetch selected URL candidates one at a time with a delay between
        // requests (default 3 seconds). renderedFetcher, when supplied,
        // renders the page (WebView2) and returns the resulting HTML.
        public static void FetchUrlCandidates(List<ImportCandidate> candidateList,
            int delaySeconds, string userAgent, Func<string, string> renderedFetcher,
            Action<string> progressCallback, Func<bool> cancelRequested)
        {
            bool firstFetch = true;
            foreach (ImportCandidate candidate in candidateList)
            {
                if (!candidate.Checked || candidate.Kind == "skip") continue;
                if (candidate.HtmlText != null) continue;
                if (cancelRequested != null && cancelRequested()) break;
                if (!firstFetch && delaySeconds > 0)
                    Thread.Sleep(delaySeconds * 1000);
                firstFetch = false;
                if (progressCallback != null) progressCallback("取得中: " + candidate.Source);
                try
                {
                    candidate.HtmlText = renderedFetcher != null
                        ? renderedFetcher(candidate.Source)
                        : FetchUrl(candidate.Source, userAgent);
                    Classify(candidate, delegate { return candidate.HtmlText; });
                }
                catch (WebException webEx)
                {
                    HttpWebResponse errorResponse = webEx.Response as HttpWebResponse;
                    if (errorResponse != null && (int)errorResponse.StatusCode == 429)
                    {
                        if (progressCallback != null)
                            progressCallback("サーバ混雑 (429) のため取得を中断しました。");
                        break;
                    }
                    candidate.Note = "取得失敗: " + webEx.Message;
                    candidate.Checked = false;
                }
                catch (Exception fetchEx)
                {
                    candidate.Note = "取得失敗: " + fetchEx.Message;
                    candidate.Checked = false;
                }
            }
        }

        // Throttled external-link check over generated output.
        public static List<string> CheckExternalLinks(Project project, int delaySeconds,
            Action<string> progressCallback)
        {
            HashSet<string> externalUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(project.OutputDir))
            {
                foreach (string htmlFile in Directory.GetFiles(project.OutputDir, "*.html",
                             SearchOption.AllDirectories))
                {
                    string htmlText = FileUtil.ReadTextSmart(htmlFile);
                    foreach (Match linkMatch in Regex.Matches(htmlText, "href=\"(https?://[^\"]+)\""))
                        externalUrls.Add(linkMatch.Groups[1].Value);
                }
            }
            List<string> reportLines = new List<string>();
            bool firstCheck = true;
            foreach (string externalUrl in externalUrls)
            {
                if (!firstCheck && delaySeconds > 0) Thread.Sleep(delaySeconds * 1000);
                firstCheck = false;
                if (progressCallback != null) progressCallback("確認中: " + externalUrl);
                try
                {
                    HttpWebRequest request = (HttpWebRequest)WebRequest.Create(externalUrl);
                    request.Method = "HEAD";
                    request.Timeout = 15000;
                    request.UserAgent = "CorridorCMS/0.1 link-check";
                    using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                        reportLines.Add((int)response.StatusCode + " " + externalUrl);
                }
                catch (WebException webEx)
                {
                    HttpWebResponse errorResponse = webEx.Response as HttpWebResponse;
                    reportLines.Add((errorResponse != null
                        ? ((int)errorResponse.StatusCode).ToString() : "エラー")
                        + " " + externalUrl);
                }
                catch (Exception checkEx)
                {
                    reportLines.Add("エラー " + externalUrl + " (" + checkEx.Message + ")");
                }
            }
            return reportLines;
        }
    }
}
