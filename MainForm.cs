// Main window: project tree, three editors (blocks / Markdown / WYSIWYG),
// preview with PC/smartphone widths, generate, upload, history entry points.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
#if WEBVIEW2
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
#endif

namespace CorridorCms
{
    internal class MainForm : AppForm
    {
        private Project project;
        private PageItem currentPage;
        private NewsItem currentNews;
        private List<Block> currentBlocks;
        private string currentEditorMode = "blocks";
        private bool loadingEditorFlag;

        private TreeView projectTree;
        private TabControl editorTabs;
        private ListBox blockListBox;
        private TextBox blockTextBox;
        private TextBox blockSubBox;      // href / src / ref / caption depending on type
        private NumericUpDown blockLevelBox;
        private TextBox markdownBox;
        private Panel wysiwygPanel;
        private Panel previewPanel;
        private Panel previewHostPanel;
        private ComboBox widthCombo;
        private NumericUpDown customWidthBox;
        private NumericUpDown zoomBox;
        private CheckBox mobileUaCheck;
        private Label statusLabel;
        private TextBox titleBox;
        private TextBox slugBox;
        private TextBox descriptionBox;
        private ComboBox templateCombo;
        private CheckBox draftCheck;
        private CheckBox menuCheck;
#if WEBVIEW2
        private WebView2 previewView;
        private WebView2 wysiwygView;
        private bool previewReadyFlag;
        private bool wysiwygReadyFlag;
        private string webViewErrorText;
#endif

        public MainForm(string[] args)
        {
            Text = "Corridor CMS";
            Width = 1280; Height = 800;
            MinimumSize = new Size(960, 600);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
            string startProjectDir = args != null && args.Length > 0 ? args[0] : null;
            if (!string.IsNullOrEmpty(startProjectDir) && ProjectStore.IsProjectFolder(startProjectDir))
                OpenProject(startProjectDir);
            else
            {
                List<string> recentList = ProjectStore.RecentProjects();
                if (recentList.Count > 0 && ProjectStore.IsProjectFolder(recentList[0]))
                    OpenProject(recentList[0]);
                else
                    SetStatus("プロジェクトが開かれていません。ファイルメニューから新規作成または開いてください。");
            }
        }

        private void BuildUi()
        {
            MenuStrip mainMenu = new MenuStrip
            {
                Dock = DockStyle.Top, AutoSize = true, CanOverflow = false,
                LayoutStyle = ToolStripLayoutStyle.Flow
            };
            FlowLayoutSettings menuFlow =
                mainMenu.LayoutSettings as FlowLayoutSettings;
            if (menuFlow != null) menuFlow.WrapContents = true;
            mainMenu.Items.Add(BuildFileMenu());
            mainMenu.Items.Add(BuildEditMenu());
            mainMenu.Items.Add(BuildGenerateMenu());
            mainMenu.Items.Add(BuildImportMenu());
            mainMenu.Items.Add(BuildUploadMenu());
            ToolStripMenuItem historyMenu = new ToolStripMenuItem("履歴");
            historyMenu.Click += delegate { ShowHistory(); };
            mainMenu.Items.Add(historyMenu);
            ToolStripMenuItem settingsMenu = new ToolStripMenuItem("プロジェクト設定");
            settingsMenu.Click += delegate { ShowSettings(); };
            mainMenu.Items.Add(settingsMenu);
            MainMenuStrip = mainMenu;

            SplitContainer outerSplit = new SplitContainer
            {
                Dock = DockStyle.Fill, SplitterDistance = 260
            };
            projectTree = new TreeView { Dock = DockStyle.Fill, HideSelection = false };
            projectTree.AfterSelect += OnTreeSelect;
            Panel leftPanel = new Panel { Dock = DockStyle.Fill };
            FlowLayoutPanel leftButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, Height = 76, WrapContents = true,
                Padding = new Padding(2)
            };
            leftButtons.Controls.Add(MakeButton("ページ追加", delegate { AddPage(); }));
            leftButtons.Controls.Add(MakeButton("ニュース追加", delegate { AddNews(); }));
            leftButtons.Controls.Add(MakeButton("アルバム追加", delegate { AddAlbum(); }));
            leftButtons.Controls.Add(MakeButton("ファイル管理", delegate { ShowFiles(); }));
            leftButtons.Controls.Add(MakeButton("削除", delegate { DeleteSelected(); }));
            leftPanel.Controls.Add(projectTree);
            leftPanel.Controls.Add(leftButtons);
            outerSplit.Panel1.Controls.Add(leftPanel);

            SplitContainer rightSplit = new SplitContainer
            {
                Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
                SplitterDistance = 132, Panel1MinSize = 112
            };
            rightSplit.Panel1.Controls.Add(BuildPropertiesPanel());
            rightSplit.Panel2.Controls.Add(BuildEditorTabs());
            outerSplit.Panel2.Controls.Add(rightSplit);
            Controls.Add(outerSplit);

            statusLabel = new Label
            {
                Dock = DockStyle.Bottom, Height = 24, Text = "",
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(statusLabel);
            Controls.Add(mainMenu);
        }

        private Button MakeButton(string buttonText, EventHandler clickHandler)
        {
            Button button = new Button { Text = buttonText, AutoSize = true };
            button.Click += clickHandler;
            return button;
        }

        private ToolStripMenuItem BuildFileMenu()
        {
            ToolStripMenuItem fileMenu = new ToolStripMenuItem("ファイル");
            fileMenu.DropDownItems.Add("プロジェクトを新規作成", null, delegate { NewProject(); });
            fileMenu.DropDownItems.Add("プロジェクトを開く", null, delegate { OpenProjectDialog(); });
            ToolStripMenuItem recentMenu = new ToolStripMenuItem("最近開いたプロジェクト");
            recentMenu.DropDownOpening += delegate
            {
                recentMenu.DropDownItems.Clear();
                foreach (string recentPath in ProjectStore.RecentProjects())
                {
                    string capturedPath = recentPath;
                    recentMenu.DropDownItems.Add(capturedPath, null,
                        delegate { OpenProject(capturedPath); });
                }
                if (recentMenu.DropDownItems.Count == 0)
                    recentMenu.DropDownItems.Add("(なし)").Enabled = false;
            };
            fileMenu.DropDownItems.Add(recentMenu);
            fileMenu.DropDownItems.Add("保存", null, delegate { SaveCurrent(); });
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add("プロジェクトをzip書き出し", null, delegate { ExportZip(); });
            fileMenu.DropDownItems.Add("zipからプロジェクト読み込み", null, delegate { ImportZip(); });
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add("終了", null, delegate { Close(); });
            return fileMenu;
        }

        private ToolStripMenuItem BuildEditMenu()
        {
            ToolStripMenuItem editMenu = new ToolStripMenuItem("編集");
            editMenu.DropDownItems.Add("Wordから貼り付け", null, delegate { PasteRich(false); });
            editMenu.DropDownItems.Add("Excelから貼り付け", null, delegate { PasteRich(true); });
            editMenu.DropDownItems.Add("書式なしで貼り付け", null, delegate { PastePlain(); });
            editMenu.DropDownItems.Add("CSVを取り込んで表にする", null, delegate { ImportCsvTable(); });
            return editMenu;
        }

        private ToolStripMenuItem BuildGenerateMenu()
        {
            ToolStripMenuItem generateMenu = new ToolStripMenuItem("生成");
            generateMenu.DropDownItems.Add("サイトを生成", null, delegate { GenerateSite(true); });
            generateMenu.DropDownItems.Add("生成前チェック", null, delegate { RunChecks(); });
            generateMenu.DropDownItems.Add("外部リンク確認 (間隔を空けて)", null,
                delegate { CheckExternalLinks(); });
            generateMenu.DropDownItems.Add("出力フォルダを開く", null, delegate
            {
                if (project != null && Directory.Exists(project.OutputDir))
                    System.Diagnostics.Process.Start(project.OutputDir);
            });
            return generateMenu;
        }

