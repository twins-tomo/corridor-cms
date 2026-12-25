// Corridor CMS - Windows desktop static-site CMS.
// Built on first launch by CorridorCms.bat using the C# compiler that ships
// with Windows (.NET Framework 4.8). WebView2 is used when its SDK DLLs are
// present in lib\ and the runtime is installed; otherwise preview falls
// back to the default browser.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Corridor CMS")]
[assembly: AssemblyProduct("Corridor CMS")]
[assembly: AssemblyCompany("Win-tools")]
[assembly: AssemblyDescription("Static-site CMS for Windows. Generates plain HTML that can be uploaded by syncing a folder.")]
[assembly: AssemblyVersion("0.1.3.0")]
[assembly: AssemblyFileVersion("0.1.3.0")]

namespace CorridorCms
{
    internal static class Program
    {
        public const string Version = "0.1.3";
        private static System.Threading.Mutex singleInstanceMutex;

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNewFlag;
            singleInstanceMutex = new System.Threading.Mutex(true, "CorridorCmsSingleInstance", out createdNewFlag);
            if (!createdNewFlag)
            {
                MessageBox.Show("Corridor CMSはすでに起動しています。", "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm(args));
            }
            catch (Exception ex)
            {
                Logger.Write("Fatal: " + ex);
                MessageBox.Show("起動中にエラーが発生しました。\n" + ex.Message +
                    "\n\n詳細は corridor-cms.log を確認してください。",
                    "Corridor CMS", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class AppIcon
    {
        private static System.Drawing.Icon cachedIcon;
        public static System.Drawing.Icon Get()
        {
            if (cachedIcon != null) return cachedIcon;
            try
            {
                string iconPath = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "CorridorCMS.ico");
                if (File.Exists(iconPath))
                    cachedIcon = new System.Drawing.Icon(iconPath);
                else
                    cachedIcon = System.Drawing.Icon.ExtractAssociatedIcon(
                        Application.ExecutablePath);
            }
            catch { cachedIcon = null; }
            return cachedIcon;
        }
    }

    internal class AppForm : Form
    {
        protected AppForm()
        {
            System.Drawing.Icon appIcon = AppIcon.Get();
            if (appIcon != null) Icon = appIcon;
        }
    }

    internal static class Logger
    {
        private static readonly object Gate = new object();
        public static string LogPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "corridor-cms.log"); }
        }
        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    File.AppendAllText(LogPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + "\r\n",
                        new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    // ---------- data model (canonical store is block JSON) ----------

    public class Block
    {
        public string Type { get; set; }        // heading/paragraph/image/list/quote/table/button/hr/html/faq/album/news/files/map/video/share/code
        public string Text { get; set; }
        public int Level { get; set; }          // heading level 1-6
        public List<string> Items { get; set; } // list items / faq answers pair with Text
        public string Src { get; set; }         // image path (project-relative) or embed source
        public string Alt { get; set; }
        public string Caption { get; set; }
        public string Href { get; set; }
        public List<List<string>> Rows { get; set; } // table; first row is header when HeaderRow
        public bool HeaderRow { get; set; }
        public bool Ordered { get; set; }
        public string RefId { get; set; }       // album id / category filter
        public int Count { get; set; }          // news latest count etc.
        public Block()
        {
            Type = "paragraph"; Text = ""; Level = 2;
            Items = new List<string>(); Src = ""; Alt = ""; Caption = ""; Href = "";
            Rows = new List<List<string>>(); RefId = ""; Count = 5;
        }
        public Block CloneBlock()
        {
            return JsonUtil.Deserialize<Block>(JsonUtil.Serialize(this));
        }
        public string SummaryText()
        {
            string bodyText = (Text ?? "").Replace("\r", " ").Replace("\n", " ");
            if (bodyText.Length > 40) bodyText = bodyText.Substring(0, 40) + "…";
            return TypeLabel(Type) + (bodyText.Length > 0 ? ": " + bodyText : "");
        }
        public static string TypeLabel(string blockType)
        {
            switch (blockType)
            {
                case "heading": return "見出し";
                case "paragraph": return "本文";
                case "image": return "画像";
                case "list": return "リスト";
                case "quote": return "引用";
                case "table": return "表";
                case "button": return "ボタン";
                case "hr": return "区切り線";
                case "html": return "HTML直接入力";
                case "faq": return "FAQ";
                case "album": return "フォトアルバム";
                case "news": return "最新ニュース";
                case "files": return "ファイル一覧";
                case "map": return "地図";
                case "video": return "動画";
                case "share": return "SNS共有";
                case "code": return "コード";
                default: return blockType ?? "";
            }
        }
    }

    public class PageItem
    {
        public string Id { get; set; }
        public string Slug { get; set; }        // path without extension, "" or "index" = top
        public string Title { get; set; }
        public string Description { get; set; }
        public string Template { get; set; }
        public bool Draft { get; set; }
        public bool InMenu { get; set; }
        public int MenuOrder { get; set; }
        public string RawHtml { get; set; }     // non-empty = preserved original HTML page
        public List<Block> Blocks { get; set; }
        public PageItem()
        {
            Id = Guid.NewGuid().ToString("N"); Slug = ""; Title = ""; Description = "";
            Template = ""; RawHtml = ""; Blocks = new List<Block>();
        }
    }

    public class NewsItem
    {
        public string Id { get; set; }
        public string Slug { get; set; }
        public string Title { get; set; }
        public string Date { get; set; }        // yyyy-MM-dd
        public string Category { get; set; }
        public List<string> Tags { get; set; }
        public string Thumbnail { get; set; }
        public string Summary { get; set; }
        public bool Draft { get; set; }
        public string RawHtml { get; set; }
        public List<Block> Blocks { get; set; }
        public NewsItem()
        {
            Id = Guid.NewGuid().ToString("N"); Slug = ""; Title = "";
            Date = DateTime.Today.ToString("yyyy-MM-dd"); Category = "";
            Tags = new List<string>(); Thumbnail = ""; Summary = ""; RawHtml = "";
            Blocks = new List<Block>();
        }
        public DateTime DateValue()
        {
            DateTime parsedDate;
            if (DateTime.TryParse(Date, out parsedDate)) return parsedDate.Date;
            return DateTime.Today;
        }
    }

    public class PhotoItem
    {
        public string File { get; set; }        // project-relative path under assets/images
        public string Caption { get; set; }
        public string Alt { get; set; }
        public PhotoItem() { File = ""; Caption = ""; Alt = ""; }
    }

    public class AlbumItem
    {
        public string Id { get; set; }
        public string Slug { get; set; }
        public string Title { get; set; }
        public string Date { get; set; }
        public string Description { get; set; }
        public List<PhotoItem> Photos { get; set; }
        public AlbumItem()
        {
            Id = Guid.NewGuid().ToString("N"); Slug = ""; Title = "";
            Date = DateTime.Today.ToString("yyyy-MM-dd"); Description = "";
            Photos = new List<PhotoItem>();
        }
    }

    public class FileEntry
    {
        public string Id { get; set; }
        public string File { get; set; }        // project-relative, assets/files/...
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string Date { get; set; }
        public string Category { get; set; }
        public List<string> Tags { get; set; }
        public FileEntry()
        {
            Id = Guid.NewGuid().ToString("N"); File = ""; DisplayName = "";
            Description = ""; Date = DateTime.Today.ToString("yyyy-MM-dd");
            Category = ""; Tags = new List<string>();
        }
    }

    public class ProjectSettings
    {
        public string Name { get; set; }
        public string SiteTitle { get; set; }
        public string BaseUrl { get; set; }     // e.g. https://example.com/ (for RSS/OGP/sitemap)
        public string DefaultTemplate { get; set; }
        public List<string> CssFiles { get; set; } // project-relative css paths
        public string AnalyticsTag { get; set; }
        public string SearchConsoleTag { get; set; }
        public string Favicon { get; set; }
        public int NewsPerPage { get; set; }
        public int TopNewsCount { get; set; }
        public int RssCount { get; set; }
        public string NewsListTemplate { get; set; }
        public string NewsItemTemplate { get; set; }
        public int AlbumColumns { get; set; }
        public int ImageMaxWidth { get; set; }
        public int ThumbWidth { get; set; }
        public string UploadProgram { get; set; }
        public string UploadArgs { get; set; }
        public string WinScpPath { get; set; }
        public string WinScpSession { get; set; }
        public string RemotePath { get; set; }
        public bool DeleteSync { get; set; }
        public ProjectSettings()
        {
            Name = "新しいサイト"; SiteTitle = "新しいサイト"; BaseUrl = "";
            DefaultTemplate = "standard"; CssFiles = new List<string>();
            AnalyticsTag = ""; SearchConsoleTag = ""; Favicon = "";
            NewsPerPage = 10; TopNewsCount = 5; RssCount = 20;
            NewsListTemplate = ""; NewsItemTemplate = "";
            AlbumColumns = 3; ImageMaxWidth = 1600; ThumbWidth = 480;
            UploadProgram = ""; UploadArgs = ""; WinScpPath = "";
            WinScpSession = ""; RemotePath = ""; DeleteSync = false;
        }
    }

    public class Project
    {
        public string Root { get; set; }
        public ProjectSettings Settings { get; set; }
        public List<PageItem> Pages { get; set; }
        public List<NewsItem> News { get; set; }
        public List<AlbumItem> Albums { get; set; }
        public List<FileEntry> Files { get; set; }
        public Project()
        {
            Root = ""; Settings = new ProjectSettings();
            Pages = new List<PageItem>(); News = new List<NewsItem>();
            Albums = new List<AlbumItem>(); Files = new List<FileEntry>();
        }
        public string OutputDir { get { return Path.Combine(Root, "output"); } }
        public string ContentDir { get { return Path.Combine(Root, "content"); } }
        public string TemplatesDir { get { return Path.Combine(Root, "templates"); } }
        public string AssetsDir { get { return Path.Combine(Root, "assets"); } }
        public AlbumItem FindAlbum(string albumId)
        {
            foreach (AlbumItem album in Albums) if (album.Id == albumId) return album;
            return null;
        }
    }

    // ---------- small utilities ----------

    internal static class JsonUtil
    {
        private static JavaScriptSerializer NewSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }
        public static string Serialize(object value)
        {
            return NewSerializer().Serialize(value);
        }
        public static T Deserialize<T>(string jsonText)
        {
            return NewSerializer().Deserialize<T>(jsonText);
        }
        public static string Pretty(string jsonText)
        {
            StringBuilder prettyBuilder = new StringBuilder();
            int indentLevel = 0;
            bool inStringFlag = false;
            bool escapedFlag = false;
            foreach (char currentChar in jsonText)
            {
                if (inStringFlag)
                {
                    prettyBuilder.Append(currentChar);
                    if (escapedFlag) escapedFlag = false;
                    else if (currentChar == '\\') escapedFlag = true;
                    else if (currentChar == '"') inStringFlag = false;
                    continue;
                }
                switch (currentChar)
                {
                    case '"': inStringFlag = true; prettyBuilder.Append(currentChar); break;
                    case '{':
                    case '[':
                        prettyBuilder.Append(currentChar);
                        indentLevel++;
                        prettyBuilder.Append("\r\n").Append(new string(' ', indentLevel * 2));
                        break;
                    case '}':
                    case ']':
                        indentLevel--;
                        prettyBuilder.Append("\r\n").Append(new string(' ', indentLevel * 2)).Append(currentChar);
                        break;
                    case ',':
                        prettyBuilder.Append(currentChar).Append("\r\n").Append(new string(' ', indentLevel * 2));
                        break;
                    case ':': prettyBuilder.Append(": "); break;
                    default: prettyBuilder.Append(currentChar); break;
                }
            }
            return prettyBuilder.ToString();
        }
    }

