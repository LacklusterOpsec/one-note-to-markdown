using System.Collections.Generic;
using OneNoteMarkdownExporter.Models;

namespace OneNoteMarkdownExporter.Services
{
    public static class ExportSelectionHelper
    {
        public static int CountPagesToExport(IEnumerable<OneNoteItem> items, bool isImplicitlySelected = false)
        {
            var count = 0;

            foreach (var item in items)
            {
                var isSelected = item.IsSelected || isImplicitlySelected;
                var hasSelectedDescendants = HasSelectedDescendants(item);

                if (!isSelected && !hasSelectedDescendants)
                {
                    continue;
                }

                if (item.Type == OneNoteItemType.Page && isSelected)
                {
                    count++;
                }

                count += CountPagesToExport(item.Children, isSelected);
            }

            return count;
        }

        public static int CountItemsToExport(IEnumerable<OneNoteItem> items, bool isImplicitlySelected = false)
        {
            var count = 0;

            foreach (var item in items)
            {
                var isSelected = item.IsSelected || isImplicitlySelected;
                if (isSelected || HasSelectedDescendants(item))
                {
                    count++;
                    count += CountItemsToExport(item.Children, isSelected);
                }
            }

            return count;
        }

        public static bool HasSelectedDescendants(OneNoteItem item)
        {
            foreach (var child in item.Children)
            {
                if (child.IsSelected || HasSelectedDescendants(child)) return true;
            }

            return false;
        }

        /// <summary>
        /// Applies a checkbox toggle to the tree: checking an item selects all of its
        /// descendants, while unchecking it clears selected ancestors so that other
        /// checked siblings continue to export without forcing the unchecked item back in.
        /// </summary>
        public static void ApplySelectionToggle(IList<OneNoteItem> roots, OneNoteItem item, bool isSelected)
        {
            SetSelectedRecursive(item, isSelected);
            if (!isSelected)
            {
                ClearSelectedAncestors(roots, item);
            }
        }

        private static void SetSelectedRecursive(OneNoteItem item, bool isSelected)
        {
            item.IsSelected = isSelected;
            foreach (var child in item.Children)
            {
                SetSelectedRecursive(child, isSelected);
            }
        }

        private static bool ClearSelectedAncestors(IList<OneNoteItem> items, OneNoteItem target)
        {
            foreach (var item in items)
            {
                if (ReferenceEquals(item, target))
                {
                    return true;
                }

                if (ClearSelectedAncestors(item.Children, target))
                {
                    item.IsSelected = false;
                    return true;
                }
            }

            return false;
        }
    }
}
