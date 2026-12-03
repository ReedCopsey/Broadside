using Broadside.Diagnostics;
using Broadside.Graphics;
using Broadside.Images;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <content>
/// The reader's repairs reported once when the mode starts on a page, and an image's structure-tree references removed with it
/// (issue #807): ISO 32000-2 §7.5, §14.6 and §14.7.5.
/// </content>
public sealed partial class ContentEditing
{
    private static readonly CosName ContentsKey = new("Contents");
    private static readonly CosName StructTreeRootKey = new("StructTreeRoot");

    // Entries of the structure tree's containers that lead out of it: to pages, content streams, their owners and annotations.
    private static readonly CosName[] OutOfTree = [new("Pg"), new("Stm"), new("StmOwn"), new("Obj")];

    private readonly HashSet<int> _reported = [];
    private bool _reportedFile;

    /// <summary>
    /// Reports the repairs of a page the mode starts on, once: the warnings and errors recorded for the page's own objects, and the
    /// first time also those that name no object (the file's).
    /// </summary>
    private void ReportRepairs(int pageIndex)
    {
        if (!_isEditing || Session.IsClosed || Session.IsRemote || (uint)pageIndex >= (uint)Session.PageCount || !_reported.Add(pageIndex))
        {
            return;
        }

        PdfDocument document = Session.Document;
        IReadOnlyList<Diagnostic> all = document.Diagnostics;
        if (all.Count == 0)
        {
            _reportedFile = true;
            return;
        }

        PdfPage page = document.Pages[pageIndex];
        var owned = new HashSet<CosReference>();
        if (page.Reference is { } self)
        {
            owned.Add(self);
        }

        Collect(document, page.Dictionary.TryGetValue(ContentsKey, out CosObject? contents) ? contents : null, owned, depth: 1);
        Collect(document, page.Resources, owned, depth: 4);
        var found = new List<Diagnostic>();
        foreach (Diagnostic diagnostic in all)
        {
            if (diagnostic.Severity != DiagnosticSeverity.Information
                && (diagnostic.ObjectReference is { } reference ? owned.Contains(reference) : !_reportedFile))
            {
                found.Add(diagnostic);
            }
        }

        _reportedFile = true;
        if (found.Count == 0)
        {
            return;
        }

        Notice = Session.Text("contentEditing.repaired");
        RepairsFound?.Invoke(this, new ContentRepairsEventArgs(pageIndex, found));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds the references an object holds, to a depth, following each reference once.</summary>
    private static void Collect(PdfDocument document, CosObject? value, HashSet<CosReference> into, int depth)
    {
        if (value is CosReference reference)
        {
            if (!into.Add(reference))
            {
                return;
            }

            value = document.Resolve(reference);
        }

        if (depth == 0)
        {
            return;
        }

        switch (value)
        {
            case CosArray array:
                foreach (CosObject item in array)
                {
                    Collect(document, item, into, depth - 1);
                }

                break;
            case CosDictionary dictionary:
                foreach (CosObject item in dictionary.Values)
                {
                    Collect(document, item, into, depth - 1);
                }

                break;
            case CosStream stream:
                foreach (CosObject item in stream.Dictionary.Values)
                {
                    Collect(document, item, into, depth - 1);
                }

                break;
        }
    }

    /// <summary>
    /// Removes an image of a tagged page through <see cref="PdfPage.RemoveImage"/>, which also removes a marked-content sequence the
    /// image is alone in and the structure tree's reference to it; <see langword="false"/> when the page is not tagged or the image's
    /// placement is not found unambiguously, for the caller to remove its operators instead.
    /// </summary>
    private bool RemoveTaggedImage(PdfPage page, ContentItem item, PageItems current)
    {
        if (!IsTagged(item))
        {
            return false;
        }

        // The item's place among the page's top-level images painted under the same CTM, and the placements extracted under it.
        Matrix ctm = item.Segments[0].Ctm;
        int index = -1, items = 0;
        foreach (ContentItem other in current.Items)
        {
            if (other.Kind == ContentItemKind.Image && other.Segments.Length == 1 && Same(other.Segments[0].Ctm, ctm))
            {
                if (ReferenceEquals(other, item))
                {
                    index = items;
                }

                items++;
            }
        }

        var placements = new List<ExtractedImage>();
        foreach (ExtractedImage placement in page.ExtractImages(new ImageExtractionOptions().WithArtifacts()))
        {
            if (Same(placement.Ctm, ctm))
            {
                placements.Add(placement);
            }
        }

        // A form's image painted under the same CTM would make the count differ: then the operators are removed instead.
        if (index < 0 || placements.Count != items)
        {
            return false;
        }

        try
        {
            page.RemoveImage(placements[index]);
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            return false;
        }

        static bool Same(in Matrix a, in Matrix b) =>
            Math.Abs(a.A - b.A) < 1e-6 && Math.Abs(a.B - b.B) < 1e-6 && Math.Abs(a.C - b.C) < 1e-6
            && Math.Abs(a.D - b.D) < 1e-6 && Math.Abs(a.E - b.E) < 1e-6 && Math.Abs(a.F - b.F) < 1e-6;
    }

    /// <summary>Whether deleting the item goes through <see cref="RemoveTaggedImage"/>: an image of a document with a structure tree.</summary>
    private bool IsTagged(ContentItem item) =>
        item.Kind == ContentItemKind.Image && item.Segments.Length == 1 && Session.Document.Catalog.ContainsKey(StructTreeRootKey);

    /// <summary>
    /// The structure tree's containers an image's removal may change, for the edit history: the root and every dictionary and array
    /// reached from it by reference (elements, their kids arrays, the parent tree's nodes), not following references out of the tree.
    /// </summary>
    private static List<CosObject> StructureContainers(PdfDocument document)
    {
        var containers = new List<CosObject>();
        if (!document.Catalog.TryGetValue(StructTreeRootKey, out CosObject? rootValue) || document.Resolve(rootValue) is not CosDictionary root)
        {
            return containers;
        }

        var seen = new HashSet<CosReference>();
        var pending = new Stack<CosObject>();
        containers.Add(root);
        pending.Push(root);
        while (pending.TryPop(out CosObject? container))
        {
            switch (container)
            {
                case CosDictionary dictionary:
                    foreach ((CosName key, CosObject value) in dictionary)
                    {
                        if (Array.IndexOf(OutOfTree, key) < 0)
                        {
                            Visit(value);
                        }
                    }

                    break;
                case CosArray array:
                    foreach (CosObject value in array)
                    {
                        Visit(value);
                    }

                    break;
            }
        }

        return containers;

        void Visit(CosObject value)
        {
            if (value is CosReference reference)
            {
                if (!seen.Add(reference) || document.Resolve(reference) is not { } resolved || resolved is not (CosDictionary or CosArray))
                {
                    return;
                }

                containers.Add(resolved);
                pending.Push(resolved);
            }
            else if (value is CosDictionary or CosArray)
            {
                pending.Push(value); // direct: copied with its container, but it may hold references further into the tree
            }
        }
    }
}