    internal static class TextUtil
    {
        public static string Esc(string rawText)
        {
            if (rawText == null) return "";
            return rawText.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                          .Replace("\"", "&quot;");
        }
        public static string Slugify(string rawText)
        {
            if (string.IsNullOrWhiteSpace(rawText)) return "page";
            string loweredText = rawText.Trim().ToLowerInvariant();
            StringBuilder slugBuilder = new StringBuilder();
            foreach (char slugChar in loweredText)
            {
                if ((slugChar >= 'a' && slugChar <= 'z') || (slugChar >= '0' && slugChar <= '9')
                    || slugChar == '-' || slugChar == '_')
                    slugBuilder.Append(slugChar);
                else if (slugChar == ' ' || slugChar == '/' || slugChar == '\\')
                    slugBuilder.Append('-');
                // Japanese and other characters are dropped for URL safety;
                // callers fall back to a date/id based slug when empty.
            }
            string slugText = Regex.Replace(slugBuilder.ToString(), "-+", "-").Trim('-');
            return slugText.Length == 0 ? "" : slugText;
        }
        // Slug for category/tag names that may be Japanese-only: fall back
        // to a short hash so paths never collapse to ".html".
        public static string SlugOrHash(string rawText)
        {
            string slugText = Slugify(rawText);
            if (slugText.Length > 0) return slugText;
            return "c-" + Sha256Hex(Encoding.UTF8.GetBytes(rawText ?? "")).Substring(0, 8);
        }
        public static string SafeFileName(string rawName)
        {
            string baseName = Path.GetFileNameWithoutExtension(rawName ?? "file");
            string extensionText = Path.GetExtension(rawName ?? "").ToLowerInvariant();
            string slugText = Slugify(baseName);
            if (slugText.Length == 0)
                slugText = "file-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            return slugText + extensionText;
        }
        public static string FormatSize(long byteCount)
        {
            if (byteCount < 1024) return byteCount + " B";
            if (byteCount < 1024 * 1024) return (byteCount / 1024.0).ToString("0.0") + " KB";
            return (byteCount / 1024.0 / 1024.0).ToString("0.00") + " MB";
        }
        public static string Sha256Hex(byte[] dataBytes)
        {
            using (SHA256 shaAlgorithm = SHA256.Create())
            {
                byte[] hashBytes = shaAlgorithm.ComputeHash(dataBytes);
                StringBuilder hashBuilder = new StringBuilder();
                foreach (byte hashByte in hashBytes) hashBuilder.Append(hashByte.ToString("x2"));
                return hashBuilder.ToString();
            }
        }
        public static string RelativeUrl(string fromDirPath, string toPath)
        {
            // fromDirPath: "" (site root) or "news/2026" style directory of the page.
            if (string.IsNullOrEmpty(fromDirPath)) return toPath;
            string[] fromParts = fromDirPath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            string[] toParts = toPath.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            int commonCount = 0;
            while (commonCount < fromParts.Length && commonCount < toParts.Length - 1
                   && fromParts[commonCount] == toParts[commonCount])
                commonCount++;
            StringBuilder relativeBuilder = new StringBuilder();
            for (int upIndex = commonCount; upIndex < fromParts.Length; upIndex++)
                relativeBuilder.Append("../");
            for (int partIndex = commonCount; partIndex < toParts.Length; partIndex++)
            {
                if (partIndex > commonCount) relativeBuilder.Append("/");
                relativeBuilder.Append(toParts[partIndex]);
            }
            return relativeBuilder.ToString();
        }
        public static string DirOf(string slugPath)
        {
            if (string.IsNullOrEmpty(slugPath)) return "";
            int slashIndex = slugPath.LastIndexOf('/');
            return slashIndex < 0 ? "" : slugPath.Substring(0, slashIndex);
        }
    }

