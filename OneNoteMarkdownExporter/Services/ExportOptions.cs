using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace OneNoteMarkdownExporter.Services
{
    public enum AssetOrganizationMode
    {
        Centralized,
        Notebook,
        Section,
        Page
    }

    public enum DateMetadataMode
    {
        None,
        Yaml
    }

    /// <summary>
    /// Options for controlling the export process.
    /// Used by both GUI and CLI modes.
    /// </summary>
    public class ExportOptions
    {
        /// <summary>
        /// Root directory where exported files will be saved.
        /// </summary>
        public string OutputPath { get; set; } = string.Empty;

        /// <summary>
        /// Folder where exported assets will be saved. If null/empty, uses OutputPath\_assets.
        /// Relative paths are resolved from the output directory.
        /// </summary>
        public string? AssetsFolderPath { get; set; }

        /// <summary>
        /// Controls how exported assets are grouped on disk.
        /// </summary>
        public AssetOrganizationMode AssetOrganizationMode { get; set; } = AssetOrganizationMode.Centralized;

        /// <summary>
        /// If true, overwrite existing files. If false, create numbered copies.
        /// </summary>
        public bool Overwrite { get; set; } = false;

        /// <summary>
        /// If true, apply Markdown linting/formatting to exported content using markdownlint-cli2.
        /// Linting errors are logged but do not prevent export.
        /// </summary>
        public bool ApplyLinting { get; set; } = true;

        /// <summary>
        /// Path to custom .markdownlint.json config file.
        /// If null/empty, uses the default bundled config.
        /// </summary>
        public string? LintConfigPath { get; set; }

        // Selection options - at least one should be set for CLI mode

        /// <summary>
        /// If true, export all notebooks.
        /// </summary>
        public bool ExportAll { get; set; } = false;

        /// <summary>
        /// List of notebook names to export. Case-insensitive matching.
        /// </summary>
        public List<string>? NotebookNames { get; set; }

        /// <summary>
        /// List of section paths to export (format: "NotebookName/SectionName" or "NotebookName/SectionGroupName/SectionName").
        /// </summary>
        public List<string>? SectionPaths { get; set; }

        /// <summary>
        /// List of specific page IDs to export.
        /// </summary>
        public List<string>? PageIds { get; set; }

        /// <summary>
        /// If true, show what would be exported without actually exporting.
        /// </summary>
        public bool DryRun { get; set; } = false;

        /// <summary>
        /// If true, output verbose logging.
        /// </summary>
        public bool Verbose { get; set; } = false;

        /// <summary>
        /// If true, suppress all output except errors.
        /// </summary>
        public bool Quiet { get; set; } = false;

        public bool PreserveDates { get; set; } = true;
        public DateMetadataMode DateMetadataMode { get; set; } = DateMetadataMode.None;

        /// <summary>
        /// Creates default export options.
        /// </summary>
        public static ExportOptions CreateDefault()
        {
            return new ExportOptions
            {
                ApplyLinting = true,
                Overwrite = false
            };
        }

        /// <summary>
        /// Gets the default output path. Uses OneNoteExport inside the active Obsidian vault when
        /// one is detected, otherwise Downloads\OneNoteExport.
        /// </summary>
        public static string GetDefaultOutputPath()
        {
            var appDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var downloadsPath = TryGetDownloadsFolderPath()
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return ResolveDefaultOutputPath(appDataDirectory, downloadsPath);
        }

        public static string ResolveDefaultOutputPath(string appDataDirectory, string fallbackDownloadsDirectory)
        {
            var root = TryGetObsidianVaultPath(appDataDirectory) ?? fallbackDownloadsDirectory;
            return Path.Combine(root, "OneNoteExport");
        }

        private static string? TryGetObsidianVaultPath(string appDataDirectory)
        {
            try
            {
                var configPath = Path.Combine(appDataDirectory, "obsidian", "obsidian.json");
                if (!File.Exists(configPath))
                {
                    return null;
                }

                using var document = JsonDocument.Parse(File.ReadAllText(configPath));
                if (!document.RootElement.TryGetProperty("vaults", out var vaults) || vaults.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                string? selectedPath = null;
                long selectedTimestamp = -1;
                var selectedIsOpen = false;
                foreach (var vault in vaults.EnumerateObject())
                {
                    if (vault.Value.ValueKind != JsonValueKind.Object
                        || !vault.Value.TryGetProperty("path", out var pathProperty))
                    {
                        continue;
                    }

                    var vaultPath = pathProperty.GetString();
                    if (string.IsNullOrWhiteSpace(vaultPath) || !Directory.Exists(vaultPath))
                    {
                        continue;
                    }

                    var isOpen = vault.Value.TryGetProperty("open", out var openProperty) && openProperty.ValueKind == JsonValueKind.True;
                    var timestamp = vault.Value.TryGetProperty("ts", out var timestampProperty) && timestampProperty.TryGetInt64(out var parsedTimestamp)
                        ? parsedTimestamp
                        : 0;

                    if (selectedPath == null
                        || (isOpen && !selectedIsOpen)
                        || (isOpen == selectedIsOpen && timestamp > selectedTimestamp))
                    {
                        selectedPath = vaultPath;
                        selectedIsOpen = isOpen;
                        selectedTimestamp = timestamp;
                    }
                }

                return selectedPath;
            }
            catch
            {
                return null;
            }
        }

        private static string? TryGetDownloadsFolderPath()
        {
            var pathPointer = IntPtr.Zero;
            try
            {
                var downloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                var result = SHGetKnownFolderPath(ref downloadsFolderId, 0, IntPtr.Zero, out pathPointer);
                if (result == 0 && pathPointer != IntPtr.Zero)
                {
                    var path = Marshal.PtrToStringUni(pathPointer);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        return path;
                    }
                }
            }
            catch
            {
                // Fall back to the user profile Downloads folder on older or restricted systems.
            }
            finally
            {
                if (pathPointer != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pathPointer);
                }
            }

            return null;
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

        /// <summary>
        /// Checks if any selection criteria is specified.
        /// </summary>
        public bool HasSelectionCriteria()
        {
            return ExportAll ||
                   (NotebookNames != null && NotebookNames.Count > 0) ||
                   (SectionPaths != null && SectionPaths.Count > 0) ||
                   (PageIds != null && PageIds.Count > 0);
        }

        public void Validate()
        {
            if (AssetOrganizationMode != AssetOrganizationMode.Centralized && !string.IsNullOrWhiteSpace(AssetsFolderPath))
            {
                throw new InvalidOperationException("Custom assets folder paths are only supported when asset organization is centralized.");
            }

            if (!ApplyLinting || string.IsNullOrWhiteSpace(LintConfigPath))
            {
                return;
            }

            LintConfigPath = Path.GetFullPath(LintConfigPath);
            if (!Path.GetExtension(LintConfigPath).Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Markdown lint configuration must be a JSON file.");
            }

            if (!File.Exists(LintConfigPath))
            {
                throw new InvalidOperationException($"Markdown lint configuration not found at: {LintConfigPath}");
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(LintConfigPath));
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Invalid Markdown lint configuration '{LintConfigPath}': {ex.Message}", ex);
            }
        }
    }
}