        private ToolStripMenuItem BuildImportMenu()
        {
            ToolStripMenuItem importMenu = new ToolStripMenuItem("取り込み");
            importMenu.DropDownItems.Add("フォルダから取り込む", null, delegate { ImportFromFolder(); });
            importMenu.DropDownItems.Add("URLから取り込む", null, delegate { ImportFromUrl(); });
            importMenu.DropDownItems.Add("共通部分をテンプレート化", null,
                delegate { ExtractCommonTemplateDialog(); });
            return importMenu;
        }

        private ToolStripMenuItem BuildUploadMenu()
        {
            ToolStripMenuItem uploadMenu = new ToolStripMenuItem("アップロード");
            uploadMenu.DropDownItems.Add("アップロード用ソフトを起動", null,
                delegate { LaunchUploadProgram(); });
            uploadMenu.DropDownItems.Add("WinSCPで差分確認", null, delegate { WinScpUpload(true); });
            uploadMenu.DropDownItems.Add("WinSCPでアップロード", null, delegate { WinScpUpload(false); });
            return uploadMenu;
        }

        private Panel BuildPropertiesPanel()
        {
            Panel propertiesPanel = new Panel { Dock = DockStyle.Fill };
            TableLayoutPanel layoutTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2
            };
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15));
            layoutTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layoutTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            titleBox = new TextBox { Dock = DockStyle.Fill };
            slugBox = new TextBox { Dock = DockStyle.Fill };
            descriptionBox = new TextBox { Dock = DockStyle.Fill };
            templateCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            draftCheck = new CheckBox { Text = "下書き", AutoSize = true };
            menuCheck = new CheckBox { Text = "メニューに載せる", AutoSize = true, Checked = true };
            layoutTable.Controls.Add(LabeledControl("タイトル", titleBox), 0, 0);
            layoutTable.Controls.Add(LabeledControl("URL名 (slug)", slugBox), 1, 0);
            layoutTable.Controls.Add(LabeledControl("テンプレート", templateCombo), 2, 0);
            FlowLayoutPanel checkPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(2)
            };
            checkPanel.Controls.Add(draftCheck);
            checkPanel.Controls.Add(menuCheck);
            checkPanel.Controls.Add(MakeButton("保存", delegate { SaveCurrent(); }));
            layoutTable.Controls.Add(checkPanel, 3, 0);
            layoutTable.Controls.Add(LabeledControl("説明文 (description / 概要)", descriptionBox), 0, 1);
            layoutTable.SetColumnSpan(layoutTable.GetControlFromPosition(0, 1), 4);
            propertiesPanel.Controls.Add(layoutTable);
            return propertiesPanel;
        }

        private Panel LabeledControl(string labelText, Control innerControl)
        {
            Panel wrapperPanel = new Panel { Dock = DockStyle.Fill };
            Label captionLabel = new Label { Text = labelText, Dock = DockStyle.Top, Height = 16 };
            innerControl.Dock = DockStyle.Fill;
            wrapperPanel.Controls.Add(innerControl);
            wrapperPanel.Controls.Add(captionLabel);
            return wrapperPanel;
        }

        private TabControl BuildEditorTabs()
        {
            editorTabs = new TabControl { Dock = DockStyle.Fill };
            TabPage blocksTab = new TabPage("ブロック式") { Tag = "blocks" };
            blocksTab.Controls.Add(BuildBlockEditor());
            TabPage markdownTab = new TabPage("Markdown式") { Tag = "markdown" };
            markdownBox = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Both,
                Font = new Font("Consolas", 10), AcceptsReturn = true, WordWrap = false
            };
            markdownTab.Controls.Add(markdownBox);
            TabPage wysiwygTab = new TabPage("見たまま編集") { Tag = "wysiwyg" };
            wysiwygPanel = new Panel { Dock = DockStyle.Fill };
            wysiwygTab.Controls.Add(wysiwygPanel);
            TabPage previewTab = new TabPage("プレビュー") { Tag = "preview" };
            previewTab.Controls.Add(BuildPreviewPanel());
            editorTabs.TabPages.Add(blocksTab);
            editorTabs.TabPages.Add(markdownTab);
            editorTabs.TabPages.Add(wysiwygTab);
            editorTabs.TabPages.Add(previewTab);
            editorTabs.Selecting += OnEditorTabSelecting;
            return editorTabs;
        }

        private Control BuildBlockEditor()
        {
            SplitContainer blockSplit = new SplitContainer
            {
                Dock = DockStyle.Fill, SplitterDistance = 300
            };
            Panel leftBlockPanel = new Panel { Dock = DockStyle.Fill };
            blockListBox = new ListBox { Dock = DockStyle.Fill };
            blockListBox.SelectedIndexChanged += OnBlockSelected;
            FlowLayoutPanel blockButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 96, WrapContents = true
            };
            string[] blockTypes =
            {
                "heading", "paragraph", "image", "list", "quote", "table", "button",
                "hr", "faq", "album", "news", "files", "map", "video", "share", "code", "html"
            };
            ComboBox addTypeCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, Width = 130
            };
            foreach (string blockType in blockTypes)
                addTypeCombo.Items.Add(Block.TypeLabel(blockType) + " (" + blockType + ")");
            addTypeCombo.SelectedIndex = 1;
            blockButtons.Controls.Add(addTypeCombo);
            blockButtons.Controls.Add(MakeButton("追加", delegate
            {
                string selectedText = addTypeCombo.SelectedItem.ToString();
                string newType = selectedText.Substring(selectedText.IndexOf('(') + 1).TrimEnd(')');
                AddBlock(newType);
            }));
            blockButtons.Controls.Add(MakeButton("削除", delegate { DeleteBlock(); }));
            blockButtons.Controls.Add(MakeButton("上へ", delegate { MoveBlock(-1); }));
            blockButtons.Controls.Add(MakeButton("下へ", delegate { MoveBlock(1); }));
            blockButtons.Controls.Add(MakeButton("画像を選ぶ", delegate { ChooseBlockImage(); }));
            leftBlockPanel.Controls.Add(blockListBox);
            leftBlockPanel.Controls.Add(blockButtons);
            blockSplit.Panel1.Controls.Add(leftBlockPanel);

            Panel rightBlockPanel = new Panel { Dock = DockStyle.Fill };
            blockTextBox = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = true, Font = new Font("Yu Gothic UI", 11)
            };
            blockTextBox.TextChanged += OnBlockTextChanged;
            Panel subPanel = new Panel { Dock = DockStyle.Bottom, Height = 74 };
            blockSubBox = new TextBox { Dock = DockStyle.Top };
            blockSubBox.TextChanged += OnBlockSubChanged;
            Label subLabel = new Label
            {
                Dock = DockStyle.Top, Height = 30,
                Text = "補助欄: ボタン/リンク先、画像パス、アルバムID、カテゴリ、動画URLなど。" +
                       "見出しレベルや件数は右の数値で指定します。"
            };
            blockLevelBox = new NumericUpDown
            {
                Minimum = 1, Maximum = 50, Value = 2, Width = 60, Dock = DockStyle.Right
            };
            blockLevelBox.ValueChanged += OnBlockLevelChanged;
            subPanel.Controls.Add(blockSubBox);
            subPanel.Controls.Add(subLabel);
            subPanel.Controls.Add(blockLevelBox);
            rightBlockPanel.Controls.Add(blockTextBox);
            rightBlockPanel.Controls.Add(subPanel);
            blockSplit.Panel2.Controls.Add(rightBlockPanel);
            return blockSplit;
        }

        private Panel BuildPreviewPanel()
        {
            previewPanel = new Panel { Dock = DockStyle.Fill };
            FlowLayoutPanel previewBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top, Height = 42, WrapContents = false,
                Padding = new Padding(2)
            };
            widthCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
            widthCombo.Items.AddRange(new object[]
                { "PC (全幅)", "タブレット 768px", "スマホ縦 390px", "スマホ横 844px", "任意幅" });
            widthCombo.SelectedIndex = 0;
            widthCombo.SelectedIndexChanged += delegate { ApplyPreviewWidth(); };
            customWidthBox = new NumericUpDown
            {
                Minimum = 240, Maximum = 2400, Value = 390, Width = 70
            };
            customWidthBox.ValueChanged += delegate { ApplyPreviewWidth(); };
            zoomBox = new NumericUpDown
            {
                Minimum = 25, Maximum = 200, Value = 100, Width = 60
            };
            zoomBox.ValueChanged += delegate { ApplyPreviewZoom(); };
            mobileUaCheck = new CheckBox { Text = "スマホ用UA", AutoSize = true };
            mobileUaCheck.CheckedChanged += delegate { RefreshPreview(); };
            previewBar.Controls.Add(new Label { Text = "表示幅:", AutoSize = true });
            previewBar.Controls.Add(widthCombo);
            previewBar.Controls.Add(customWidthBox);
            previewBar.Controls.Add(new Label { Text = "倍率%:", AutoSize = true });
            previewBar.Controls.Add(zoomBox);
            previewBar.Controls.Add(mobileUaCheck);
            previewBar.Controls.Add(MakeButton("再表示", delegate { RefreshPreview(); }));
            previewBar.Controls.Add(MakeButton("ブラウザで開く", delegate { OpenPreviewInBrowser(); }));
            previewHostPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Gray };
            previewPanel.Controls.Add(previewHostPanel);
            previewPanel.Controls.Add(previewBar);
            return previewPanel;
        }

        private void SetStatus(string statusText)
        {
            statusLabel.Text = statusText;
        }

        // ---------- project open/save ----------

        private void NewProject()
        {
            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog
            {
                Description = "プロジェクトフォルダを作成する場所を選んでください"
            })
            {
                if (folderDialog.ShowDialog() != DialogResult.OK) return;
                string projectName = InputDialog.Show("プロジェクト名", "サイト名を入力してください", "新しいサイト");
                if (projectName == null) return;
                string projectDir = Path.Combine(folderDialog.SelectedPath,
                    TextUtil.Slugify(projectName).Length > 0
                        ? TextUtil.Slugify(projectName) : "corridor-site");
                projectDir = FileUtil.UniquePath(projectDir);
                Project createdProject = ProjectStore.CreateNew(projectDir, projectName);
                OpenProject(createdProject.Root);
                SetStatus("プロジェクトを作成しました: " + createdProject.Root);
            }
        }

        private void OpenProjectDialog()
        {
            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog
            {
                Description = "プロジェクトフォルダ (project.json がある場所) を選んでください"
            })
            {
                if (folderDialog.ShowDialog() != DialogResult.OK) return;
                if (!ProjectStore.IsProjectFolder(folderDialog.SelectedPath))
                {
                    DialogResult createResult = MessageBox.Show(
                        "このフォルダには project.json がありません。ここを新しいプロジェクトとして作成しますか?",
                        "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (createResult != DialogResult.Yes) return;
                    ProjectStore.CreateNew(folderDialog.SelectedPath,
                        Path.GetFileName(folderDialog.SelectedPath));
                }
                OpenProject(folderDialog.SelectedPath);
            }
        }

        private void OpenProject(string projectDir)
        {
            project = ProjectStore.Load(projectDir);
            ProjectStore.RememberProject(projectDir);
            Text = "Corridor CMS - " + project.Settings.Name;
            RefreshTree();
            RefreshTemplateCombo();
            SetStatus("プロジェクトを開きました: " + projectDir);
        }

        private void RefreshTemplateCombo()
        {
            templateCombo.Items.Clear();
            if (project == null) return;
            foreach (string templateName in ProjectStore.TemplateNames(project))
                templateCombo.Items.Add(templateName);
        }

        private void RefreshTree()
        {
            projectTree.BeginUpdate();
            projectTree.Nodes.Clear();
            if (project != null)
            {
                TreeNode pagesNode = new TreeNode("ページ");
                List<PageItem> sortedPages = new List<PageItem>(project.Pages);
                sortedPages.Sort(delegate(PageItem pageA, PageItem pageB)
                {
                    return string.Compare(pageA.Slug, pageB.Slug, StringComparison.Ordinal);
                });
                foreach (PageItem page in sortedPages)
                    pagesNode.Nodes.Add(new TreeNode(
                        page.Title + " (" + page.Slug + ")" + (page.Draft ? " [下書き]" : ""))
                    { Tag = page });
                TreeNode newsNode = new TreeNode("ニュース");
                foreach (NewsItem news in Generator.PublishedNews(project, null))
                    newsNode.Nodes.Add(new TreeNode(news.Date + " " + news.Title) { Tag = news });
                foreach (NewsItem news in project.News)
                    if (news.Draft || news.DateValue() > DateTime.Today)
                        newsNode.Nodes.Add(new TreeNode(
                            news.Date + " " + news.Title + (news.Draft ? " [下書き]" : " [未来]"))
                        { Tag = news });
                TreeNode albumsNode = new TreeNode("フォトアルバム");
                foreach (AlbumItem album in project.Albums)
                    albumsNode.Nodes.Add(new TreeNode(
                        album.Title + " (" + album.Photos.Count + "枚)") { Tag = album });
                TreeNode filesNode = new TreeNode("ファイル (" + project.Files.Count + "件)");
                projectTree.Nodes.Add(pagesNode);
                projectTree.Nodes.Add(newsNode);
                projectTree.Nodes.Add(albumsNode);
                projectTree.Nodes.Add(filesNode);
                projectTree.ExpandAll();
            }
            projectTree.EndUpdate();
        }

        private bool RequireProject()
        {
            if (project != null) return true;
            MessageBox.Show("先にプロジェクトを作成または開いてください。", "Corridor CMS",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void SaveCurrent()
        {
            if (!RequireProject()) return;
            SyncEditorToBlocks();
            ApplyPropertiesToCurrent();
            ProjectStore.Save(project);
            RefreshTree();
            SetStatus("保存しました。");
        }

        private void ApplyPropertiesToCurrent()
        {
            if (currentPage != null)
            {
                currentPage.Title = titleBox.Text;
                currentPage.Slug = slugBox.Text.Trim().Trim('/');
                currentPage.Description = descriptionBox.Text;
                currentPage.Template = templateCombo.SelectedItem != null
                    ? templateCombo.SelectedItem.ToString() : "";
                currentPage.Draft = draftCheck.Checked;
                currentPage.InMenu = menuCheck.Checked;
            }
            else if (currentNews != null)
            {
                currentNews.Title = titleBox.Text;
                currentNews.Slug = slugBox.Text.Trim().Trim('/');
                currentNews.Summary = descriptionBox.Text;
                currentNews.Draft = draftCheck.Checked;
            }
        }

        // ---------- tree selection / CRUD ----------

        private void OnTreeSelect(object sender, TreeViewEventArgs treeArgs)
        {
            if (project == null) return;
            SyncEditorToBlocks();
            ApplyPropertiesToCurrent();
            currentPage = treeArgs.Node.Tag as PageItem;
            currentNews = treeArgs.Node.Tag as NewsItem;
            AlbumItem selectedAlbum = treeArgs.Node.Tag as AlbumItem;
            if (selectedAlbum != null)
            {
                currentBlocks = null;
                ShowAlbumEditor(selectedAlbum);
                return;
            }
            if (currentPage != null)
            {
                currentBlocks = currentPage.Blocks;
                titleBox.Text = currentPage.Title;
                slugBox.Text = currentPage.Slug;
                descriptionBox.Text = currentPage.Description;
                draftCheck.Checked = currentPage.Draft;
                menuCheck.Checked = currentPage.InMenu;
                menuCheck.Enabled = true;
                templateCombo.SelectedItem = currentPage.Template;
            }
            else if (currentNews != null)
            {
                currentBlocks = currentNews.Blocks;
                titleBox.Text = currentNews.Title;
                slugBox.Text = currentNews.Slug;
                descriptionBox.Text = currentNews.Summary;
                draftCheck.Checked = currentNews.Draft;
                menuCheck.Enabled = false;
            }
            else
            {
                currentBlocks = null;
            }
            LoadEditorFromBlocks();
        }

        private void AddPage()
        {
            if (!RequireProject()) return;
            string pageTitle = InputDialog.Show("ページ追加", "ページのタイトル", "新しいページ");
            if (pageTitle == null) return;
            string slugText = TextUtil.Slugify(pageTitle);
            if (slugText.Length == 0)
                slugText = "page-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            PageItem page = new PageItem
            {
                Slug = slugText, Title = pageTitle, InMenu = true,
                MenuOrder = project.Pages.Count,
                Template = project.Settings.DefaultTemplate
            };
            page.Blocks.Add(new Block { Type = "paragraph", Text = "本文を書きます。" });
            project.Pages.Add(page);
            ProjectStore.Save(project);
            RefreshTree();
        }

        private void AddNews()
        {
            if (!RequireProject()) return;
            string newsTitle = InputDialog.Show("ニュース追加", "記事のタイトル", "新しいお知らせ");
            if (newsTitle == null) return;
            string slugText = TextUtil.Slugify(newsTitle);
            if (slugText.Length == 0)
                slugText = "news-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            NewsItem news = new NewsItem { Slug = slugText, Title = newsTitle, Category = "お知らせ" };
            news.Blocks.Add(new Block { Type = "paragraph", Text = "本文を書きます。" });
            project.News.Add(news);
            ProjectStore.Save(project);
            RefreshTree();
        }

        private void AddAlbum()
        {
            if (!RequireProject()) return;
            string albumTitle = InputDialog.Show("アルバム追加", "アルバムのタイトル", "新しいアルバム");
            if (albumTitle == null) return;
            string slugText = TextUtil.Slugify(albumTitle);
            if (slugText.Length == 0)
                slugText = "album-" + DateTime.Now.ToString("yyyyMMddHHmmss");
            AlbumItem album = new AlbumItem { Slug = slugText, Title = albumTitle };
            project.Albums.Add(album);
            ProjectStore.Save(project);
            RefreshTree();
            ShowAlbumEditor(album);
        }

        private void DeleteSelected()
        {
            if (!RequireProject() || projectTree.SelectedNode == null) return;
            object selectedTag = projectTree.SelectedNode.Tag;
            if (selectedTag == null) return;
            DialogResult confirmResult = MessageBox.Show(
                "選択した項目を削除しますか? (履歴スナップショットからは戻せます)",
                "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirmResult != DialogResult.Yes) return;
            HistoryStore.TakeSnapshot(project, "auto", "削除前");
            if (selectedTag is PageItem) project.Pages.Remove((PageItem)selectedTag);
            else if (selectedTag is NewsItem) project.News.Remove((NewsItem)selectedTag);
            else if (selectedTag is AlbumItem) project.Albums.Remove((AlbumItem)selectedTag);
            currentPage = null; currentNews = null; currentBlocks = null;
            ProjectStore.Save(project);
            RefreshTree();
        }

        // ---------- editors ----------

        private void OnEditorTabSelecting(object sender, TabControlCancelEventArgs tabArgs)
        {
            string nextMode = tabArgs.TabPage.Tag.ToString();
            SyncEditorToBlocks();
            currentEditorMode = nextMode;
            LoadEditorFromBlocks();
            if (nextMode == "preview") RefreshPreview();
            if (nextMode == "wysiwyg") LoadWysiwyg();
        }

        private void SyncEditorToBlocks()
        {
            if (currentBlocks == null || loadingEditorFlag) return;
            if (currentEditorMode == "markdown")
            {
                List<Block> parsedBlocks = BlockConvert.MarkdownToBlocks(markdownBox.Text);
                currentBlocks.Clear();
                currentBlocks.AddRange(parsedBlocks);
            }
            else if (currentEditorMode == "wysiwyg")
            {
                SyncWysiwygToBlocks();
            }
            // blocks mode edits in place
        }

        private void LoadEditorFromBlocks()
        {
            loadingEditorFlag = true;
            try
            {
                RefreshBlockList();
                markdownBox.Text = currentBlocks != null
                    ? BlockConvert.BlocksToMarkdown(currentBlocks) : "";
            }
            finally { loadingEditorFlag = false; }
        }

        private void RefreshBlockList()
        {
            int selectedIndex = blockListBox.SelectedIndex;
            blockListBox.Items.Clear();
            if (currentBlocks != null)
                foreach (Block block in currentBlocks)
                    blockListBox.Items.Add(block.SummaryText());
            if (selectedIndex >= 0 && selectedIndex < blockListBox.Items.Count)
                blockListBox.SelectedIndex = selectedIndex;
            else if (blockListBox.Items.Count > 0)
                blockListBox.SelectedIndex = 0;
        }

        private Block SelectedBlock()
        {
            if (currentBlocks == null) return null;
            int selectedIndex = blockListBox.SelectedIndex;
            if (selectedIndex < 0 || selectedIndex >= currentBlocks.Count) return null;
            return currentBlocks[selectedIndex];
        }

        private void OnBlockSelected(object sender, EventArgs eventArgs)
        {
            Block block = SelectedBlock();
            loadingEditorFlag = true;
            try
            {
                if (block == null)
                {
                    blockTextBox.Text = ""; blockSubBox.Text = "";
                    return;
                }
                if (block.Type == "list" || block.Type == "faq")
                    blockTextBox.Text = block.Type == "faq"
                        ? block.Text + "\r\n---\r\n" + (block.Items.Count > 0 ? block.Items[0] : "")
                        : string.Join("\r\n", block.Items.ToArray());
                else if (block.Type == "table")
                    blockTextBox.Text = TableToTsv(block);
                else
                    blockTextBox.Text = block.Text ?? "";
                blockSubBox.Text = BlockSubValue(block);
                blockLevelBox.Value = block.Type == "heading"
                    ? Math.Max(1, Math.Min(6, block.Level))
                    : Math.Max(1, Math.Min(50, block.Count));
            }
            finally { loadingEditorFlag = false; }
        }

        private string BlockSubValue(Block block)
        {
            switch (block.Type)
            {
                case "button": return block.Href;
                case "image": return block.Src + " | " + block.Alt + " | " + block.Caption;
                case "album": return block.RefId;
                case "news": return block.RefId;
                case "files": return block.RefId;
                case "video": return block.Src;
                default: return block.Href ?? "";
            }
        }

        private string TableToTsv(Block tableBlock)
        {
            StringBuilder tsvBuilder = new StringBuilder();
            foreach (List<string> rowCells in tableBlock.Rows)
                tsvBuilder.Append(string.Join("\t", rowCells.ToArray())).Append("\r\n");
            return tsvBuilder.ToString();
        }

        private void OnBlockTextChanged(object sender, EventArgs eventArgs)
        {
            if (loadingEditorFlag) return;
            Block block = SelectedBlock();
            if (block == null) return;
            string editedText = blockTextBox.Text;
            if (block.Type == "list")
            {
                block.Items.Clear();
                foreach (string itemLine in editedText.Replace("\r\n", "\n").Split('\n'))
                    if (itemLine.Trim().Length > 0) block.Items.Add(itemLine.Trim());
            }
            else if (block.Type == "faq")
            {
                string[] faqParts = editedText.Split(new string[] { "\r\n---\r\n", "\n---\n" },
                    StringSplitOptions.None);
                block.Text = faqParts[0].Trim();
                block.Items.Clear();
                block.Items.Add(faqParts.Length > 1 ? faqParts[1].Trim() : "");
            }
            else if (block.Type == "table")
            {
                Block parsedTable = BlockConvert.CsvToTable(editedText);
                block.Rows = parsedTable.Rows;
                block.HeaderRow = true;
            }
            else block.Text = editedText;
            int selectedIndex = blockListBox.SelectedIndex;
            if (selectedIndex >= 0)
                blockListBox.Items[selectedIndex] = block.SummaryText();
        }

        private void OnBlockSubChanged(object sender, EventArgs eventArgs)
        {
            if (loadingEditorFlag) return;
            Block block = SelectedBlock();
            if (block == null) return;
            string subText = blockSubBox.Text;
            switch (block.Type)
            {
                case "button": block.Href = subText; break;
                case "image":
                    {
                        string[] imageParts = subText.Split('|');
                        block.Src = imageParts[0].Trim();
                        block.Alt = imageParts.Length > 1 ? imageParts[1].Trim() : "";
                        block.Caption = imageParts.Length > 2 ? imageParts[2].Trim() : "";
                        break;
                    }
                case "album":
                case "news":
                case "files": block.RefId = subText.Trim(); break;
                case "video": block.Src = subText.Trim(); break;
                default: block.Href = subText; break;
            }
        }

        private void OnBlockLevelChanged(object sender, EventArgs eventArgs)
        {
            if (loadingEditorFlag) return;
            Block block = SelectedBlock();
            if (block == null) return;
            if (block.Type == "heading") block.Level = (int)blockLevelBox.Value;
            else block.Count = (int)blockLevelBox.Value;
        }

        private void AddBlock(string blockType)
        {
            if (currentBlocks == null)
            {
                MessageBox.Show("先にページかニュースを選んでください。", "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Block newBlock = new Block { Type = blockType };
            if (blockType == "heading") { newBlock.Level = 2; newBlock.Text = "見出し"; }
            if (blockType == "paragraph") newBlock.Text = "本文を書きます。";
            if (blockType == "list") newBlock.Items.Add("項目");
            if (blockType == "table")
            {
                newBlock.HeaderRow = true;
                newBlock.Rows.Add(new List<string> { "項目", "内容" });
                newBlock.Rows.Add(new List<string> { "", "" });
            }
            if (blockType == "button") { newBlock.Text = "詳しく見る"; newBlock.Href = "#"; }
            if (blockType == "faq") { newBlock.Text = "質問"; newBlock.Items.Add("回答"); }
            int insertIndex = blockListBox.SelectedIndex + 1;
            if (insertIndex <= 0 || insertIndex > currentBlocks.Count)
                insertIndex = currentBlocks.Count;
            currentBlocks.Insert(insertIndex, newBlock);
            RefreshBlockList();
            blockListBox.SelectedIndex = insertIndex;
        }

        private void DeleteBlock()
        {
            Block block = SelectedBlock();
            if (block == null) return;
            currentBlocks.Remove(block);
            RefreshBlockList();
        }

        private void MoveBlock(int direction)
        {
            int selectedIndex = blockListBox.SelectedIndex;
            int targetIndex = selectedIndex + direction;
            if (currentBlocks == null || selectedIndex < 0
                || targetIndex < 0 || targetIndex >= currentBlocks.Count) return;
            Block movingBlock = currentBlocks[selectedIndex];
            currentBlocks.RemoveAt(selectedIndex);
            currentBlocks.Insert(targetIndex, movingBlock);
            RefreshBlockList();
            blockListBox.SelectedIndex = targetIndex;
        }

        private void ChooseBlockImage()
        {
            Block block = SelectedBlock();
            if (block == null || project == null) return;
            using (OpenFileDialog fileDialog = new OpenFileDialog
            {
                Filter = "画像|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.svg;*.webp"
            })
            {
                if (fileDialog.ShowDialog() != DialogResult.OK) return;
                string importedPath = ImageUtil.ImportImage(project, fileDialog.FileName);
                if (block.Type != "image") block.Type = "image";
                block.Src = importedPath;
                if (string.IsNullOrEmpty(block.Alt))
                    block.Alt = Path.GetFileNameWithoutExtension(fileDialog.FileName);
                OnBlockSelected(this, EventArgs.Empty);
                RefreshBlockList();
            }
        }

        // ---------- paste ----------

        private void PasteRich(bool excelMode)
        {
            if (currentBlocks == null || project == null)
            {
                MessageBox.Show("先にページかニュースを選んでください。", "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SyncEditorToBlocks();
            string clipboardHtml = ClipboardHtml();
            List<Block> pastedBlocks;
            if (!string.IsNullOrEmpty(clipboardHtml))
            {
                pastedBlocks = BlockConvert.HtmlToBlocks(clipboardHtml,
                    delegate(string imageSrc) { return MapPastedImage(imageSrc); });
            }
            else if (Clipboard.ContainsImage())
            {
                using (Image clipboardImage = Clipboard.GetImage())
                using (MemoryStream imageStream = new MemoryStream())
                {
                    clipboardImage.Save(imageStream, System.Drawing.Imaging.ImageFormat.Png);
                    string importedPath = ImageUtil.ImportImageBytes(project,
                        imageStream.ToArray(), ".png");
                    pastedBlocks = new List<Block>
                    {
                        new Block { Type = "image", Src = importedPath, Alt = "" }
                    };
                }
            }
            else if (Clipboard.ContainsText())
            {
                string clipboardText = Clipboard.GetText();
                if (excelMode || clipboardText.Contains("\t"))
                    pastedBlocks = new List<Block> { BlockConvert.CsvToTable(clipboardText) };
                else
                    pastedBlocks = new List<Block>
                    {
                        new Block { Type = "paragraph", Text = clipboardText }
                    };
            }
            else
            {
                MessageBox.Show("貼り付けできる内容がクリップボードにありません。", "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            int insertIndex = blockListBox.SelectedIndex + 1;
            if (insertIndex <= 0 || insertIndex > currentBlocks.Count)
                insertIndex = currentBlocks.Count;
            currentBlocks.InsertRange(insertIndex, pastedBlocks);
            currentEditorMode = "blocks";
            editorTabs.SelectedIndex = 0;
            LoadEditorFromBlocks();
            SetStatus((excelMode ? "Excel" : "Word") + "から " + pastedBlocks.Count
                + " ブロックを貼り付けました。書式はサイトのCSSに合わせて整理しています。");
        }

        private string MapPastedImage(string imageSrc)
        {
            if (string.IsNullOrEmpty(imageSrc)) return imageSrc;
            if (imageSrc.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
            {
                int commaIndex = imageSrc.IndexOf(',');
                if (commaIndex < 0) return "";
                try
                {
                    byte[] imageBytes = Convert.FromBase64String(imageSrc.Substring(commaIndex + 1));
                    string extensionText = imageSrc.Contains("png") ? ".png" : ".jpg";
                    return ImageUtil.ImportImageBytes(project, imageBytes, extensionText);
                }
                catch { return ""; }
            }
            if (imageSrc.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
            {
                string localPath = Uri.UnescapeDataString(imageSrc.Substring("file:///".Length));
                if (File.Exists(localPath) && ImageUtil.IsRasterImage(localPath))
                    return ImageUtil.ImportImage(project, localPath);
            }
            return imageSrc;
        }

        private string ClipboardHtml()
        {
            try
            {
                if (!Clipboard.ContainsData(DataFormats.Html)) return null;
                string rawHtml = Clipboard.GetData(DataFormats.Html) as string;
                if (string.IsNullOrEmpty(rawHtml)) return null;
                int fragmentStart = rawHtml.IndexOf("<!--StartFragment-->", StringComparison.Ordinal);
                int fragmentEnd = rawHtml.IndexOf("<!--EndFragment-->", StringComparison.Ordinal);
                if (fragmentStart >= 0 && fragmentEnd > fragmentStart)
                    return rawHtml.Substring(fragmentStart + "<!--StartFragment-->".Length,
                        fragmentEnd - fragmentStart - "<!--StartFragment-->".Length);
                int htmlStart = rawHtml.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
                return htmlStart >= 0 ? rawHtml.Substring(htmlStart) : rawHtml;
            }
            catch { return null; }
        }

        private void PastePlain()
        {
            if (currentBlocks == null) return;
            if (!Clipboard.ContainsText()) return;
            SyncEditorToBlocks();
            currentBlocks.Add(new Block { Type = "paragraph", Text = Clipboard.GetText() });
            LoadEditorFromBlocks();
        }

        private void ImportCsvTable()
        {
            if (currentBlocks == null) return;
            using (OpenFileDialog fileDialog = new OpenFileDialog
            {
                Filter = "CSV/TSV|*.csv;*.tsv;*.txt"
            })
            {
                if (fileDialog.ShowDialog() != DialogResult.OK) return;
                string csvText = FileUtil.ReadTextSmart(fileDialog.FileName);
                SyncEditorToBlocks();
                currentBlocks.Add(BlockConvert.CsvToTable(csvText));
                LoadEditorFromBlocks();
                SetStatus("CSVを表ブロックとして取り込みました。");
            }
        }

        // ---------- preview / WYSIWYG ----------

        private string BuildPreviewHtml(bool editableFlag)
        {
            if (project == null) return "<p>プロジェクトが開かれていません。</p>";
            ApplyPropertiesToCurrent();
            string pageTitle = titleBox.Text;
            string outputPath = currentNews != null
                ? Generator.NewsOutputPath(currentNews)
                : Generator.PageOutputPath(currentPage != null ? currentPage.Slug : "index");
            RenderContext context = new RenderContext
            {
                Project = project,
                // Preview file lives in output/_preview; <base> below maps
                // root-relative links back to the output root.
                PageDir = "",
                PageTitle = pageTitle,
                PageUrlPath = outputPath
            };
            string contentHtml;
            if (editableFlag && currentBlocks != null)
                contentHtml = EditableBlocksHtml(currentBlocks, context);
            else if (currentBlocks != null)
                contentHtml = Generator.RenderBlocks(project, currentBlocks, context);
            else
                contentHtml = "<p>ページかニュースを選んでください。</p>";
            string templateName = currentPage != null ? currentPage.Template : "";
            string fullHtml = Generator.ApplyTemplate(project, templateName, context,
                pageTitle, descriptionBox.Text, contentHtml, "");
            int headIndex = fullHtml.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
            if (headIndex >= 0)
                fullHtml = fullHtml.Insert(headIndex + "<head>".Length,
                    "\n<base href=\"../\">");
            return fullHtml;
        }

        private string EditableBlocksHtml(List<Block> blocks, RenderContext context)
        {
            StringBuilder editableBuilder = new StringBuilder();
            editableBuilder.Append("<div id=\"corridor-editable\" contenteditable=\"true\">");
            foreach (Block block in blocks)
            {
                bool lockedBlock = block.Type == "html" || block.Type == "album"
                    || block.Type == "news" || block.Type == "files" || block.Type == "map"
                    || block.Type == "video" || block.Type == "share";
                if (lockedBlock)
                {
                    editableBuilder.Append("<div contenteditable=\"false\" data-corridor-block=\"")
                        .Append(TextUtil.Esc(block.Type))
                        .Append("\" data-ref=\"").Append(TextUtil.Esc(block.RefId))
                        .Append("\" data-href=\"").Append(TextUtil.Esc(block.Href))
                        .Append("\" data-src=\"").Append(TextUtil.Esc(block.Src))
                        .Append("\" data-count=\"").Append(block.Count)
                        .Append("\" data-text=\"").Append(TextUtil.Esc(block.Text))
                        .Append("\" data-raw=\"").Append(TextUtil.Esc(block.Text))
                        .Append("\" style=\"border:1px dashed #999;padding:8px;margin:8px 0\">")
                        .Append(Block.TypeLabel(block.Type))
                        .Append(" (見たまま編集では固定枠です。ブロック式で編集してください)")
                        .Append("</div>");
                }
                else
                {
                    editableBuilder.Append(Generator.RenderBlock(project, block, context));
                }
            }
            editableBuilder.Append("</div>");
            editableBuilder.Append("<div style=\"position:sticky;bottom:0;background:#fff;"
                + "border-top:1px solid #ccc;padding:6px\">"
                + "<button onclick=\"document.execCommand('bold')\">太字</button> "
                + "<button onclick=\"document.execCommand('italic')\">斜体</button> "
                + "<button onclick=\"document.execCommand('insertUnorderedList')\">箇条書き</button> "
                + "<button onclick=\"document.execCommand('formatBlock',false,'h2')\">見出し</button> "
                + "<button onclick=\"document.execCommand('formatBlock',false,'p')\">本文</button>"
                + "</div>");
            return editableBuilder.ToString();
        }

        private string WritePreviewFile(bool editableFlag)
        {
            Generator.CopyAssetsForPreview(project);
            string previewDir = Path.Combine(project.OutputDir, "_preview");
            FileUtil.EnsureDir(previewDir);
            string previewPath = Path.Combine(previewDir, "preview.html");
            FileUtil.WriteText(previewPath, BuildPreviewHtml(editableFlag));
            return previewPath;
        }

        private void RefreshPreview()
        {
            if (project == null) return;
            SyncEditorToBlocks();
            try
            {
                string previewPath = WritePreviewFile(false);
#if WEBVIEW2
                EnsurePreviewView();
                if (previewView != null)
                {
                    // Initialization is asynchronous. EnsurePreviewView calls
                    // RefreshPreview again once ready, so do not replace the
                    // initializing control with the fallback note here.
                    if (previewReadyFlag)
                    {
                        ApplyPreviewWidth();
                        previewView.CoreWebView2.Navigate(new Uri(previewPath).AbsoluteUri);
                    }
                    return;
                }
#endif
                ShowExternalPreviewNote(previewPath);
            }
            catch (Exception previewEx)
            {
                SetStatus("プレビュー生成エラー: " + previewEx.Message);
            }
        }

        private void ShowExternalPreviewNote(string previewPath)
        {
            previewHostPanel.Controls.Clear();
            Label noteLabel = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Text = "WebView2が使えないため、アプリ内プレビューは表示できません。\n"
                    + (string.IsNullOrEmpty(webViewErrorText) ? "" : "理由: " + webViewErrorText + "\n")
                    + "「ブラウザで開く」ボタンで既定のブラウザに表示します。\n" + previewPath
            };
            previewHostPanel.Controls.Add(noteLabel);
        }

        private void OpenPreviewInBrowser()
        {
            if (project == null) return;
            SyncEditorToBlocks();
            string previewPath = WritePreviewFile(false);
            System.Diagnostics.Process.Start(previewPath);
        }

        private void ApplyPreviewWidth()
        {
#if WEBVIEW2
            if (previewView == null) return;
            int targetWidth = 0;
            switch (widthCombo.SelectedIndex)
            {
                case 1: targetWidth = 768; break;
                case 2: targetWidth = 390; break;
                case 3: targetWidth = 844; break;
                case 4: targetWidth = (int)customWidthBox.Value; break;
            }
            if (targetWidth <= 0)
            {
                previewView.Dock = DockStyle.Fill;
            }
            else
            {
                previewView.Dock = DockStyle.None;
                previewView.Width = Math.Min(targetWidth, previewHostPanel.Width);
                previewView.Height = previewHostPanel.Height;
                previewView.Left = Math.Max(0, (previewHostPanel.Width - previewView.Width) / 2);
                previewView.Top = 0;
                previewView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom;
            }
#endif
        }

        private void ApplyPreviewZoom()
        {
#if WEBVIEW2
            if (previewView != null && previewReadyFlag)
                previewView.ZoomFactor = (double)zoomBox.Value / 100.0;
#endif
        }

#if WEBVIEW2
        private async void EnsurePreviewView()
        {
            if (previewView != null) return;
            try
            {
                previewView = new WebView2 { Dock = DockStyle.Fill };
                previewHostPanel.Controls.Clear();
                previewHostPanel.Controls.Add(previewView);
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                    null, WebViewUserDataDir(), null);
                await previewView.EnsureCoreWebView2Async(environment);
                previewReadyFlag = true;
                ApplyUserAgent(previewView);
                RefreshPreview();
            }
            catch (Exception webViewEx)
            {
                Logger.Write("WebView2 preview unavailable: " + webViewEx.ToString());
                webViewErrorText = webViewEx.Message;
                if (previewView != null) previewView.Dispose();
                previewView = null;
                previewReadyFlag = false;
                if (project != null)
                    ShowExternalPreviewNote(Path.Combine(project.OutputDir, "_preview", "preview.html"));
            }
        }

        private async void EnsureWysiwygView()
        {
            if (wysiwygView != null) return;
            try
            {
                wysiwygView = new WebView2 { Dock = DockStyle.Fill };
                wysiwygPanel.Controls.Clear();
                wysiwygPanel.Controls.Add(wysiwygView);
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                    null, WebViewUserDataDir(), null);
                await wysiwygView.EnsureCoreWebView2Async(environment);
                wysiwygReadyFlag = true;
                LoadWysiwyg();
            }
            catch (Exception webViewEx)
            {
                Logger.Write("WebView2 WYSIWYG unavailable: " + webViewEx.ToString());
                webViewErrorText = webViewEx.Message;
                if (wysiwygView != null) wysiwygView.Dispose();
                wysiwygView = null;
                wysiwygReadyFlag = false;
                ShowWysiwygUnavailable();
            }
        }

        private string WebViewUserDataDir()
        {
            string dataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CorridorCms", "WebView2");
            FileUtil.EnsureDir(dataDir);
            return dataDir;
        }

        private void ApplyUserAgent(WebView2 webView)
        {
            try
            {
                if (webView.CoreWebView2 == null) return;
                webView.CoreWebView2.Settings.UserAgent = mobileUaCheck.Checked
                    ? "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 "
                      + "(KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36"
                    : null;
            }
            catch { }
        }
#endif

        private void ShowWysiwygUnavailable()
        {
            wysiwygPanel.Controls.Clear();
            Label noteLabel = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Text = "WebView2が使えないため、見たまま編集は表示できません。\n"
                    + "ブロック式かMarkdown式で編集し、プレビューはブラウザで確認してください。"
            };
            wysiwygPanel.Controls.Add(noteLabel);
        }

        private void LoadWysiwyg()
        {
            if (project == null) return;
#if WEBVIEW2
            EnsureWysiwygView();
            if (wysiwygView != null && wysiwygReadyFlag)
            {
                string previewPath = WritePreviewFile(true);
                wysiwygView.CoreWebView2.Navigate(new Uri(previewPath).AbsoluteUri);
                return;
            }
            if (wysiwygView == null) ShowWysiwygUnavailable();
#else
            ShowWysiwygUnavailable();
#endif
        }

        private void SyncWysiwygToBlocks()
        {
#if WEBVIEW2
            if (wysiwygView == null || !wysiwygReadyFlag || currentBlocks == null) return;
            try
            {
                System.Threading.Tasks.Task<string> scriptTask =
                    wysiwygView.CoreWebView2.ExecuteScriptAsync(
                        "document.getElementById('corridor-editable') ? "
                        + "document.getElementById('corridor-editable').innerHTML : ''");
                // Pump messages briefly; editing sync is user-initiated.
                DateTime deadlineTime = DateTime.Now.AddSeconds(5);
                while (!scriptTask.IsCompleted && DateTime.Now < deadlineTime)
                    Application.DoEvents();
                if (!scriptTask.IsCompleted) return;
                string jsonResult = scriptTask.Result;
                string innerHtml = JsonUtil.Deserialize<string>(jsonResult);
                if (string.IsNullOrEmpty(innerHtml)) return;
                List<Block> parsedBlocks = BlockConvert.HtmlToBlocks(innerHtml,
                    delegate(string imageSrc) { return MapWysiwygImage(imageSrc); });
                if (parsedBlocks.Count > 0)
                {
                    currentBlocks.Clear();
                    currentBlocks.AddRange(parsedBlocks);
                }
            }
            catch (Exception syncEx)
            {
                Logger.Write("WYSIWYG sync failed: " + syncEx.Message);
            }
#endif
        }

        private string MapWysiwygImage(string imageSrc)
        {
            if (string.IsNullOrEmpty(imageSrc)) return imageSrc;
            int assetsIndex = imageSrc.IndexOf("/assets/", StringComparison.OrdinalIgnoreCase);
            if (assetsIndex >= 0)
                return Uri.UnescapeDataString(imageSrc.Substring(assetsIndex + 1));
            return imageSrc;
        }

        // Rendered fetch for URL import (WebView2). Returns null when
        // WebView2 is unavailable so the caller can fall back.
        public string RenderedFetch(string urlText)
        {
#if WEBVIEW2
            EnsurePreviewView();
            if (previewView == null || !previewReadyFlag) return null;
            try
            {
                bool navigationDone = false;
                EventHandler<CoreWebView2NavigationCompletedEventArgs> handler = null;
                handler = delegate { navigationDone = true; };
                previewView.CoreWebView2.NavigationCompleted += handler;
                previewView.CoreWebView2.Navigate(urlText);
                DateTime deadlineTime = DateTime.Now.AddSeconds(30);
                while (!navigationDone && DateTime.Now < deadlineTime)
                    Application.DoEvents();
                previewView.CoreWebView2.NavigationCompleted -= handler;
                // Let late scripts settle, bounded.
                DateTime settleDeadline = DateTime.Now.AddSeconds(2);
                while (DateTime.Now < settleDeadline) Application.DoEvents();
                System.Threading.Tasks.Task<string> scriptTask =
                    previewView.CoreWebView2.ExecuteScriptAsync(
                        "document.documentElement.outerHTML");
                DateTime scriptDeadline = DateTime.Now.AddSeconds(10);
                while (!scriptTask.IsCompleted && DateTime.Now < scriptDeadline)
                    Application.DoEvents();
                if (!scriptTask.IsCompleted) return null;
                return JsonUtil.Deserialize<string>(scriptTask.Result);
            }
            catch (Exception renderEx)
            {
                Logger.Write("Rendered fetch failed: " + renderEx.Message);
                return null;
            }
#else
            return null;
#endif
        }

        // ---------- generate / checks / upload / history ----------

        private GenerateResult GenerateSite(bool showReportFlag)
        {
            if (!RequireProject()) return null;
            SaveCurrent();
            HistoryStore.TakeSnapshot(project, "auto", "生成前");
            GenerateResult result = Generator.Generate(project);
            HistoryStore.TakeSnapshot(project, "auto", "生成後");
            StringBuilder reportBuilder = new StringBuilder();
            reportBuilder.AppendLine("生成しました: " + result.PageCount + " ページ");
            reportBuilder.AppendLine("出力フォルダ: " + project.OutputDir);
            foreach (string noticeText in result.Notices)
                reportBuilder.AppendLine("注意: " + noticeText);
            if (showReportFlag)
                TextReportForm.ShowReport(this, "生成結果", reportBuilder.ToString());
            SetStatus("生成しました (" + result.PageCount + " ページ)。");
            return result;
        }

        private void RunChecks()
        {
            if (!RequireProject()) return;
            GenerateSite(false);
            List<string> problemList = Generator.RunChecks(project);
            StringBuilder reportBuilder = new StringBuilder();
            if (problemList.Count == 0)
                reportBuilder.AppendLine("問題は見つかりませんでした。");
            else
                foreach (string problemText in problemList)
                    reportBuilder.AppendLine("- " + problemText);
            TextReportForm.ShowReport(this, "生成前チェック (" + problemList.Count + "件)",
                reportBuilder.ToString());
        }

        private void CheckExternalLinks()
        {
            if (!RequireProject()) return;
            GenerateSite(false);
            SetStatus("外部リンクを確認しています (間隔を空けて取得します)…");
            List<string> reportLines = Importer.CheckExternalLinks(project, 3,
                delegate(string progressText) { SetStatus(progressText); Application.DoEvents(); });
            TextReportForm.ShowReport(this, "外部リンク確認",
                reportLines.Count == 0 ? "外部リンクはありませんでした。"
                    : string.Join("\r\n", reportLines.ToArray()));
            SetStatus("外部リンク確認が終わりました。");
        }

        private void LaunchUploadProgram()
        {
            if (!RequireProject()) return;
            if (string.IsNullOrEmpty(project.Settings.UploadProgram)
                || !File.Exists(project.Settings.UploadProgram))
            {
                using (OpenFileDialog fileDialog = new OpenFileDialog
                {
                    Filter = "実行ファイル|*.exe",
                    Title = "アップロード用ソフト (WinSCPなど) を選んでください"
                })
                {
                    if (fileDialog.ShowDialog() != DialogResult.OK) return;
                    project.Settings.UploadProgram = fileDialog.FileName;
                    if (string.IsNullOrEmpty(project.Settings.WinScpPath)
                        && fileDialog.FileName.IndexOf("WinSCP", StringComparison.OrdinalIgnoreCase) >= 0)
                        project.Settings.WinScpPath = fileDialog.FileName;
                    ProjectStore.Save(project);
                }
            }
            try
            {
                UploadUtil.LaunchUploadProgram(project);
                SetStatus("アップロード用ソフトを起動しました。");
            }
            catch (Exception launchEx)
            {
                MessageBox.Show("起動できませんでした: " + launchEx.Message, "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void WinScpUpload(bool previewOnlyFlag)
        {
            if (!RequireProject()) return;
            GenerateSite(false);
            SnapshotInfo snapshot = HistoryStore.TakeSnapshot(project, "auto",
                previewOnlyFlag ? "差分確認前" : "アップロード前");
            SetStatus(previewOnlyFlag ? "WinSCPで差分を確認しています…" : "WinSCPでアップロードしています…");
            UploadUtil.WinScpResult syncResult = UploadUtil.RunWinScpSync(project, previewOnlyFlag);
            if (!previewOnlyFlag)
            {
                HistoryStore.MarkUploaded(project, snapshot.Id,
                    project.Settings.WinScpSession + " " + project.Settings.RemotePath,
                    syncResult.Success);
            }
            TextReportForm.ShowReport(this,
                previewOnlyFlag ? "WinSCP差分確認" : "WinSCPアップロード結果",
                (syncResult.Success ? "成功しました。\r\n" : "失敗または未完了です。\r\n")
                + (project.Settings.DeleteSync
                    ? "注意: 削除同期が有効です。\r\n" : "削除同期は無効です。\r\n")
                + syncResult.Log);
            SetStatus(syncResult.Success ? "WinSCP処理が終わりました。" : "WinSCP処理に問題があります。");
        }

        private void ShowHistory()
        {
            if (!RequireProject()) return;
            using (HistoryForm historyForm = new HistoryForm(project, this))
                historyForm.ShowDialog(this);
            project = ProjectStore.Load(project.Root);
            RefreshTree();
            RefreshTemplateCombo();
        }

        private void ShowSettings()
        {
            if (!RequireProject()) return;
            using (SettingsForm settingsForm = new SettingsForm(project))
            {
                if (settingsForm.ShowDialog(this) == DialogResult.OK)
                {
                    ProjectStore.Save(project);
                    RefreshTemplateCombo();
                    SetStatus("プロジェクト設定を保存しました。");
                }
            }
        }

        private void ShowAlbumEditor(AlbumItem album)
        {
            using (AlbumForm albumForm = new AlbumForm(project, album))
                albumForm.ShowDialog(this);
            ProjectStore.Save(project);
            RefreshTree();
        }

        private void ShowFiles()
        {
            if (!RequireProject()) return;
            using (FilesForm filesForm = new FilesForm(project))
                filesForm.ShowDialog(this);
            ProjectStore.Save(project);
            RefreshTree();
        }

        private void ImportFromFolder()
        {
            if (!RequireProject()) return;
            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog
            {
                Description = "取り込むフォルダを選んでください"
            })
            {
                if (folderDialog.ShowDialog() != DialogResult.OK) return;
                List<ImportCandidate> candidateList = Importer.ScanFolder(folderDialog.SelectedPath);
                using (ImportForm importForm = new ImportForm(candidateList,
                    "フォルダ取り込み: " + folderDialog.SelectedPath))
                {
                    if (importForm.ShowDialog(this) != DialogResult.OK) return;
                    HistoryStore.TakeSnapshot(project, "auto", "取り込み前");
                    List<string> reportLines = Importer.ApplyImport(project,
                        importForm.Candidates, folderDialog.SelectedPath);
                    RefreshTree();
                    RefreshTemplateCombo();
                    TextReportForm.ShowReport(this, "取り込み結果",
                        string.Join("\r\n", reportLines.ToArray()));
                }
            }
        }

        private void ImportFromUrl()
        {
            if (!RequireProject()) return;
            using (UrlImportForm urlForm = new UrlImportForm(project, this))
            {
                if (urlForm.ShowDialog(this) != DialogResult.OK) return;
                HistoryStore.TakeSnapshot(project, "auto", "URL取り込み前");
                List<string> reportLines = Importer.ApplyImport(project, urlForm.Candidates, null);
                RefreshTree();
                RefreshTemplateCombo();
                TextReportForm.ShowReport(this, "URL取り込み結果",
                    string.Join("\r\n", reportLines.ToArray()));
            }
        }

        private void ExtractCommonTemplateDialog()
        {
            if (!RequireProject()) return;
            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog
            {
                Description = "共通部分を検出する既存ページのフォルダを選んでください"
            })
            {
                if (folderDialog.ShowDialog() != DialogResult.OK) return;
                Dictionary<string, string> htmlBySource = new Dictionary<string, string>();
                foreach (string htmlFile in Directory.GetFiles(folderDialog.SelectedPath, "*.html",
                             SearchOption.AllDirectories))
                {
                    if (htmlBySource.Count >= 50) break;
                    htmlBySource[htmlFile] = FileUtil.ReadTextSmart(htmlFile);
                }
                if (htmlBySource.Count == 0)
                {
                    MessageBox.Show("HTMLファイルが見つかりませんでした。", "Corridor CMS",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                HashSet<string> includeTags = new HashSet<string>
                    { "header", "nav", "footer", "aside" };
                Importer.CommonTemplateResult commonResult =
                    Importer.ExtractCommonTemplate(htmlBySource, includeTags);
                StringBuilder reportBuilder = new StringBuilder();
                reportBuilder.AppendLine("検出した共通部分:");
                if (commonResult.CommonParts.Count == 0)
                    reportBuilder.AppendLine("- なし (ページ数が少ないか、共通部分が見つかりませんでした)");
                foreach (string partText in commonResult.CommonParts)
                    reportBuilder.AppendLine("- " + partText);
                reportBuilder.AppendLine();
                reportBuilder.AppendLine("この内容でテンプレートとして保存しますか?");
                DialogResult confirmResult = MessageBox.Show(reportBuilder.ToString(),
                    "共通部分のテンプレート化", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (confirmResult != DialogResult.Yes) return;
                string templateName = InputDialog.Show("テンプレート名", "保存する名前", "imported");
                if (templateName == null) return;
                string safeName = TextUtil.Slugify(templateName);
                if (safeName.Length == 0) safeName = "imported";
                string templatePath = FileUtil.UniquePath(
                    Path.Combine(project.TemplatesDir, safeName + ".html"));
                FileUtil.WriteText(templatePath, commonResult.TemplateHtml);
                RefreshTemplateCombo();
                SetStatus("テンプレートを保存しました: " + Path.GetFileName(templatePath));
            }
        }

        private void ExportZip()
        {
            if (!RequireProject()) return;
            SaveCurrent();
            using (SaveFileDialog fileDialog = new SaveFileDialog
            {
                Filter = "zip|*.zip",
                FileName = TextUtil.Slugify(project.Settings.Name) + ".zip"
            })
            {
                if (fileDialog.ShowDialog() != DialogResult.OK) return;
                UploadUtil.ExportZip(project, fileDialog.FileName);
                SetStatus("zipに書き出しました: " + fileDialog.FileName);
            }
        }

        private void ImportZip()
        {
            using (OpenFileDialog fileDialog = new OpenFileDialog { Filter = "zip|*.zip" })
            {
                if (fileDialog.ShowDialog() != DialogResult.OK) return;
                using (FolderBrowserDialog folderDialog = new FolderBrowserDialog
                {
                    Description = "展開先フォルダを選んでください"
                })
                {
                    if (folderDialog.ShowDialog() != DialogResult.OK) return;
                    string destDir = FileUtil.UniquePath(Path.Combine(folderDialog.SelectedPath,
                        Path.GetFileNameWithoutExtension(fileDialog.FileName)));
                    UploadUtil.ImportZip(fileDialog.FileName, destDir);
                    if (ProjectStore.IsProjectFolder(destDir)) OpenProject(destDir);
                    else MessageBox.Show("展開しましたが project.json が見つかりません: " + destDir,
                        "Corridor CMS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
