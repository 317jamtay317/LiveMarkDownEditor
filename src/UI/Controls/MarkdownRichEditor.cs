using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Threading;
using UI.Wysiwyg;

namespace UI.Controls;

/// <summary>
/// The single-pane WYSIWYG editing surface: a <see cref="RichTextBox"/> whose content is a Visual
/// Document projected from Markdown. Formatting is shown as formatting — the user never sees raw
/// Markdown syntax — while the canonical Markdown source is exposed through <see cref="Markdown"/>.
/// </summary>
/// <remarks>
/// This is a custom Control (the only place interaction logic lives outside a ViewModel). It keeps
/// <see cref="Markdown"/> and its <see cref="RichTextBox.Document"/> in sync: assigning
/// <see cref="Markdown"/> Projects it into the Visual Document; editing the Visual Document Captures
/// it back into <see cref="Markdown"/>. A re-entrancy guard prevents the two directions from
/// echoing each other.
/// <para>
/// The control also supports Folding a Section — hiding a Section Heading's Section Body the way
/// Visual Studio collapses a region. Folding is view-only: Folded bodies are retained and spliced
/// back in when Capturing, so a Fold never changes the Markdown source (INV-011).
/// </para>
/// <para>
/// The control's members are large enough that they are organised into cohesive
/// <see langword="partial"/> files by responsibility — folding, the outline, formatting actions,
/// diagrams, find/replace, the clipboard, links and printing, and the editing annotations — each of
/// which sits alongside this core file, which owns construction and the Markdown⇄Document
/// synchronisation.
/// </para>
/// </remarks>
public sealed partial class MarkdownRichEditor : RichTextBox
{
    /// <summary>
    /// Identifies the <see cref="Markdown"/> dependency property. Binds two-way by default so the
    /// canonical Markdown source flows to and from the bound Editor Session.
    /// </summary>
    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown),
        typeof(string),
        typeof(MarkdownRichEditor),
        new FrameworkPropertyMetadata(
            string.Empty,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnMarkdownChanged));

    /// <summary>
    /// Identifies the <see cref="BaseDirectory"/> dependency property. It is the folder the bound
    /// Editor Session's file lives in, and the folder a relative Image Source resolves against
    /// (INV-031). Changing it re-projects a document holding an Image or a Video, because the same source
    /// text against a different Base Directory names different pictures (INV-003); a document holding
    /// neither looks the same from any folder, so it is left as it is.
    /// </summary>
    public static readonly DependencyProperty BaseDirectoryProperty = DependencyProperty.Register(
        nameof(BaseDirectory),
        typeof(string),
        typeof(MarkdownRichEditor),
        new PropertyMetadata(defaultValue: null, OnBaseDirectoryChanged));

    /// <summary>
    /// Identifies the <see cref="ContentInset"/> dependency property. It rides on the Visual
    /// Document's own page padding rather than on the control's <see cref="Control.Padding"/>,
    /// because a padded surface whose own scrolling is off mis-places a Pointer Selection's moving
    /// end by the padding (INV-079).
    /// </summary>
    public static readonly DependencyProperty ContentInsetProperty = DependencyProperty.Register(
        nameof(ContentInset),
        typeof(Thickness),
        typeof(MarkdownRichEditor),
        new PropertyMetadata(default(Thickness), OnContentInsetChanged));

    private readonly MarkdownToFlowDocumentProjector _projector = new();
    private readonly FlowDocumentToMarkdownCapturer _capturer = new();
    private readonly IncrementalCapture _incrementalCapture = new();

    private bool _isSynchronising;
    private string _lastCaptured = string.Empty;

    /// <summary>Initialises the editor and wires the Section-folding routed commands.</summary>
    public MarkdownRichEditor()
    {
        // A Pointer Selection selects exactly the characters the pointer passed over (INV-079). WPF's
        // RichTextBox turns Auto Word Selection on by default — its TextBox sibling does not — which
        // rounds a drag out to whole words and, in a wrapped block, runs it on to the block's end.
        // It is set here rather than in the control's ResourceDictionary because it is selection
        // behaviour rather than look, and because a Style is not in play before the control is in a
        // window.
        AutoWordSelection = false;

        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.Print, (_, _) => PrintVisualDocument()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.PrintPreview, (_, _) => ShowPrintPreview()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.CopyAsMarkdown,
            (_, _) => CopySelectionAsMarkdown(),
            (_, e) => e.CanExecute = !Selection.IsEmpty));

        // A Copy also carries an HTML flavor, so a selection pastes formatted into web editors, not
        // only into the RTF-native Word and Outlook the RichTextBox already serves (INV-035).
        DataObject.AddCopyingHandler(this, OnCopying);

        // Ctrl+Clicking a Link follows it: a web URL to the browser, a relative .md into a new Tab.
        AddHandler(Hyperlink.RequestNavigateEvent, new RequestNavigateEventHandler(OnRequestNavigate));

        // The pointer turns to a hand over a Task Marker's checkbox (INV-024). The editor's own text
        // handling answers every cursor query with the I-beam and marks it handled first, so this
        // listens to handled queries too and has the last word.
        AddHandler(Mouse.QueryCursorEvent, new QueryCursorEventHandler(OnQueryPointerCursor), handledEventsToo: true);

        // Smart Paste: a URL over a selection becomes a Link, a clipboard image is written beside the
        // Watched File and inserted as an Image, and HTML converts to Markdown (INV-041).
        DataObject.AddPastingHandler(this, OnPasting);

        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleFold, (_, _) => ToggleFoldAtCaret()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.CollapseAllFolds, (_, _) => CollapseAllFolds()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ExpandAllFolds, (_, _) => ExpandAllFolds()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleCode,
            (_, _) => ToggleCodeAtSelection(),
            (_, e) => e.CanExecute = CodeFormatting.CanToggle(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.InsertLink, (_, _) => InsertLinkAtSelection()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.InsertImage, (_, _) => InsertImageAtSelection()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.InsertVideo, (_, _) => InsertVideoAtSelection()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleStrikethrough,
            (_, _) => ToggleStrikethroughAtSelection(),
            (_, e) => e.CanExecute = StrikethroughFormatting.CanToggle(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleBlockQuote,
            (_, _) => ToggleBlockQuoteAtSelection(),
            (_, e) => e.CanExecute = QuoteFormatting.CanToggle(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.InsertFootnote,
            (_, _) => InsertFootnoteAtCaret(),
            (_, e) => e.CanExecute = FootnoteFormatting.CanInsert(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleDefinitionList,
            (_, _) => ToggleDefinitionListAtSelection(),
            (_, e) => e.CanExecute = DefinitionListFormatting.CanToggle(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.SetHeadingLevel,
            (_, e) => SetHeadingLevelAtCaret(e.Parameter),
            (_, e) => e.CanExecute = HeadingFormatting.CanSetLevel(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.InsertTable,
            (_, _) => InsertTableAtCaret(),
            (_, e) => e.CanExecute = !IsCaretInTable));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.AddTableRow,
            (_, _) => AddTableRowAtCaret(),
            (_, e) => e.CanExecute = IsCaretInTable));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.AddTableColumn,
            (_, _) => AddTableColumnAtCaret(),
            (_, e) => e.CanExecute = IsCaretInTable));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.RemoveTableRow,
            (_, _) => RemoveTableRowAtCaret(),
            (_, e) => e.CanExecute = TableEditing.CanRemoveRow(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.RemoveTableColumn,
            (_, _) => RemoveTableColumnAtCaret(),
            (_, e) => e.CanExecute = TableEditing.CanRemoveColumn(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleUnorderedList, (_, _) => ToggleUnorderedListAtSelection()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleOrderedList, (_, _) => ToggleOrderedListAtSelection()));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ToggleTaskList,
            (_, _) => ToggleTaskListAtSelection(),
            (_, e) => e.CanExecute = ListFormatting.CanToggleTaskList(this)));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ShowFind, (_, _) =>
            {
                IsReplaceActive = false;
                IsFindActive = true;
            }));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ShowReplace, (_, _) =>
            {
                IsReplaceActive = true;
                IsFindActive = true;
            }));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.HideFind, (_, _) =>
            {
                IsFindActive = false;
                IsReplaceActive = false;
            }));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.FindNext, (_, _) => MoveCurrentMatch(1), CanFindMove));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.FindPrevious, (_, _) => MoveCurrentMatch(-1), CanFindMove));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.Replace, (_, _) => ReplaceCurrentMatch(), CanFindMove));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.ReplaceAll, (_, _) => ReplaceAllMatches(), CanReplaceAll));
        CommandBindings.Add(new CommandBinding(
            MarkdownEditingCommands.OpenDiagramBuilder, (_, _) => OpenDiagramBuilderAtCaret()));

        RegisterHeadingLevelGestures();

        // Moving the caret can change which Section the user is editing within; the Navigation Panel
        // listens to keep the Current Section's Outline Entry highlighted.
        SelectionChanged += (_, _) =>
        {
            ScheduleCaretStatus();
            UpdateDiagramSource();
            CurrentSectionChanged?.Invoke(this, EventArgs.Empty);
        };

        // Right-clicking a Misspelling offers its Spelling Suggestions; the menu is refilled on demand
        // so it reflects the current Misspellings and the word actually under the pointer. The menu
        // instance itself is created here and never replaced — owning one from construction is what
        // keeps WPF's own text-editor context menu from pre-empting this handler (INV-057).
        ContextMenu = new ContextMenu();
        ContextMenuOpening += OnContextMenuOpening;

        // The Change Highlight, the Code Shading, the custom camelCase-aware spell checker, and the
        // Find highlights all draw through adorners, which need the editor's AdornerLayer — available
        // only once it is in the visual tree. They are attached bottom-up: the Change Highlight's
        // shade beneath the Code Shading's panels, and both beneath the squiggles and Find highlights.
        Loaded += (_, _) =>
        {
            AttachChangeHighlight();
            AttachCodeShading();
            AttachSpellCheck();
            AttachFind();
            WatchDiagramViewport();
        };
    }

    /// <summary>
    /// Raised when the <see cref="Outline"/> may have changed — after a re-projection or an edit that
    /// alters the Section Headings. The Navigation Panel refreshes its Outline Entries in response.
    /// </summary>
    public event EventHandler? OutlineChanged;

    /// <summary>
    /// Raised when the <see cref="CurrentSection"/> may have changed — when the caret moves or the
    /// document is re-projected. The Navigation Panel re-highlights the Current Section in response.
    /// </summary>
    public event EventHandler? CurrentSectionChanged;

    /// <summary>The canonical Markdown source text shown, and edited, as a Visual Document.</summary>
    public string Markdown
    {
        get => (string)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    /// <summary>
    /// The Base Directory: the folder the Editor Session's file lives in, which a relative Image
    /// Source resolves against. <see langword="null"/> for an unsaved Editor Session, whose relative
    /// Images fall back to their alt text — there is no folder yet for "beside this document" to
    /// mean (INV-031).
    /// </summary>
    public string? BaseDirectory
    {
        get => (string?)GetValue(BaseDirectoryProperty);
        set => SetValue(BaseDirectoryProperty, value);
    }

    /// <summary>
    /// When set, an alternate way to bring a Visual Document rectangle into view — scrolling the outer
    /// canvas rather than this control's own (Page-View-disabled) scroll. Left <see langword="null"/>,
    /// the control scrolls itself. Set by <see cref="PageView"/> so the page-view concern stays out of
    /// this control (INV-058).
    /// </summary>
    internal Action<Rect>? RevealRectOverride { get; set; }

    /// <summary>
    /// The Content Inset: the space between the editing surface's edge and its text — in Page View the
    /// Page's Print Margins and the whole-Page filler beneath them (INV-061).
    /// </summary>
    /// <remarks>
    /// The inset is applied to the Visual Document's page padding, not to the control's
    /// <see cref="Control.Padding"/>. They look the same, but only the document's is part of the text
    /// layout: WPF places a Pointer Selection's moving end <em>Padding.Top</em> pixels below the
    /// pointer on a padded surface whose own scrolling is off, which is exactly the Page View surface —
    /// so an inch of Page Margin dragged the selection a full inch down the page and, on a short
    /// document, on to its last line (INV-079).
    /// </remarks>
    public Thickness ContentInset
    {
        get => (Thickness)GetValue(ContentInsetProperty);
        set => SetValue(ContentInsetProperty, value);
    }

    private static void OnContentInsetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((MarkdownRichEditor)d).ApplyContentInset();

    /// <inheritdoc />
    /// <remarks>
    /// A <see cref="RichTextBox"/> resets its Visual Document's page padding to its own default when it
    /// takes up its template, which for a document Projected before the editor is shown wipes out the
    /// Content Inset — so it is applied again once the template is in place (INV-079).
    /// </remarks>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        ApplyContentInset();
    }

    // The inset lives on the document, and a projection mints a new one, so it is re-applied there too.
    private void ApplyContentInset()
    {
        if (Document is { } document)
        {
            document.PagePadding = ContentInset;
        }
    }

    private static void OnMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var editor = (MarkdownRichEditor)d;
        if (editor._isSynchronising)
        {
            return;
        }

        var markdown = (string?)e.NewValue ?? string.Empty;
        if (markdown == editor._lastCaptured)
        {
            // This change is the echo of our own Capture; the Visual Document already reflects it.
            return;
        }

        editor.ProjectFromMarkdown(markdown);
    }

    // The same source text against a different Base Directory names different pictures, so a Session
    // saved to a new folder — or an unsaved one gaining its first file — must re-project (INV-031).
    private static void OnBaseDirectoryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // Only an Image or a Video (both written `![...]`) resolves against the Base Directory, so a document
        // holding neither looks the same from any folder — and switching to a Tab sets its Markdown and then
        // its Base Directory, which would otherwise Project a large document twice in a row.
        var editor = (MarkdownRichEditor)d;
        if (!editor._isSynchronising && editor.Markdown.Contains("![", StringComparison.Ordinal))
        {
            editor.ProjectFromMarkdown(editor.Markdown);
        }
    }

    /// <inheritdoc />
    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        DiscardFindSnapshot();

        // The Status Bar counts follow the visible document, whether the change was a user edit or a
        // fresh projection (which returns below before Capturing). A projection is counted at once; an
        // edit is counted once the typing pauses, since counting reads the whole document (INV-094).
        // While a Large Document loads, each piece is counted once the last is in rather than as it arrives.
        if (_isSynchronising && !IsLoading)
        {
            UpdateStatistics();
        }
        else if (!_isSynchronising)
        {
            ScheduleStatistics();
        }

        // Every change — a view-only one too — marks the blocks it touched, so the next Capture re-Captures
        // exactly those and reuses the rest (INV-094).
        MarkCaptureChanges(e);

        // Nothing is Captured while a Large Document is still loading: the Markdown is its whole source,
        // and the part shown must never replace it (INV-095).
        if (_isSynchronising || IsLoading)
        {
            return;
        }

        _isSynchronising = true;
        try
        {
            _lastCaptured = _incrementalCapture.Capture(BuildLogicalBlocks());
            SetCurrentValue(MarkdownProperty, _lastCaptured);
        }
        finally
        {
            _isSynchronising = false;
        }

        // An edit may have added, removed, or retitled a Section Heading.
        InvalidateOutline();

        // An edit inside a Mermaid Diagram changes its source; refresh the Diagram Preview (INV-047).
        UpdateDiagramSource();

        // An edit inside a Code Block changes what its code means; re-color it once the typing
        // settles (INV-064).
        ScheduleReHighlightAtCaret(e.UndoAction);

        // The edited text may have gained or lost Matches; keep the highlights current. A Replace All
        // batch is the exception — it is iterating the Match ranges, and Recomputes once at the end.
        if (IsFindActive && !_isReplacing)
        {
            RecomputeMatches();
        }
    }

    // The blocks an edit changed: those its reported changes touch, plus the blocks the caret and the
    // selection sit in — a formatting change made through the selection is not always reported as a
    // change at all, but it is always made where the selection is (INV-094).
    private void MarkCaptureChanges(TextChangedEventArgs e)
    {
        if (Document is not { } document)
        {
            return;
        }

        var changed = new List<Block>(ChangedBlocks.Of(document, e.Changes));
        var first = ChangedBlocks.TopLevelBlockAt(document, Selection.Start, LogicalDirection.Forward);
        var last = ChangedBlocks.TopLevelBlockAt(document, Selection.End, LogicalDirection.Backward) ?? first;
        for (var block = first ?? last; block is not null; block = block.NextBlock)
        {
            changed.Add(block);
            if (block == last)
            {
                break;
            }
        }

        if (ChangedBlocks.TopLevelBlockAt(document, CaretPosition, LogicalDirection.Forward) is { } caretBlock)
        {
            changed.Add(caretBlock);
        }

        _incrementalCapture.MarkChanged(changed);
    }

    private void MutateVisualDocument(Action mutate)
    {
        _isSynchronising = true;
        try
        {
            mutate();
        }
        finally
        {
            _isSynchronising = false;
        }
    }

    private static string HeadingText(Block block) =>
        new TextRange(block.ContentStart, block.ContentEnd).Text.Trim();

    private static int? LevelOf(Block block) =>
        block is Paragraph { Tag: HeadingRole role } ? role.Level : null;
}
