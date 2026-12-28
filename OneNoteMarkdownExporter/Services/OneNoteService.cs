using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Microsoft.Office.Interop.OneNote;
using OneNoteMarkdownExporter.Models;
using System.Runtime.InteropServices;
using System.Linq;
using System.Globalization;

namespace OneNoteMarkdownExporter.Services
{
    public class OneNoteService : IOneNoteExportSource
    {
        private Microsoft.Office.Interop.OneNote.Application _oneNoteApp;
        private const string OneNoteNamespace = "http://schemas.microsoft.com/office/onenote/2013/onenote";

        public OneNoteService()
        {
            try
            {
                _oneNoteApp = new Microsoft.Office.Interop.OneNote.Application();
            }
            catch (COMException ex)
            {
                throw new Exception("Could not initialize OneNote. Ensure OneNote Desktop is installed and running.", ex);
            }
        }

        public List<OneNoteItem> GetNotebookHierarchy()
        {
            string xml;
            _oneNoteApp.GetHierarchy(null, HierarchyScope.hsPages, out xml);

            return ParseHierarchyXml(xml);
        }

        public static List<OneNoteItem> ParseHierarchyXml(string xml)
        {
            var doc = XDocument.Parse(xml);
            if (doc.Root == null) return new List<OneNoteItem>();

            var ns = doc.Root.Name.Namespace;
            var items = new List<OneNoteItem>();

            foreach (var notebook in doc.Descendants(ns + "Notebook"))
            {
                items.Add(ParseNode(notebook, ns));
            }

            return items;
        }

        private static OneNoteItem ParseNode(XElement element, XNamespace ns)
        {
            var itemType = GetType(element.Name.LocalName);
            var item = new OneNoteItem
            {
                Id = element.Attribute("ID")?.Value ?? "",
                Name = element.Attribute("name")?.Value ?? "Untitled",
                Type = itemType,
                PageLevel = itemType == OneNoteItemType.Page ? ParsePageLevel(element) : 0,
                CreatedTime = ParseDateAttribute(element, "dateTime"),
                LastModifiedTime = ParseDateAttribute(element, "lastModifiedTime")
            };

            var childItems = new List<OneNoteItem>();
            foreach (var child in element.Elements())
            {
                if (child.Name.LocalName == "Section" || child.Name.LocalName == "SectionGroup" || child.Name.LocalName == "Page")
                {
                    childItems.Add(ParseNode(child, ns));
                }
            }

            item.Children = BuildPageHierarchy(childItems);
            return item;
        }

        private static DateTimeOffset? ParseDateAttribute(XElement element, params string[] localNames)
        {
            var value = element.Attributes()
                .FirstOrDefault(attribute => localNames.Any(localName => attribute.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase)))
                ?.Value;

            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            return DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeLocal | DateTimeStyles.AllowWhiteSpaces,
                out var parsed)
                    ? parsed
                    : null;
        }

        public static List<OneNoteItem> BuildPageHierarchy(IEnumerable<OneNoteItem> items)
        {
            var result = new List<OneNoteItem>();
            var ancestorsByLevel = new Dictionary<int, OneNoteItem>();

            foreach (var item in items)
            {
                if (item.Type != OneNoteItemType.Page)
                {
                    result.Add(item);
                    ancestorsByLevel.Clear();
                    continue;
                }

                var pageLevel = Math.Max(0, item.PageLevel);
                OneNoteItem? parent = null;

                foreach (var candidateLevel in ancestorsByLevel.Keys.Where(level => level < pageLevel).OrderByDescending(level => level))
                {
                    parent = ancestorsByLevel[candidateLevel];
                    break;
                }

                if (parent == null)
                {
                    result.Add(item);
                }
                else if (!parent.Children.Contains(item))
                {
                    parent.Children.Add(item);
                }

                foreach (var level in ancestorsByLevel.Keys.Where(level => level >= pageLevel).ToList())
                {
                    ancestorsByLevel.Remove(level);
                }

                ancestorsByLevel[pageLevel] = item;
            }

            return result;
        }

        private static int ParsePageLevel(XElement element)
        {
            var pageLevel = element.Attributes()
                .FirstOrDefault(attribute => attribute.Name.LocalName.Equals("pageLevel", StringComparison.OrdinalIgnoreCase))
                ?.Value;

            return int.TryParse(pageLevel, out var value) && value >= 0 ? value : 0;
        }

        private static OneNoteItemType GetType(string localName)
        {
            return localName switch
            {
                "Notebook" => OneNoteItemType.Notebook,
                "SectionGroup" => OneNoteItemType.SectionGroup,
                "Section" => OneNoteItemType.Section,
                "Page" => OneNoteItemType.Page,
                _ => OneNoteItemType.Page
            };
        }

        public string GetPageContent(string pageId)
        {
            string xml;
            _oneNoteApp.GetPageContent(pageId, out xml, PageInfo.piAll);
            return xml;
        }

        /// <summary>
        /// Retrieves binary content (such as images or ink) from a page using the callback ID.
        /// This is needed when images are not embedded directly in the page XML but instead
        /// referenced via a callbackID attribute.
        /// </summary>
        /// <param name="pageId">The OneNote ID of the page containing the binary object.</param>
        /// <param name="callbackId">The callback ID of the binary object to retrieve.</param>
        /// <returns>Base64-encoded string of the binary content, or null if retrieval fails.</returns>
        public string? GetBinaryPageContent(string pageId, string callbackId)
        {
            try
            {
                string base64Content;
                _oneNoteApp.GetBinaryPageContent(pageId, callbackId, out base64Content);
                return base64Content;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