    internal static class FileUtil
    {
        public static void EnsureDir(string dirPath)
        {
            if (!Directory.Exists(dirPath)) Directory.CreateDirectory(dirPath);
        }
        public static void WriteText(string filePath, string contentText)
        {
            EnsureDir(Path.GetDirectoryName(filePath));
            File.WriteAllText(filePath, contentText, new UTF8Encoding(false));
        }
        public static string ReadTextSmart(string filePath)
        {
            byte[] rawBytes = File.ReadAllBytes(filePath);
            return DecodeSmart(rawBytes);
        }
        public static string DecodeSmart(byte[] rawBytes)
        {
            if (rawBytes.Length >= 3 && rawBytes[0] == 0xEF && rawBytes[1] == 0xBB && rawBytes[2] == 0xBF)
                return Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3);
            if (rawBytes.Length >= 2 && rawBytes[0] == 0xFF && rawBytes[1] == 0xFE)
                return Encoding.Unicode.GetString(rawBytes);
            try
            {
                return new UTF8Encoding(false, true).GetString(rawBytes);
            }
            catch
            {
                try { return Encoding.GetEncoding(932).GetString(rawBytes); }
                catch { return Encoding.Default.GetString(rawBytes); }
            }
        }
        public static IEnumerable<string> AllFiles(string rootDir)
        {
            if (!Directory.Exists(rootDir)) yield break;
            foreach (string filePath in Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories))
                yield return filePath;
        }
        public static string ToSlash(string windowsPath)
        {
            return (windowsPath ?? "").Replace('\\', '/');
        }
        public static string UniquePath(string desiredPath)
        {
            if (!File.Exists(desiredPath) && !Directory.Exists(desiredPath)) return desiredPath;
            string dirPart = Path.GetDirectoryName(desiredPath);
            string namePart = Path.GetFileNameWithoutExtension(desiredPath);
            string extPart = Path.GetExtension(desiredPath);
            for (int suffixNumber = 2; suffixNumber < 10000; suffixNumber++)
            {
                string candidatePath = Path.Combine(dirPart, namePart + "-" + suffixNumber + extPart);
                if (!File.Exists(candidatePath)) return candidatePath;
            }
            return desiredPath;
        }
    }
}
