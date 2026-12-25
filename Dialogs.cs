// Dialogs: settings, import confirmation, URL import, history,
// album editor, file manager, and small helpers.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace CorridorCms
{
    internal static class InputDialog
    {
        public static string Show(string titleText, string promptText, string defaultText)
        {
            using (AppForm dialogForm = new AppForm
            {
                Text = titleText, Width = 420, Height = 160,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false
            })
            {
                Label promptLabel = new Label
                {
                    Text = promptText, Dock = DockStyle.Top, Height = 24
                };
                TextBox inputBox = new TextBox { Text = defaultText, Dock = DockStyle.Top };
                FlowLayoutPanel buttonPanel = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom, Height = 40,
                    FlowDirection = FlowDirection.RightToLeft
                };
                Button okButton = new Button { Text = "OK", DialogResult = DialogResult.OK };
                Button cancelButton = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel };
                buttonPanel.Controls.Add(okButton);
                buttonPanel.Controls.Add(cancelButton);
                dialogForm.Controls.Add(inputBox);
                dialogForm.Controls.Add(promptLabel);
                dialogForm.Controls.Add(buttonPanel);
                dialogForm.AcceptButton = okButton;
                dialogForm.CancelButton = cancelButton;
                return dialogForm.ShowDialog() == DialogResult.OK ? inputBox.Text : null;
            }
        }
    }

    internal class TextReportForm : AppForm
    {
        private TextReportForm(string titleText, string reportText)
        {
            Text = titleText;
            Width = 760; Height = 520;
            StartPosition = FormStartPosition.CenterParent;
            TextBox reportBox = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Both, Text = reportText,
                Font = new Font("Consolas", 10)
            };
            Button closeButton = new Button
            {
                Text = "閉じる", Dock = DockStyle.Bottom, Height = 36,
                DialogResult = DialogResult.OK
            };
            Controls.Add(reportBox);
            Controls.Add(closeButton);
        }
        public static void ShowReport(IWin32Window ownerWindow, string titleText, string reportText)
        {
            using (TextReportForm reportForm = new TextReportForm(titleText, reportText))
                reportForm.ShowDialog(ownerWindow);
        }
    }

    internal class SettingsForm : AppForm
    {
        private readonly Project project;
        private readonly Dictionary<string, TextBox> textBoxes = new Dictionary<string, TextBox>();
        private readonly Dictionary<string, NumericUpDown> numberBoxes =
            new Dictionary<string, NumericUpDown>();
        private CheckBox deleteSyncCheck;

        public SettingsForm(Project projectValue)
        {
            project = projectValue;
            Text = "プロジェクト設定";
            Width = 640; Height = 680;
            StartPosition = FormStartPosition.CenterParent;
            TableLayoutPanel layoutTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true
            };
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ProjectSettings settings = project.Settings;
            AddTextRow(layoutTable, "name", "プロジェクト名", settings.Name);
            AddTextRow(layoutTable, "siteTitle", "サイト名", settings.SiteTitle);
            AddTextRow(layoutTable, "baseUrl", "公開URL (https://…/)", settings.BaseUrl);
            AddTextRow(layoutTable, "defaultTemplate", "既定テンプレート", settings.DefaultTemplate);
            AddTextRow(layoutTable, "cssFiles", "CSSファイル (カンマ区切り)",
                string.Join(",", settings.CssFiles.ToArray()));
            AddTextRow(layoutTable, "analytics", "アクセス解析タグ", settings.AnalyticsTag);
            AddTextRow(layoutTable, "searchConsole", "Search Consoleタグ", settings.SearchConsoleTag);
            AddTextRow(layoutTable, "favicon", "ファビコン (プロジェクト内パス)", settings.Favicon);
            AddNumberRow(layoutTable, "newsPerPage", "ニュース一覧の1ページ件数", settings.NewsPerPage, 1, 100);
            AddNumberRow(layoutTable, "topNewsCount", "トップの最新ニュース件数", settings.TopNewsCount, 1, 50);
            AddNumberRow(layoutTable, "rssCount", "RSSの件数", settings.RssCount, 1, 100);
            AddTextRow(layoutTable, "newsListTemplate", "ニュース一覧テンプレート (空=既定)",
                settings.NewsListTemplate);
            AddTextRow(layoutTable, "newsItemTemplate", "ニュース1件分テンプレート (空=既定)",
                settings.NewsItemTemplate);
            AddNumberRow(layoutTable, "albumColumns", "アルバムの列数", settings.AlbumColumns, 1, 8);
            AddNumberRow(layoutTable, "imageMaxWidth", "画像の最大幅 px", settings.ImageMaxWidth, 320, 4000);
            AddNumberRow(layoutTable, "thumbWidth", "サムネイル幅 px", settings.ThumbWidth, 120, 1200);
            AddTextRow(layoutTable, "uploadProgram", "アップロード用ソフトの場所", settings.UploadProgram);
            AddTextRow(layoutTable, "uploadArgs", "起動時引数 ({output} {project} {name} {session} {remote})",
                settings.UploadArgs);
            AddTextRow(layoutTable, "winscpPath", "WinSCPの場所", settings.WinScpPath);
            AddTextRow(layoutTable, "winscpSession", "WinSCP保存済みセッション名", settings.WinScpSession);
            AddTextRow(layoutTable, "remotePath", "サーバ側送信先パス", settings.RemotePath);
            deleteSyncCheck = new CheckBox
            {
                Text = "削除同期を有効にする (サーバ側の余分なファイルを消します)",
                Checked = settings.DeleteSync, AutoSize = true
            };
            layoutTable.Controls.Add(new Label { Text = "削除同期", AutoSize = true });
            layoutTable.Controls.Add(deleteSyncCheck);
            Controls.Add(layoutTable);
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 44,
                FlowDirection = FlowDirection.RightToLeft
            };
            Button okButton = new Button { Text = "保存", DialogResult = DialogResult.OK };
            okButton.Click += delegate { ApplySettings(); };
            Button cancelButton = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel };
            buttonPanel.Controls.Add(okButton);
            buttonPanel.Controls.Add(cancelButton);
            Controls.Add(buttonPanel);
            layoutTable.BringToFront();
        }

        private void AddTextRow(TableLayoutPanel layoutTable, string keyText,
            string labelText, string valueText)
        {
            layoutTable.Controls.Add(new Label { Text = labelText, AutoSize = true });
            TextBox valueBox = new TextBox { Text = valueText ?? "", Dock = DockStyle.Fill };
            textBoxes[keyText] = valueBox;
            layoutTable.Controls.Add(valueBox);
        }
        private void AddNumberRow(TableLayoutPanel layoutTable, string keyText,
            string labelText, int valueNumber, int minNumber, int maxNumber)
        {
            layoutTable.Controls.Add(new Label { Text = labelText, AutoSize = true });
            NumericUpDown valueBox = new NumericUpDown
            {
                Minimum = minNumber, Maximum = maxNumber,
                Value = Math.Max(minNumber, Math.Min(maxNumber, valueNumber)),
                Width = 100
            };
            numberBoxes[keyText] = valueBox;
            layoutTable.Controls.Add(valueBox);
        }
        private string TextValue(string keyText) { return textBoxes[keyText].Text.Trim(); }
        private int NumberValue(string keyText) { return (int)numberBoxes[keyText].Value; }

        private void ApplySettings()
        {
            ProjectSettings settings = project.Settings;
            settings.Name = TextValue("name");
            settings.SiteTitle = TextValue("siteTitle");
            settings.BaseUrl = TextValue("baseUrl");
            settings.DefaultTemplate = TextValue("defaultTemplate");
            settings.CssFiles = new List<string>();
            foreach (string cssPart in TextValue("cssFiles").Split(','))
                if (cssPart.Trim().Length > 0) settings.CssFiles.Add(cssPart.Trim());
            settings.AnalyticsTag = textBoxes["analytics"].Text;
            settings.SearchConsoleTag = textBoxes["searchConsole"].Text;
            settings.Favicon = TextValue("favicon");
            settings.NewsPerPage = NumberValue("newsPerPage");
            settings.TopNewsCount = NumberValue("topNewsCount");
            settings.RssCount = NumberValue("rssCount");
            settings.NewsListTemplate = TextValue("newsListTemplate");
            settings.NewsItemTemplate = TextValue("newsItemTemplate");
            settings.AlbumColumns = NumberValue("albumColumns");
            settings.ImageMaxWidth = NumberValue("imageMaxWidth");
            settings.ThumbWidth = NumberValue("thumbWidth");
            settings.UploadProgram = TextValue("uploadProgram");
            settings.UploadArgs = textBoxes["uploadArgs"].Text;
            settings.WinScpPath = TextValue("winscpPath");
            settings.WinScpSession = TextValue("winscpSession");
            settings.RemotePath = TextValue("remotePath");
            settings.DeleteSync = deleteSyncCheck.Checked;
        }
    }

    internal class ImportForm : AppForm
    {
        public List<ImportCandidate> Candidates { get; private set; }
        private DataGridView candidateGrid;

        public ImportForm(List<ImportCandidate> candidateList, string titleText)
        {
            Candidates = candidateList;
            Text = titleText;
            Width = 980; Height = 620;
            StartPosition = FormStartPosition.CenterParent;
            candidateGrid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false,
                AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            candidateGrid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                HeaderText = "取り込む", DataPropertyName = "Checked", Width = 70
            });
            candidateGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "パス", DataPropertyName = "RelativePath", Width = 320,
                ReadOnly = true
            });
            DataGridViewComboBoxColumn kindColumn = new DataGridViewComboBoxColumn
            {
                HeaderText = "種類", DataPropertyName = "Kind", Width = 110
            };
            kindColumn.Items.AddRange("page", "news", "album", "template", "asset", "skip");
            candidateGrid.Columns.Add(kindColumn);
            DataGridViewComboBoxColumn modeColumn = new DataGridViewComboBoxColumn
            {
                HeaderText = "変換", DataPropertyName = "ConvertMode", Width = 90
            };
            modeColumn.Items.AddRange("blocks", "raw");
            candidateGrid.Columns.Add(modeColumn);
            candidateGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "タイトル", DataPropertyName = "Title", Width = 200
            });
            candidateGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "日付", DataPropertyName = "Date", Width = 90
            });
            candidateGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "カテゴリ", DataPropertyName = "Category", Width = 100
            });
            candidateGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "備考", DataPropertyName = "Note", Width = 220, ReadOnly = true
            });
            candidateGrid.DataSource = candidateList;
            Controls.Add(candidateGrid);
            Label helpLabel = new Label
            {
                Dock = DockStyle.Top, Height = 44,
                Text = "種類: page=通常ページ / news=ニュース記事 / album=フォトアルバム / "
                    + "template=テンプレート / asset=素材 / skip=取り込まない。"
                    + "変換: blocks=ブロックへ変換 / raw=元のHTMLを保持。"
            };
            Controls.Add(helpLabel);
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 44,
                FlowDirection = FlowDirection.RightToLeft
            };
            Button okButton = new Button { Text = "取り込む", DialogResult = DialogResult.OK };
            Button cancelButton = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel };
            buttonPanel.Controls.Add(okButton);
            buttonPanel.Controls.Add(cancelButton);
            Controls.Add(buttonPanel);
            candidateGrid.BringToFront();
        }
    }

    internal class UrlImportForm : AppForm
    {
        public List<ImportCandidate> Candidates { get; private set; }
        private readonly Project project;
        private readonly MainForm mainForm;
        private TextBox urlBox;
        private NumericUpDown delayBox;
        private CheckBox renderedCheck;
        private Label statusLabel;
        private Importer.UrlCandidateSet candidateSet;

        public UrlImportForm(Project projectValue, MainForm mainFormValue)
        {
            project = projectValue;
            mainForm = mainFormValue;
            Candidates = new List<ImportCandidate>();
            Text = "URLから取り込む";
            Width = 640; Height = 420;
            StartPosition = FormStartPosition.CenterParent;
            TableLayoutPanel layoutTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2
            };
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            layoutTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            urlBox = new TextBox { Dock = DockStyle.Fill, Text = "https://" };
            delayBox = new NumericUpDown { Minimum = 0, Maximum = 60, Value = 3, Width = 70 };
            renderedCheck = new CheckBox
            {
                Text = "WebView2で表示してから取り込む (JavaScript実行後の内容)",
                AutoSize = true
            };
            layoutTable.Controls.Add(new Label { Text = "開始URL", AutoSize = true });
            layoutTable.Controls.Add(urlBox);
            layoutTable.Controls.Add(new Label { Text = "取得間隔 (秒/ページ)", AutoSize = true });
            layoutTable.Controls.Add(delayBox);
            layoutTable.Controls.Add(new Label { Text = "取得方式", AutoSize = true });
            layoutTable.Controls.Add(renderedCheck);
            Button discoverButton = new Button { Text = "候補一覧を作る", AutoSize = true };
            discoverButton.Click += delegate { Discover(); };
            layoutTable.Controls.Add(new Label { Text = "", AutoSize = true });
            layoutTable.Controls.Add(discoverButton);
            statusLabel = new Label { Dock = DockStyle.Bottom, Height = 80, Text = "" };
            Controls.Add(layoutTable);
            Controls.Add(statusLabel);
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 44,
                FlowDirection = FlowDirection.RightToLeft
            };
            Button okButton = new Button { Text = "選択したページを取得して取り込む", AutoSize = true };
            okButton.Click += delegate { FetchAndAccept(); };
            Button cancelButton = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel };
            buttonPanel.Controls.Add(okButton);
            buttonPanel.Controls.Add(cancelButton);
            Controls.Add(buttonPanel);
            layoutTable.BringToFront();
        }

        private void Discover()
        {
            try
            {
                statusLabel.Text = "候補を探しています…";
                Application.DoEvents();
                candidateSet = Importer.DiscoverUrlCandidates(urlBox.Text.Trim(),
                    "CorridorCMS/0.1 (+static site import)",
                    delegate(string progressText) { statusLabel.Text = progressText; });
                StringBuilder statusBuilder = new StringBuilder();
                statusBuilder.AppendLine("候補 " + candidateSet.Internal.Count
                    + " 件、他サイトリンク " + candidateSet.ExternalLinks.Count + " 件 (対象外)");
                foreach (string noticeText in candidateSet.Notices)
                    statusBuilder.AppendLine(noticeText);
                statusLabel.Text = statusBuilder.ToString();
                using (ImportForm importForm = new ImportForm(candidateSet.Internal,
                    "URL取り込み候補 (他サイトリンクは対象外)"))
                {
                    if (importForm.ShowDialog(this) == DialogResult.OK)
                        Candidates = importForm.Candidates;
                }
            }
            catch (Exception discoverEx)
            {
                statusLabel.Text = "候補取得に失敗しました: " + discoverEx.Message;
            }
        }

        private void FetchAndAccept()
        {
            if (Candidates.Count == 0)
            {
                MessageBox.Show("先に候補一覧を作って、取り込むページを選んでください。",
                    "Corridor CMS", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Func<string, string> renderedFetcher = null;
            if (renderedCheck.Checked)
            {
                renderedFetcher = delegate(string fetchUrl)
                {
                    string renderedHtml = mainForm.RenderedFetch(fetchUrl);
                    if (renderedHtml == null)
                        throw new InvalidOperationException(
                            "WebView2で表示できませんでした。通常取得に切り替えてください。");
                    return renderedHtml;
                };
            }
            Importer.FetchUrlCandidates(Candidates, (int)delayBox.Value,
                "CorridorCMS/0.1 (+static site import)", renderedFetcher,
                delegate(string progressText)
                {
                    statusLabel.Text = progressText;
                    Application.DoEvents();
                },
                null);
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal class HistoryForm : AppForm
    {
        private readonly Project project;
        private readonly MainForm mainForm;
        private ListBox snapshotListBox;
        private List<SnapshotInfo> snapshotList;

        public HistoryForm(Project projectValue, MainForm mainFormValue)
        {
            project = projectValue;
            mainForm = mainFormValue;
            Text = "変更履歴";
            Width = 820; Height = 560;
            StartPosition = FormStartPosition.CenterParent;
            snapshotListBox = new ListBox { Dock = DockStyle.Fill };
            Controls.Add(snapshotListBox);
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 84, WrapContents = true
            };
            buttonPanel.Controls.Add(MakeHistoryButton("名前を付けて保存", delegate
            {
                string labelText = InputDialog.Show("名前を付けて保存", "版の名前", "");
                if (labelText == null) return;
                HistoryStore.TakeSnapshot(project, "manual", labelText);
                RefreshSnapshots();
            }));
            buttonPanel.Controls.Add(MakeHistoryButton("差分表示", delegate { ShowDiff(); }));
            buttonPanel.Controls.Add(MakeHistoryButton("この版に戻して編集", delegate { RestoreForEdit(); }));
            buttonPanel.Controls.Add(MakeHistoryButton("この版をそのまま公開", delegate { PublishVersion(); }));
            buttonPanel.Controls.Add(MakeHistoryButton("閉じる", delegate { Close(); }));
            Controls.Add(buttonPanel);
            snapshotListBox.BringToFront();
            RefreshSnapshots();
        }

        private Button MakeHistoryButton(string buttonText, EventHandler clickHandler)
        {
            Button button = new Button { Text = buttonText, AutoSize = true };
            button.Click += clickHandler;
            return button;
        }

        private void RefreshSnapshots()
        {
            snapshotList = HistoryStore.LoadIndex(project);
            SnapshotInfo latestUploaded = HistoryStore.LatestUploaded(project);
            snapshotListBox.Items.Clear();
            for (int snapshotIndex = snapshotList.Count - 1; snapshotIndex >= 0; snapshotIndex--)
            {
                SnapshotInfo snapshot = snapshotList[snapshotIndex];
                string markerText = "";
                if (latestUploaded != null && snapshot.Id == latestUploaded.Id)
                    markerText += " [公開中]";
                if (snapshot.Uploaded)
                    markerText += snapshot.UploadSuccess ? " [アップロード済み]" : " [アップロード失敗]";
                if (snapshot.Kind == "manual") markerText += " [名前付き]";
                snapshotListBox.Items.Add(snapshot.CreatedAt + " "
                    + (string.IsNullOrEmpty(snapshot.Label) ? "(自動)" : snapshot.Label)
                    + markerText + "  ファイル" + snapshot.SourceFiles.Count + "件");
            }
            if (snapshotListBox.Items.Count > 0) snapshotListBox.SelectedIndex = 0;
        }

        private SnapshotInfo SelectedSnapshot()
        {
            int selectedIndex = snapshotListBox.SelectedIndex;
            if (selectedIndex < 0) return null;
            return snapshotList[snapshotList.Count - 1 - selectedIndex];
        }

        private void ShowDiff()
        {
            SnapshotInfo selectedSnapshot = SelectedSnapshot();
            if (selectedSnapshot == null) return;
            int snapshotPosition = snapshotList.IndexOf(selectedSnapshot);
            if (snapshotPosition <= 0)
            {
                TextReportForm.ShowReport(this, "差分", "これより前の版がありません。");
                return;
            }
            List<string> diffLines = HistoryStore.DiffSummary(
                snapshotList[snapshotPosition - 1], selectedSnapshot);
            TextReportForm.ShowReport(this, "差分 (前の版との比較)",
                diffLines.Count == 0 ? "変更はありません。"
                    : string.Join("\r\n", diffLines.ToArray()));
        }

        private void RestoreForEdit()
        {
            SnapshotInfo selectedSnapshot = SelectedSnapshot();
            if (selectedSnapshot == null) return;
            DialogResult confirmResult = MessageBox.Show(
                "現在の作業内容は自動で履歴へ退避してから、この版に戻します。よろしいですか?",
                "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirmResult != DialogResult.Yes) return;
            HistoryStore.TakeSnapshot(project, "auto", "版を戻す前");
            HistoryStore.RestoreSource(project, selectedSnapshot);
            MessageBox.Show("この版に戻しました。", "Corridor CMS",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        private void PublishVersion()
        {
            SnapshotInfo selectedSnapshot = SelectedSnapshot();
            if (selectedSnapshot == null) return;
            if (selectedSnapshot.OutputFiles.Count == 0)
            {
                MessageBox.Show("この版には生成結果が保存されていないため、そのまま公開できません。",
                    "Corridor CMS", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult confirmResult = MessageBox.Show(
                "手元の作業内容には触れず、この版の生成結果を出力フォルダへ戻します。"
                + "続けてWinSCPアップロードを行う場合は、閉じた後にアップロードメニューから実行してください。",
                "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirmResult != DialogResult.Yes) return;
            HistoryStore.RestoreOutput(project, selectedSnapshot);
            MessageBox.Show("出力フォルダをこの版に戻しました。", "Corridor CMS",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
    }

    internal class AlbumForm : AppForm
    {
        private readonly Project project;
        private readonly AlbumItem album;
        private ListBox photoListBox;
        private TextBox captionBox;
        private TextBox altBox;

        public AlbumForm(Project projectValue, AlbumItem albumValue)
        {
            project = projectValue;
            album = albumValue;
            Text = "フォトアルバム: " + album.Title;
            Width = 760; Height = 560;
            StartPosition = FormStartPosition.CenterParent;
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs dragArgs)
            {
                dragArgs.Effect = dragArgs.Data.GetDataPresent(DataFormats.FileDrop)
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender, DragEventArgs dragArgs)
            {
                string[] droppedFiles = (string[])dragArgs.Data.GetData(DataFormats.FileDrop);
                AddPhotos(droppedFiles);
            };
            SplitContainer albumSplit = new SplitContainer
            {
                Dock = DockStyle.Fill, SplitterDistance = 420
            };
            Panel leftPanel = new Panel { Dock = DockStyle.Fill };
            photoListBox = new ListBox { Dock = DockStyle.Fill };
            photoListBox.SelectedIndexChanged += OnPhotoSelected;
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 72, WrapContents = true
            };
            buttonPanel.Controls.Add(MakeAlbumButton("写真を追加", delegate { ChoosePhotos(); }));
            buttonPanel.Controls.Add(MakeAlbumButton("フォルダから追加", delegate { ChoosePhotoFolder(); }));
            buttonPanel.Controls.Add(MakeAlbumButton("削除", delegate { DeletePhoto(); }));
            buttonPanel.Controls.Add(MakeAlbumButton("上へ", delegate { MovePhoto(-1); }));
            buttonPanel.Controls.Add(MakeAlbumButton("下へ", delegate { MovePhoto(1); }));
            leftPanel.Controls.Add(photoListBox);
            leftPanel.Controls.Add(buttonPanel);
            albumSplit.Panel1.Controls.Add(leftPanel);
            Panel rightPanel = new Panel { Dock = DockStyle.Fill };
            captionBox = new TextBox { Dock = DockStyle.Top };
            captionBox.TextChanged += delegate
            {
                PhotoItem captionPhoto = SelectedPhoto();
                if (captionPhoto != null) captionPhoto.Caption = captionBox.Text;
            };
            altBox = new TextBox { Dock = DockStyle.Top };
            altBox.TextChanged += delegate
            {
                PhotoItem altPhoto = SelectedPhoto();
                if (altPhoto != null) altPhoto.Alt = altBox.Text;
            };
            Label helpLabel = new Label
            {
                Dock = DockStyle.Top, Height = 90,
                Text = "写真はドラッグ＆ドロップでも追加できます。\n"
                    + "生成時に表示用縮小画像とサムネイルを作り、位置情報などのExifは取り除きます。\n"
                    + "キャプション (下) と alt (その下) を入力してください。"
            };
            rightPanel.Controls.Add(altBox);
            rightPanel.Controls.Add(captionBox);
            rightPanel.Controls.Add(helpLabel);
            albumSplit.Panel2.Controls.Add(rightPanel);
            Controls.Add(albumSplit);
            Button closeButton = new Button
            {
                Text = "閉じる", Dock = DockStyle.Bottom, Height = 36,
                DialogResult = DialogResult.OK
            };
            Controls.Add(closeButton);
            albumSplit.BringToFront();
            RefreshPhotos();
        }

        private Button MakeAlbumButton(string buttonText, EventHandler clickHandler)
        {
            Button button = new Button { Text = buttonText, AutoSize = true };
            button.Click += clickHandler;
            return button;
        }
        private PhotoItem SelectedPhoto()
        {
            int selectedIndex = photoListBox.SelectedIndex;
            if (selectedIndex < 0 || selectedIndex >= album.Photos.Count) return null;
            return album.Photos[selectedIndex];
        }
        private void RefreshPhotos()
        {
            photoListBox.Items.Clear();
            foreach (PhotoItem photo in album.Photos)
                photoListBox.Items.Add(photo.File
                    + (string.IsNullOrEmpty(photo.Caption) ? "" : " - " + photo.Caption));
        }
        private void OnPhotoSelected(object sender, EventArgs eventArgs)
        {
            PhotoItem photo = SelectedPhoto();
            captionBox.Text = photo != null ? photo.Caption : "";
            altBox.Text = photo != null ? photo.Alt : "";
        }
        private void AddPhotos(string[] filePaths)
        {
            foreach (string filePath in filePaths)
            {
                if (Directory.Exists(filePath))
                {
                    foreach (string innerFile in Directory.GetFiles(filePath))
                        AddOnePhoto(innerFile);
                }
                else AddOnePhoto(filePath);
            }
            RefreshPhotos();
        }
        private void AddOnePhoto(string filePath)
        {
            if (!ImageUtil.IsRasterImage(filePath)) return;
            string importedPath = ImageUtil.ImportImage(project, filePath);
            album.Photos.Add(new PhotoItem
            {
                File = importedPath,
                Alt = Path.GetFileNameWithoutExtension(filePath)
            });
        }
        private void ChoosePhotos()
        {
            using (OpenFileDialog fileDialog = new OpenFileDialog
            {
                Filter = "画像|*.jpg;*.jpeg;*.png;*.gif;*.bmp", Multiselect = true
            })
            {
                if (fileDialog.ShowDialog() == DialogResult.OK)
                    AddPhotos(fileDialog.FileNames);
            }
        }
        private void ChoosePhotoFolder()
        {
            using (FolderBrowserDialog folderDialog = new FolderBrowserDialog())
            {
                if (folderDialog.ShowDialog() == DialogResult.OK)
                    AddPhotos(new string[] { folderDialog.SelectedPath });
            }
        }
        private void DeletePhoto()
        {
            PhotoItem photo = SelectedPhoto();
            if (photo == null) return;
            album.Photos.Remove(photo);
            RefreshPhotos();
        }
        private void MovePhoto(int direction)
        {
            int selectedIndex = photoListBox.SelectedIndex;
            int targetIndex = selectedIndex + direction;
            if (selectedIndex < 0 || targetIndex < 0 || targetIndex >= album.Photos.Count) return;
            PhotoItem movingPhoto = album.Photos[selectedIndex];
            album.Photos.RemoveAt(selectedIndex);
            album.Photos.Insert(targetIndex, movingPhoto);
            RefreshPhotos();
            photoListBox.SelectedIndex = targetIndex;
        }
    }

    internal class FilesForm : AppForm
    {
        private readonly Project project;
        private DataGridView fileGrid;

        public FilesForm(Project projectValue)
        {
            project = projectValue;
            Text = "ファイル管理 (ダウンロード配布)";
            Width = 860; Height = 540;
            StartPosition = FormStartPosition.CenterParent;
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs dragArgs)
            {
                dragArgs.Effect = dragArgs.Data.GetDataPresent(DataFormats.FileDrop)
                    ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object sender, DragEventArgs dragArgs)
            {
                AddFiles((string[])dragArgs.Data.GetData(DataFormats.FileDrop));
            };
            fileGrid = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false,
                AutoGenerateColumns = false
            };
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "表示名", DataPropertyName = "DisplayName", Width = 240
            });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "ファイル", DataPropertyName = "File", Width = 260, ReadOnly = true
            });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "説明", DataPropertyName = "Description", Width = 220
            });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "日付", DataPropertyName = "Date", Width = 90
            });
            fileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "カテゴリ", DataPropertyName = "Category", Width = 110
            });
            fileGrid.DataSource = project.Files;
            Controls.Add(fileGrid);
            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, Height = 72, WrapContents = true
            };
            buttonPanel.Controls.Add(MakeFileButton("ファイルを追加", delegate { ChooseFiles(); }));
            buttonPanel.Controls.Add(MakeFileButton("差し替え (URL維持)", delegate { ReplaceFile(); }));
            buttonPanel.Controls.Add(MakeFileButton("削除", delegate { DeleteFileEntry(); }));
            buttonPanel.Controls.Add(MakeFileButton("閉じる", delegate { Close(); }));
            Controls.Add(buttonPanel);
            Label helpLabel = new Label
            {
                Dock = DockStyle.Top, Height = 36,
                Text = "Word / Excel / PDFなどをドラッグ＆ドロップでも追加できます。"
                    + "静的サイトのためアクセス制限はできません。URLを知る人は誰でも取得できます。"
            };
            Controls.Add(helpLabel);
            fileGrid.BringToFront();
        }

        private Button MakeFileButton(string buttonText, EventHandler clickHandler)
        {
            Button button = new Button { Text = buttonText, AutoSize = true };
            button.Click += clickHandler;
            return button;
        }
        private FileEntry SelectedEntry()
        {
            if (fileGrid.CurrentRow == null) return null;
            return fileGrid.CurrentRow.DataBoundItem as FileEntry;
        }
        private void RefreshGrid()
        {
            fileGrid.DataSource = null;
            fileGrid.DataSource = project.Files;
        }
        private void AddFiles(string[] filePaths)
        {
            foreach (string filePath in filePaths)
            {
                if (!File.Exists(filePath)) continue;
                string extensionText = Path.GetExtension(filePath).ToLowerInvariant();
                if (extensionText == ".exe" || extensionText == ".bat" || extensionText == ".ps1")
                {
                    DialogResult warnResult = MessageBox.Show(
                        "実行形式のファイルです。配布してよいか確認してください: "
                        + Path.GetFileName(filePath),
                        "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (warnResult != DialogResult.Yes) continue;
                }
                long fileSize = new FileInfo(filePath).Length;
                if (fileSize > 50 * 1024 * 1024)
                {
                    DialogResult warnResult = MessageBox.Show(
                        "50MBを超える大きなファイルです (" + TextUtil.FormatSize(fileSize)
                        + ")。追加しますか?",
                        "Corridor CMS", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (warnResult != DialogResult.Yes) continue;
                }
                string safeName = TextUtil.SafeFileName(filePath);
                string destPath = FileUtil.UniquePath(
                    Path.Combine(project.Root, "assets", "files", safeName));
                FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                File.Copy(filePath, destPath, false);
                project.Files.Add(new FileEntry
                {
                    File = "assets/files/" + Path.GetFileName(destPath),
                    DisplayName = Path.GetFileName(filePath)
                });
            }
            RefreshGrid();
        }
        private void ChooseFiles()
        {
            using (OpenFileDialog fileDialog = new OpenFileDialog { Multiselect = true })
            {
                if (fileDialog.ShowDialog() == DialogResult.OK)
                    AddFiles(fileDialog.FileNames);
            }
        }
        private void ReplaceFile()
        {
            FileEntry entry = SelectedEntry();
            if (entry == null) return;
            using (OpenFileDialog fileDialog = new OpenFileDialog())
            {
                if (fileDialog.ShowDialog() != DialogResult.OK) return;
                string destPath = Path.Combine(project.Root, entry.File.Replace('/', '\\'));
                FileUtil.EnsureDir(Path.GetDirectoryName(destPath));
                File.Copy(fileDialog.FileName, destPath, true);
                entry.Date = DateTime.Today.ToString("yyyy-MM-dd");
                RefreshGrid();
                MessageBox.Show("差し替えました。URLは変わりません。", "Corridor CMS",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        private void DeleteFileEntry()
        {
            FileEntry entry = SelectedEntry();
            if (entry == null) return;
            project.Files.Remove(entry);
            RefreshGrid();
        }
    }
}
