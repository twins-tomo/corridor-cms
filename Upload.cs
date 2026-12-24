// External upload-program launch, WinSCP upload (credentials stay in the
// WinSCP saved session), and project zip export/import.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace CorridorCms
{
    internal static class UploadUtil
    {
        public static string ExpandArgs(string argsTemplate, Project project)
        {
            return (argsTemplate ?? "")
                .Replace("{output}", project.OutputDir)
                .Replace("{project}", project.Root)
                .Replace("{name}", project.Settings.Name)
                .Replace("{session}", project.Settings.WinScpSession)
                .Replace("{remote}", project.Settings.RemotePath);
        }

        public static void LaunchUploadProgram(Project project)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = project.Settings.UploadProgram,
                Arguments = ExpandArgs(project.Settings.UploadArgs, project),
                WorkingDirectory = Directory.Exists(project.OutputDir)
                    ? project.OutputDir : project.Root,
                UseShellExecute = true
            };
            Process.Start(startInfo);
        }

        private static string WinScpComPath(Project project)
        {
            string configuredPath = project.Settings.WinScpPath;
            if (string.IsNullOrEmpty(configuredPath)) return null;
            string comPath = Path.Combine(Path.GetDirectoryName(configuredPath), "WinSCP.com");
            if (File.Exists(comPath)) return comPath;
            if (configuredPath.EndsWith(".com", StringComparison.OrdinalIgnoreCase)
                && File.Exists(configuredPath)) return configuredPath;
            return null;
        }

        public class WinScpResult
        {
            public bool Success { get; set; }
            public string Log { get; set; }
            public WinScpResult() { Log = ""; }
        }

        // synchronize remote with -preview first (diff), then for real.
        // Delete-sync is off unless explicitly enabled in settings.
        public static WinScpResult RunWinScpSync(Project project, bool previewOnly)
        {
            WinScpResult result = new WinScpResult();
            string comPath = WinScpComPath(project);
            if (comPath == null)
            {
                result.Log = "WinSCP.com が見つかりません。WinSCPの場所を設定してください"
                    + " (WinSCP.exe と同じフォルダに WinSCP.com があるはずです)。";
                return result;
            }
            if (string.IsNullOrWhiteSpace(project.Settings.WinScpSession))
            {
                result.Log = "WinSCPの保存済みセッション名が未設定です。プロジェクト設定で指定してください。";
                return result;
            }
            if (!Directory.Exists(project.OutputDir))
            {
                result.Log = "出力フォルダがありません。先に生成してください。";
                return result;
            }
            string scriptPath = Path.Combine(Path.GetTempPath(),
                "corridor-winscp-" + Guid.NewGuid().ToString("N") + ".txt");
            StringBuilder scriptBuilder = new StringBuilder();
            scriptBuilder.AppendLine("option batch abort");
            scriptBuilder.AppendLine("option confirm off");
            scriptBuilder.AppendLine("open \"" + project.Settings.WinScpSession.Replace("\"", "") + "\"");
            string syncLine = "synchronize remote";
            if (previewOnly) syncLine += " -preview";
            if (project.Settings.DeleteSync) syncLine += " -delete";
            syncLine += " \"" + project.OutputDir + "\"";
            if (!string.IsNullOrWhiteSpace(project.Settings.RemotePath))
                syncLine += " \"" + project.Settings.RemotePath.Replace("\"", "") + "\"";
            scriptBuilder.AppendLine(syncLine);
            scriptBuilder.AppendLine("exit");
            File.WriteAllText(scriptPath, scriptBuilder.ToString(), new UTF8Encoding(false));
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = comPath,
                    Arguments = "/script=\"" + scriptPath + "\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.Default,
                    StandardErrorEncoding = Encoding.Default
                };
                using (Process winscpProcess = Process.Start(startInfo))
                {
                    string stdoutText = winscpProcess.StandardOutput.ReadToEnd();
                    string stderrText = winscpProcess.StandardError.ReadToEnd();
                    winscpProcess.WaitForExit();
                    result.Success = winscpProcess.ExitCode == 0;
                    result.Log = stdoutText + stderrText
                        + "\n終了コード: " + winscpProcess.ExitCode;
                }
            }
            catch (Exception winscpEx)
            {
                result.Log = "WinSCP実行エラー: " + winscpEx.Message;
            }
            finally
            {
                try { File.Delete(scriptPath); } catch { }
            }
            Logger.Write("WinSCP " + (previewOnly ? "preview" : "sync")
                + " success=" + result.Success);
            return result;
        }

        // ---------- project zip ----------
        public static void ExportZip(Project project, string zipPath)
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (FileStream zipStream = new FileStream(zipPath, FileMode.Create))
            using (ZipArchive archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
            {
                foreach (string filePath in FileUtil.AllFiles(project.Root))
                {
                    string relativePath = FileUtil.ToSlash(
                        filePath.Substring(project.Root.Length).TrimStart('\\', '/'));
                    if (relativePath.StartsWith(".history/")) continue;
                    ZipArchiveEntry entry = archive.CreateEntry(relativePath,
                        CompressionLevel.Optimal);
                    using (Stream entryStream = entry.Open())
                    using (FileStream fileStream = File.OpenRead(filePath))
                        fileStream.CopyTo(entryStream);
                }
            }
        }

        public static void ImportZip(string zipPath, string destDir)
        {
            FileUtil.EnsureDir(destDir);
            string destFullPath = Path.GetFullPath(destDir);
            using (FileStream zipStream = File.OpenRead(zipPath))
            using (ZipArchive archive = new ZipArchive(zipStream, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string entryDest = Path.GetFullPath(Path.Combine(destDir,
                        entry.FullName.Replace('/', '\\')));
                    // Zip-slip guard.
                    if (!entryDest.StartsWith(destFullPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    FileUtil.EnsureDir(Path.GetDirectoryName(entryDest));
                    using (Stream entryStream = entry.Open())
                    using (FileStream fileStream = new FileStream(entryDest, FileMode.Create))
                        entryStream.CopyTo(fileStream);
                }
            }
        }
    }
}
