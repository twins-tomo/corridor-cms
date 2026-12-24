// Project storage: one folder per project, JSON content, templates, assets.
// Also: recent-project list, image resizing (EXIF orientation applied,
// location metadata dropped by re-encoding), and snapshot history.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace CorridorCms
{
    internal static class ProjectStore
    {
        public static Project CreateNew(string rootDir, string projectName)
        {
            Project project = new Project { Root = rootDir };
            project.Settings.Name = projectName;
            project.Settings.SiteTitle = projectName;
            project.Settings.CssFiles.Add("assets/css/style.css");
            FileUtil.EnsureDir(Path.Combine(rootDir, "content", "pages"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "content", "news"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "content", "albums"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "templates"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "assets", "css"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "assets", "images"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "assets", "files"));
            FileUtil.EnsureDir(Path.Combine(rootDir, "assets", "js"));
            FileUtil.WriteText(Path.Combine(rootDir, "templates", "standard.html"), DefaultTemplates.Standard);
            FileUtil.WriteText(Path.Combine(rootDir, "templates", "top.html"), DefaultTemplates.Top);
            FileUtil.WriteText(Path.Combine(rootDir, "templates", "simple.html"), DefaultTemplates.Simple);
            FileUtil.WriteText(Path.Combine(rootDir, "assets", "css", "style.css"), DefaultTemplates.Css);

            PageItem topPage = new PageItem
            {
                Slug = "index", Title = "トップページ", Template = "top",
                Description = projectName + "のトップページです。", InMenu = true, MenuOrder = 0
            };
            topPage.Blocks.Add(new Block { Type = "heading", Level = 2, Text = "ようこそ" });
            topPage.Blocks.Add(new Block
            {
                Type = "paragraph",
                Text = "このページはCorridor CMSで編集できます。本文はブロック式・Markdown式・見たまま編集の3方式で切り替えて書けます。"
            });
            topPage.Blocks.Add(new Block { Type = "heading", Level = 2, Text = "お知らせ" });
            topPage.Blocks.Add(new Block { Type = "news", Count = 5 });
            project.Pages.Add(topPage);

            PageItem aboutPage = new PageItem
            {
                Slug = "about", Title = "このサイトについて", Template = "standard",
                Description = "サイトの紹介ページです。", InMenu = true, MenuOrder = 1
            };
            aboutPage.Blocks.Add(new Block { Type = "paragraph", Text = "紹介文をここに書きます。" });
            project.Pages.Add(aboutPage);

            NewsItem firstNews = new NewsItem
            {
                Slug = "first-news", Title = "サイトを開設しました", Category = "お知らせ",
                Summary = "新しいサイトを開設しました。"
            };
            firstNews.Tags.Add("開設");
            firstNews.Blocks.Add(new Block { Type = "paragraph", Text = "サイトを開設しました。今後の更新をお楽しみに。" });
            project.News.Add(firstNews);
            Save(project);
            return project;
        }

        public static bool IsProjectFolder(string rootDir)
        {
            return File.Exists(Path.Combine(rootDir, "project.json"));
        }

        public static Project Load(string rootDir)
        {
            Project project = new Project { Root = rootDir };
            string settingsPath = Path.Combine(rootDir, "project.json");
            if (File.Exists(settingsPath))
                project.Settings = JsonUtil.Deserialize<ProjectSettings>(FileUtil.ReadTextSmart(settingsPath))
                                   ?? new ProjectSettings();
            project.Pages = LoadItems<PageItem>(Path.Combine(rootDir, "content", "pages"));
            project.News = LoadItems<NewsItem>(Path.Combine(rootDir, "content", "news"));
            project.Albums = LoadItems<AlbumItem>(Path.Combine(rootDir, "content", "albums"));
            string filesPath = Path.Combine(rootDir, "content", "files.json");
            if (File.Exists(filesPath))
                project.Files = JsonUtil.Deserialize<List<FileEntry>>(FileUtil.ReadTextSmart(filesPath))
                                ?? new List<FileEntry>();
            return project;
        }

        private static List<T> LoadItems<T>(string itemDir) where T : class
        {
            List<T> itemList = new List<T>();
            if (!Directory.Exists(itemDir)) return itemList;
            foreach (string itemFile in Directory.GetFiles(itemDir, "*.json"))
            {
                try
                {
                    T loadedItem = JsonUtil.Deserialize<T>(FileUtil.ReadTextSmart(itemFile));
                    if (loadedItem != null) itemList.Add(loadedItem);
                }
                catch (Exception loadEx)
                {
                    Logger.Write("Load failed " + itemFile + ": " + loadEx.Message);
                }
            }
            return itemList;
        }

        public static void Save(Project project)
        {
            FileUtil.EnsureDir(project.Root);
            FileUtil.WriteText(Path.Combine(project.Root, "project.json"),
                JsonUtil.Pretty(JsonUtil.Serialize(project.Settings)));
            SaveItems(Path.Combine(project.Root, "content", "pages"), project.Pages,
                delegate(PageItem page) { return page.Id; });
            SaveItems(Path.Combine(project.Root, "content", "news"), project.News,
                delegate(NewsItem news) { return news.Id; });
            SaveItems(Path.Combine(project.Root, "content", "albums"), project.Albums,
                delegate(AlbumItem album) { return album.Id; });
            FileUtil.WriteText(Path.Combine(project.Root, "content", "files.json"),
                JsonUtil.Pretty(JsonUtil.Serialize(project.Files)));
        }

        private static void SaveItems<T>(string itemDir, List<T> itemList, Func<T, string> idSelector)
        {
            FileUtil.EnsureDir(itemDir);
            HashSet<string> keepNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (T item in itemList)
            {
                string fileName = idSelector(item) + ".json";
                keepNames.Add(fileName);
                FileUtil.WriteText(Path.Combine(itemDir, fileName),
                    JsonUtil.Pretty(JsonUtil.Serialize(item)));
            }
            foreach (string existingFile in Directory.GetFiles(itemDir, "*.json"))
            {
                if (!keepNames.Contains(Path.GetFileName(existingFile)))
                    File.Delete(existingFile);
            }
        }

        public static List<string> TemplateNames(Project project)
        {
            List<string> nameList = new List<string>();
            if (Directory.Exists(project.TemplatesDir))
                foreach (string templateFile in Directory.GetFiles(project.TemplatesDir, "*.html"))
                    nameList.Add(Path.GetFileNameWithoutExtension(templateFile));
            nameList.Sort();
            return nameList;
        }

        public static string LoadTemplate(Project project, string templateName)
        {
            string wantedName = string.IsNullOrEmpty(templateName)
                ? project.Settings.DefaultTemplate : templateName;
            string templatePath = Path.Combine(project.TemplatesDir, wantedName + ".html");
            if (File.Exists(templatePath)) return FileUtil.ReadTextSmart(templatePath);
            string fallbackPath = Path.Combine(project.TemplatesDir, "standard.html");
            if (File.Exists(fallbackPath)) return FileUtil.ReadTextSmart(fallbackPath);
            return DefaultTemplates.Standard;
        }

        // ---- recent projects (app-level, in %LOCALAPPDATA%) ----
        private static string RecentFilePath
        {
            get
            {
                string appDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CorridorCms");
                FileUtil.EnsureDir(appDataDir);
                return Path.Combine(appDataDir, "recent-projects.txt");
            }
        }
        public static List<string> RecentProjects()
        {
            List<string> recentList = new List<string>();
            try
            {
                if (File.Exists(RecentFilePath))
                    foreach (string recentLine in File.ReadAllLines(RecentFilePath, Encoding.UTF8))
                        if (recentLine.Trim().Length > 0 && Directory.Exists(recentLine.Trim()))
                            recentList.Add(recentLine.Trim());
            }
            catch { }
            return recentList;
        }
        public static void RememberProject(string rootDir)
        {
            List<string> recentList = RecentProjects();
            recentList.RemoveAll(delegate(string recentPath)
            {
                return string.Equals(recentPath, rootDir, StringComparison.OrdinalIgnoreCase);
            });
            recentList.Insert(0, rootDir);
            if (recentList.Count > 10) recentList.RemoveRange(10, recentList.Count - 10);
            try { File.WriteAllLines(RecentFilePath, recentList.ToArray(), new UTF8Encoding(false)); }
            catch { }
        }
    }

    internal static class DefaultTemplates
    {
        public const string Standard =
@"<!DOCTYPE html>
<html lang=""ja"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>{{title}} | {{site_title}}</title>
<meta name=""description"" content=""{{description}}"">
{{ogp}}
{{favicon}}
{{css}}
{{search_console}}
</head>
<body>
<header class=""site-header"">
  <div class=""site-title""><a href=""{{home_url}}"">{{site_title}}</a></div>
  {{menu}}
</header>
{{breadcrumb}}
<main class=""content"">
<h1>{{title}}</h1>
{{content}}
{{share}}
</main>
<footer class=""site-footer""><p>{{site_title}}</p></footer>
{{analytics}}
</body>
</html>
";
        public const string Top =
@"<!DOCTYPE html>
<html lang=""ja"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>{{site_title}}</title>
<meta name=""description"" content=""{{description}}"">
{{ogp}}
{{favicon}}
{{css}}
{{search_console}}
</head>
<body>
<header class=""site-header"">
  <div class=""site-title""><a href=""{{home_url}}"">{{site_title}}</a></div>
  {{menu}}
</header>
<main class=""content"">
{{content}}
</main>
<footer class=""site-footer""><p>{{site_title}}</p></footer>
{{analytics}}
</body>
</html>
";
        public const string Simple =
@"<!DOCTYPE html>
<html lang=""ja"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>{{title}} | {{site_title}}</title>
<meta name=""description"" content=""{{description}}"">
{{ogp}}
{{favicon}}
{{css}}
</head>
<body>
<main class=""content"">
<h1>{{title}}</h1>
{{content}}
</main>
{{analytics}}
</body>
</html>
";
        public const string Css =
@"body { font-family: ""Hiragino Kaku Gothic ProN"", ""Yu Gothic"", Meiryo, sans-serif; margin: 0; color: #222; line-height: 1.7; }
.site-header { background: #2f4f4f; color: #fff; padding: 12px 20px; }
.site-title a { color: #fff; text-decoration: none; font-size: 22px; font-weight: bold; }
.site-menu { list-style: none; display: flex; flex-wrap: wrap; gap: 16px; margin: 8px 0 0; padding: 0; }
.site-menu a { color: #dff0f0; text-decoration: none; }
.site-menu a.current { text-decoration: underline; }
.content { max-width: 860px; margin: 0 auto; padding: 20px; }
.content img { max-width: 100%; height: auto; }
.breadcrumb { max-width: 860px; margin: 8px auto 0; padding: 0 20px; font-size: 13px; color: #666; }
.site-footer { background: #eee; padding: 16px 20px; text-align: center; color: #666; }
.news-list { list-style: none; padding: 0; }
.news-list li { border-bottom: 1px solid #ddd; padding: 10px 0; display: flex; gap: 12px; }
.news-list .news-thumb { width: 120px; height: auto; }
.news-date { color: #666; font-size: 13px; }
.button-link { display: inline-block; background: #2f4f4f; color: #fff; padding: 10px 22px; border-radius: 6px; text-decoration: none; }
table { border-collapse: collapse; }
th, td { border: 1px solid #bbb; padding: 6px 10px; }
.table-wrap { overflow-x: auto; }
.album-grid { display: grid; gap: 10px; }
.album-grid figure { margin: 0; }
.album-grid img { width: 100%; height: auto; display: block; }
.file-list { list-style: none; padding: 0; }
.file-list li { border-bottom: 1px solid #ddd; padding: 8px 0; }
.pagination { display: flex; gap: 10px; margin: 16px 0; }
@media (max-width: 640px) {
  .site-menu { flex-direction: column; gap: 4px; }
  .news-list li { flex-direction: column; }
}
";
        // Generated helper assets (lightbox + site search), written to output.
        public const string CorridorCss =
@".corridor-lightbox { position: fixed; inset: 0; background: rgba(0,0,0,.88); display: none; align-items: center; justify-content: center; z-index: 9999; }
.corridor-lightbox.open { display: flex; }
.corridor-lightbox img { max-width: 92vw; max-height: 86vh; }
.corridor-lightbox .lb-caption { position: absolute; bottom: 18px; left: 0; right: 0; text-align: center; color: #fff; }
.corridor-lightbox button { position: absolute; top: 50%; transform: translateY(-50%); font-size: 28px; background: none; border: none; color: #fff; cursor: pointer; padding: 16px; }
.corridor-lightbox .lb-prev { left: 6px; } .corridor-lightbox .lb-next { right: 6px; }
.corridor-lightbox .lb-close { top: 10px; right: 10px; transform: none; }
";
        public const string CorridorJs =
@"(function(){
  var box=null, imgs=[], idx=0;
  function ensure(){
    if(box) return;
    box=document.createElement('div'); box.className='corridor-lightbox';
    box.innerHTML='<button class=""lb-close"" aria-label=""閉じる"">×</button><button class=""lb-prev"" aria-label=""前へ"">‹</button><img alt=""""><button class=""lb-next"" aria-label=""次へ"">›</button><div class=""lb-caption""></div>';
    document.body.appendChild(box);
    box.querySelector('.lb-close').onclick=function(){box.classList.remove('open');};
    box.querySelector('.lb-prev').onclick=function(e){e.stopPropagation();show(idx-1);};
    box.querySelector('.lb-next').onclick=function(e){e.stopPropagation();show(idx+1);};
    box.onclick=function(){box.classList.remove('open');};
    document.addEventListener('keydown',function(e){
      if(!box.classList.contains('open'))return;
      if(e.key==='Escape')box.classList.remove('open');
      if(e.key==='ArrowLeft')show(idx-1);
      if(e.key==='ArrowRight')show(idx+1);
    });
  }
  function show(i){
    if(imgs.length===0)return;
    idx=(i+imgs.length)%imgs.length;
    box.querySelector('img').src=imgs[idx].getAttribute('data-full')||imgs[idx].src;
    box.querySelector('.lb-caption').textContent=imgs[idx].getAttribute('data-caption')||'';
  }
  document.addEventListener('click',function(e){
    var t=e.target;
    if(t.tagName==='IMG'&&t.hasAttribute('data-full')){
      ensure();
      imgs=Array.prototype.slice.call(document.querySelectorAll('img[data-full]'));
      show(imgs.indexOf(t));
      box.classList.add('open');
    }
  });
})();
";
    }

    internal static class ImageUtil
    {
        // Resize + re-encode as JPEG (drops EXIF incl. GPS), applying the
        // EXIF orientation first. Returns false when the file is not a
        // supported raster image.
        public static bool ResizeJpeg(string sourcePath, string destPath, int maxWidth, int quality)
        {
            try
            {
                using (Image sourceImage = Image.FromFile(sourcePath))
                {
                    ApplyOrientation(sourceImage);
                    int targetWidth = Math.Min(maxWidth, sourceImage.Width);
                    int targetHeight = (int)Math.Round(sourceImage.Height * (targetWidth / (double)sourceImage.Width));
                    if (targetHeight < 1) targetHeight = 1;
                    using (Bitmap resizedBitmap = new Bitmap(targetWidth, targetHeight))
                    using (Graphics graphics = Graphics.FromImage(resizedBitmap))
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        graphics.DrawImage(sourceImage, 0, 0, targetWidth, targetHeight);
                        FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                        ImageCodecInfo jpegCodec = FindCodec(ImageFormat.Jpeg);
                        EncoderParameters encoderParams = new EncoderParameters(1);
                        encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                        resizedBitmap.Save(destPath, jpegCodec, encoderParams);
                    }
                }
                return true;
            }
            catch (Exception resizeEx)
            {
                Logger.Write("Resize failed " + sourcePath + ": " + resizeEx.Message);
                return false;
            }
        }

        private static ImageCodecInfo FindCodec(ImageFormat format)
        {
            foreach (ImageCodecInfo codecInfo in ImageCodecInfo.GetImageEncoders())
                if (codecInfo.FormatID == format.Guid) return codecInfo;
            return null;
        }

        private static void ApplyOrientation(Image image)
        {
            try
            {
                const int orientationTag = 0x0112;
                if (Array.IndexOf(image.PropertyIdList, orientationTag) < 0) return;
                int orientationValue = image.GetPropertyItem(orientationTag).Value[0];
                switch (orientationValue)
                {
                    case 3: image.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 6: image.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 8: image.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                    case 2: image.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 4: image.RotateFlip(RotateFlipType.RotateNoneFlipY); break;
                }
            }
            catch { }
        }

        public static bool IsRasterImage(string filePath)
        {
            string extensionText = Path.GetExtension(filePath).ToLowerInvariant();
            return extensionText == ".jpg" || extensionText == ".jpeg" || extensionText == ".png"
                || extensionText == ".gif" || extensionText == ".bmp";
        }

        // Copy an image into assets/images with a URL-safe name; returns
        // project-relative path.
        public static string ImportImage(Project project, string sourcePath)
        {
            string safeName = TextUtil.SafeFileName(sourcePath);
            string destPath = FileUtil.UniquePath(
                Path.Combine(project.Root, "assets", "images", safeName));
            FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
            File.Copy(sourcePath, destPath, false);
            return "assets/images/" + Path.GetFileName(destPath);
        }

        public static string ImportImageBytes(Project project, byte[] imageBytes, string extensionText)
        {
            string safeName = "paste-" + DateTime.Now.ToString("yyyyMMddHHmmss") + extensionText;
            string destPath = FileUtil.UniquePath(
                Path.Combine(project.Root, "assets", "images", safeName));
            FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
            File.WriteAllBytes(destPath, imageBytes);
            return "assets/images/" + Path.GetFileName(destPath);
        }
    }

    // ---------- history snapshots ----------
    public class SnapshotInfo
    {
        public string Id { get; set; }
        public string CreatedAt { get; set; }
        public string Label { get; set; }
        public string Kind { get; set; }        // auto / manual / upload
        public bool Uploaded { get; set; }
        public string UploadTarget { get; set; }
        public bool UploadSuccess { get; set; }
        public Dictionary<string, string> SourceFiles { get; set; } // rel path -> sha256
        public Dictionary<string, string> OutputFiles { get; set; }
        public SnapshotInfo()
        {
            Id = Guid.NewGuid().ToString("N");
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            Label = ""; Kind = "auto"; UploadTarget = "";
            SourceFiles = new Dictionary<string, string>();
            OutputFiles = new Dictionary<string, string>();
        }
    }

    internal static class HistoryStore
    {
        private static string HistoryDir(Project project)
        {
            return Path.Combine(project.Root, ".history");
        }
        private static string ObjectsDir(Project project)
        {
            return Path.Combine(HistoryDir(project), "objects");
        }
        private static string IndexPath(Project project)
        {
            return Path.Combine(HistoryDir(project), "index.json");
        }

        public static List<SnapshotInfo> LoadIndex(Project project)
        {
            string indexPath = IndexPath(project);
            if (!File.Exists(indexPath)) return new List<SnapshotInfo>();
            try
            {
                return JsonUtil.Deserialize<List<SnapshotInfo>>(FileUtil.ReadTextSmart(indexPath))
                       ?? new List<SnapshotInfo>();
            }
            catch { return new List<SnapshotInfo>(); }
        }

        private static void SaveIndex(Project project, List<SnapshotInfo> snapshotList)
        {
            FileUtil.EnsureDir(HistoryDir(project));
            FileUtil.WriteText(IndexPath(project), JsonUtil.Pretty(JsonUtil.Serialize(snapshotList)));
        }

        private static Dictionary<string, string> CaptureTree(Project project, string treeRoot,
            HashSet<string> excludeTopDirs)
        {
            Dictionary<string, string> fileMap = new Dictionary<string, string>();
            if (!Directory.Exists(treeRoot)) return fileMap;
            FileUtil.EnsureDir(ObjectsDir(project));
            foreach (string filePath in FileUtil.AllFiles(treeRoot))
            {
                string relativePath = FileUtil.ToSlash(filePath.Substring(treeRoot.Length).TrimStart('\\', '/'));
                string topSegment = relativePath.Split('/')[0];
                if (excludeTopDirs != null && excludeTopDirs.Contains(topSegment)) continue;
                byte[] fileBytes = File.ReadAllBytes(filePath);
                string hashText = TextUtil.Sha256Hex(fileBytes);
                string objectPath = Path.Combine(ObjectsDir(project), hashText);
                if (!File.Exists(objectPath)) File.WriteAllBytes(objectPath, fileBytes);
                fileMap[relativePath] = hashText;
            }
            return fileMap;
        }

        public static SnapshotInfo TakeSnapshot(Project project, string kindText, string labelText)
        {
            SnapshotInfo snapshot = new SnapshotInfo { Kind = kindText, Label = labelText ?? "" };
            HashSet<string> excludeDirs = new HashSet<string> { ".history", "output" };
            snapshot.SourceFiles = CaptureTree(project, project.Root, excludeDirs);
            snapshot.OutputFiles = CaptureTree(project, project.OutputDir, null);
            List<SnapshotInfo> snapshotList = LoadIndex(project);
            // Skip an auto snapshot identical to the newest one.
            if (kindText == "auto" && snapshotList.Count > 0)
            {
                SnapshotInfo newestSnapshot = snapshotList[snapshotList.Count - 1];
                if (MapsEqual(newestSnapshot.SourceFiles, snapshot.SourceFiles)
                    && MapsEqual(newestSnapshot.OutputFiles, snapshot.OutputFiles))
                    return newestSnapshot;
            }
            snapshotList.Add(snapshot);
            SaveIndex(project, snapshotList);
            return snapshot;
        }

        private static bool MapsEqual(Dictionary<string, string> mapA, Dictionary<string, string> mapB)
        {
            if (mapA.Count != mapB.Count) return false;
            foreach (KeyValuePair<string, string> pairEntry in mapA)
            {
                string otherHash;
                if (!mapB.TryGetValue(pairEntry.Key, out otherHash) || otherHash != pairEntry.Value)
                    return false;
            }
            return true;
        }

        public static void MarkUploaded(Project project, string snapshotId, string targetText, bool successFlag)
        {
            List<SnapshotInfo> snapshotList = LoadIndex(project);
            foreach (SnapshotInfo snapshot in snapshotList)
            {
                if (snapshot.Id == snapshotId)
                {
                    snapshot.Uploaded = true;
                    snapshot.UploadTarget = targetText;
                    snapshot.UploadSuccess = successFlag;
                }
            }
            SaveIndex(project, snapshotList);
        }

        public static SnapshotInfo LatestUploaded(Project project)
        {
            SnapshotInfo latestSnapshot = null;
            foreach (SnapshotInfo snapshot in LoadIndex(project))
                if (snapshot.Uploaded && snapshot.UploadSuccess) latestSnapshot = snapshot;
            return latestSnapshot;
        }

        private static void RestoreTree(Project project, string treeRoot,
            Dictionary<string, string> fileMap, HashSet<string> excludeTopDirs)
        {
            // Remove current files not in the snapshot (within scope).
            if (Directory.Exists(treeRoot))
            {
                foreach (string filePath in new List<string>(FileUtil.AllFiles(treeRoot)))
                {
                    string relativePath = FileUtil.ToSlash(
                        filePath.Substring(treeRoot.Length).TrimStart('\\', '/'));
                    string topSegment = relativePath.Split('/')[0];
                    if (excludeTopDirs != null && excludeTopDirs.Contains(topSegment)) continue;
                    if (!fileMap.ContainsKey(relativePath)) File.Delete(filePath);
                }
            }
            foreach (KeyValuePair<string, string> pairEntry in fileMap)
            {
                string destPath = Path.Combine(treeRoot, pairEntry.Key.Replace('/', '\\'));
                string objectPath = Path.Combine(ObjectsDir(project), pairEntry.Value);
                if (!File.Exists(objectPath)) continue;
                FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                File.Copy(objectPath, destPath, true);
            }
        }

        // Restore source (working copy) to the snapshot. Caller snapshots
        // the current state first.
        public static void RestoreSource(Project project, SnapshotInfo snapshot)
        {
            HashSet<string> excludeDirs = new HashSet<string> { ".history", "output" };
            RestoreTree(project, project.Root, snapshot.SourceFiles, excludeDirs);
        }

        // Restore only the generated output (for publish-that-version).
        public static void RestoreOutput(Project project, SnapshotInfo snapshot)
        {
            RestoreTree(project, project.OutputDir, snapshot.OutputFiles, null);
        }

        public static List<string> DiffSummary(SnapshotInfo olderSnapshot, SnapshotInfo newerSnapshot)
        {
            List<string> diffLines = new List<string>();
            HashSet<string> allKeys = new HashSet<string>();
            foreach (string keyText in olderSnapshot.SourceFiles.Keys) allKeys.Add(keyText);
            foreach (string keyText in newerSnapshot.SourceFiles.Keys) allKeys.Add(keyText);
            List<string> sortedKeys = new List<string>(allKeys);
            sortedKeys.Sort();
            foreach (string keyText in sortedKeys)
            {
                string oldHash, newHash;
                bool inOld = olderSnapshot.SourceFiles.TryGetValue(keyText, out oldHash);
                bool inNew = newerSnapshot.SourceFiles.TryGetValue(keyText, out newHash);
                if (inOld && !inNew) diffLines.Add("削除: " + keyText);
                else if (!inOld && inNew) diffLines.Add("追加: " + keyText);
                else if (oldHash != newHash) diffLines.Add("変更: " + keyText);
            }
            return diffLines;
        }
    }
}
