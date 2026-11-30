# Invariants

The rules that must **always** hold true in the LiveMarkDownEditor domain. These are
**authoritative**: each invariant must be enforced inside the domain model and covered by at least
one xUnit + Shouldly test.

Use the terms defined in [UbiquitousLanguage.md](UbiquitousLanguage.md).

> Status: living document. Add invariants as the domain grows. Add the rule here first, then write
> a failing test, then implement.

## Format

Each invariant has a stable identifier (`INV-###`), a statement, and a note on how it is enforced
and tested.

## Invariants

### INV-001 — A Markdown Document always has non-null source text
- **Statement:** A Markdown Document's source text is never `null`. An empty document is represented
  by an empty string, not `null`.
- **Enforced by:** Constructor guard on the Markdown Document.
- **Tested by:** `MarkdownSourceTests.Construct_GivenNullText_ThrowsAndPreservesInvariant`,
  `MarkdownDocumentTests.Construct_GivenNullSource_ThrowsAndPreservesInvariant`.

### INV-002 — Rendering is deterministic
- **Statement:** Rendering the same Markdown Document source text always produces the same Rendered
  Output.
- **Enforced by:** The `IMarkdownRenderer` port contract; the Markdig adapter is a pure function
  of the source text over a fixed pipeline with no per-render state.
- **Tested by:** `MarkdigMarkdownRendererTests.Render_GivenSameSourceTwice_ProducesIdenticalOutput_INV002`.

### INV-003 — Projecting is deterministic
- **Statement:** Projecting the same Markdown Document source text against the same Base Directory
  always produces the same Visual Document. Project has no hidden state.
- **Enforced by:** Pure Project operation driven solely by its two inputs — the source text and the
  Base Directory (`MarkdownToFlowDocumentProjector`).
- **Tested by:** `WysiwygRoundTripTests.RoundTrip_IsIdempotent_INV005` (a deterministic Project is a
  precondition of the stable Round-Trip). _(Dedicated projection-determinism test to be added as
  more constructs land.)_
- **Note:** The Base Directory is the second input because an Image's source may be a relative path,
  which names a file only in relation to the Markdown Document that references it — `![](cat.png)`
  is a different picture in a different folder. It is an explicit *input*, not hidden state: the
  same text and the same Base Directory always project alike. Projection stays synchronous and pure
  regardless of what an Image's source resolves to; a remote Image's pixels arrive afterwards,
  through WPF's own decoding, and change no part of the Visual Document's structure.

### INV-004 — A Round-Trip preserves semantic content
- **Statement:** For any supported Markdown Document, Capturing its Projected Visual Document yields
  source text that is semantically equal to the original — it renders to the same Rendered Output.
  Formatting is expressed through the Visual Document, never as literal Markdown syntax the user can
  see. (Fidelity is guaranteed only for the currently supported set of Markdown constructs; support
  grows one tested construct at a time.)
- **Enforced by:** Project and Capture being inverse transformations over the supported constructs.
- **Tested by:** `WysiwygRoundTripTests.RoundTrip_PreservesSemantics_INV004` (verified against the
  `MarkdigMarkdownRenderer` HTML oracle). Currently supported: headings, paragraphs, bold, italic,
  strikethrough, inline code, Unordered and Ordered Lists (with nesting), links, autolinks, images,
  block quotes, fenced and indented code blocks, thematic breaks (horizontal rules), GFM tables
  (with column alignment), task-list items, hard line breaks, Footnotes (INV-065), and Definition
  Lists (INV-066).

### INV-005 — Capture is idempotent over Round-Trips
- **Statement:** Once a Markdown Document has been Round-Tripped, Round-Tripping the result again
  produces identical source text. Capture converges — repeated Round-Trips never keep mutating the
  document (no whitespace drift, no escaping churn).
- **Enforced by:** Capture emitting normalised, canonical Markdown (`FlowDocumentToMarkdownCapturer`).
- **Tested by:** `WysiwygRoundTripTests.RoundTrip_IsIdempotent_INV005`.

### INV-006 — A Conflict never silently discards either side
- **Statement:** When an External Change to the Watched File **that changes content** (INV-026) is
  detected while the Editor Session has unsaved edits, a Conflict is raised and surfaced to the user
  for a decision. Neither the on-disk contents nor the unsaved edits are overwritten without an
  explicit choice.
- **Enforced by:** `ExternalChangeReconciler.Reconcile` and the Editor Session's
  `HandleExternalChangeAsync`, which raise a Conflict (rather than applying disk contents) when
  unsaved edits exist, and never overwrite without an explicit Keep/Reload choice.
- **Tested by:** `ExternalChangeReconcilerTests.Reconcile_WithUnsavedEdits_RaisesConflict_INV006`,
  `EditorSessionViewModelTests.ExternalChange_WithUnsavedEdits_RaisesConflict_AndKeepsEdits_INV006`.

### INV-007 — With no unsaved edits, an External Change reloads live
- **Statement:** When the Watched File changes in content (INV-026) and the Editor Session has **no**
  unsaved edits, the Markdown Document (and therefore the Visual Document) is updated to the new
  on-disk contents without prompting. This is the "live update by any user, including AI" behaviour.
- **Enforced by:** External-change reconciliation applying disk contents directly when the session
  is clean.
- **Tested by:** `ExternalChangeReconcilerTests.Reconcile_WithNoUnsavedEdits_ReloadsFromDisk_INV007`,
  `EditorSessionViewModelTests.ExternalChange_WhenSessionClean_ReloadsLive_INV007`.

### INV-008 — The Active Session tracks the open Editor Sessions
- **Statement:** A Workspace has exactly one Active Session while it holds any open Editor Sessions,
  and the Active Session is always one of those open Sessions. It opens with a single empty Editor
  Session. The Workspace **may become empty**: closing the last Tab leaves it with no open Editor
  Session and a `null` Active Session (it does **not** re-seed a fresh Tab), and the editing area
  shows the Empty-Workspace Placeholder. Opening or creating a document adds a Tab and makes it the
  Active Session again.
- **Enforced by:** `WorkspaceViewModel` — it creates an initial Editor Session in its constructor,
  keeps `ActiveSession` referencing an open Session (moving it to a neighbour when the Active Tab is
  closed), and sets `ActiveSession` to `null` when the last Tab is closed rather than re-seeding.
- **Tested by:** `WorkspaceViewModelTests.Constructor_StartsWithOneEmptyActiveSession_INV008`,
  `WorkspaceViewModelTests.Close_LastTab_LeavesWorkspaceEmpty_INV008`.

### INV-009 — A Watched File is open in at most one Editor Session
- **Statement:** The same Watched File is never open in two Tabs at once. Opening a file that is
  already open in the Workspace activates its existing Editor Session rather than creating a
  duplicate Tab.
- **Enforced by:** `WorkspaceViewModel.Open`, which matches the chosen path against the open Editor
  Sessions' Watched Files and activates the match instead of loading a second copy.
- **Tested by:** `WorkspaceViewModelTests.Open_WhenFileAlreadyOpen_ActivatesExistingTab_INV009`.

### INV-010 — Closing an Editor Session never silently discards unsaved edits
- **Statement:** When an Editor Session with unsaved edits is closed, the user is asked to Save,
  Discard, or Cancel. Cancel aborts the close and keeps the Tab; Save persists before closing;
  Discard closes without saving. Unsaved edits are never dropped without an explicit choice. (This
  is the close-time counterpart of INV-006.)
- **Enforced by:** `WorkspaceViewModel.CloseSession` via the `IUnsavedEditsPrompt` port.
- **Tested by:** `WorkspaceViewModelTests.Close_WithUnsavedEdits_Save_Persists_INV010`,
  `WorkspaceViewModelTests.Close_WithUnsavedEdits_Discard_Closes_INV010`,
  `WorkspaceViewModelTests.Close_WithUnsavedEdits_Cancel_KeepsTab_INV010`.

### INV-011 — Folding is a view-only operation
- **Statement:** Folding a Section hides its Section Body in the Visual Document but never changes
  the Markdown Document. Capturing the Visual Document yields identical Markdown source text whether
  or not any Section is Folded — a Fold hides a Section Body without removing it from the document's
  content. Only a Section Heading can be Folded; a non-heading block has no Section to Fold. Collapse
  All and Expand All are Folds applied across every Section and are equally view-only; the Editor
  Gutter (Line Numbers and Fold Toggles) is presentation-only and likewise never changes the
  Markdown Document.
- **Enforced by:** `MarkdownRichEditor` folding, which retains each Folded Section Body and Captures
  the full logical block sequence (visible blocks with Folded bodies spliced back in), so Capture is
  unaffected by fold state — including `CollapseAllFolds` / `ExpandAllFolds`. Section boundaries are
  computed by the pure `SectionMap`. The `EditorGutter` only reads the editor's blocks and fold state;
  it never mutates the document.
- **Tested by:** `MarkdownRichEditorTests.Fold_DoesNotChangeCapturedMarkdown_INV011`,
  `MarkdownRichEditorTests.CollapseAllFolds_DoesNotChangeCapturedMarkdown_INV011`,
  `SectionMapTests.FindBody_*`.

### INV-012 — The Outline and Navigation are view-only
- **Statement:** Building the Outline, showing or hiding the Navigation Panel, and Navigating to a
  Section Heading never change the Markdown Document. The Outline lists exactly the Active Session's
  Section Headings in document order — every one of them, including headings inside a Folded Section
  Body — and Navigating selects and scrolls to a Section Heading (Unfolding its enclosing Section
  first if needed) without altering the source text. Collapsing or Expanding an Outline Entry only
  hides or shows nested Outline Entries within the Navigation Panel — it changes neither the Markdown
  Document nor any Fold state in the Visual Document. Capturing the Visual Document yields identical
  Markdown source text before and after any Outline, Navigation, or Collapse/Expand action. (This is
  the Outline/Navigation counterpart of INV-011.)
- **Enforced by:** `MarkdownRichEditor.Outline` reading the full logical block sequence (so Folded
  headings are still listed) and `MarkdownRichEditor.Navigate` only Unfolding, selecting, and
  scrolling — never mutating the logical document. The `OutlinePanel` and its visibility toggle
  (`SideDockViewModel.IsNavigationTabVisible`, which docks the Navigation Panel as a tab — INV-046)
  only read the editor's Outline and drive Navigate;
  Collapse/Expand is computed by the pure `OutlineView` and applied to panel-only view state, never
  touching the editor.
- **Tested by:** `MarkdownRichEditorTests.Navigate_DoesNotChangeCapturedMarkdown_INV012`,
  `MarkdownRichEditorTests.Outline_ListsHeadingsInsideFoldedSections_INV012`,
  `OutlineViewTests.VisibleEntries_UnderCollapsedAncestor_AreHidden`.

### INV-013 — The Source Panel and the Visual Document share one Markdown Document
- **Statement:** The Source Panel and the Visual Document are two views of the *same* Markdown
  Document source text and never diverge. Editing the Source Panel edits the source directly, which
  Projects an updated Visual Document; editing the Visual Document Captures back into the source,
  which the Source Panel reflects. A change originating in one view is never echoed back to re-edit
  the other (no feedback loop), and after either edit both views represent identical Markdown source
  text.
- **Enforced by:** Both views binding two-way to the single canonical `EditorSessionViewModel.Markdown`
  source text, and the `MarkdownRichEditor` re-entrancy guard (`_isSynchronising` / `_lastCaptured`)
  that projects an incoming source change and captures an outgoing edit without the two directions
  echoing each other.
- **Tested by:** `MarkdownRichEditorTests.AssigningSource_ProjectsVisualDocument_AndVisualEdit_UpdatesSource_INV013`.

### INV-014 — Toggling the Source Panel is view-only
- **Statement:** Showing or hiding the Source Panel never changes the Markdown Document. The Source
  Panel is hidden until the user toggles it on, and toggling it alters neither the Active Session's
  source text nor any Fold, Outline, or Navigation state. (This is the Source Panel counterpart of
  INV-011/012.)
- **Enforced by:** `WorkspaceViewModel.IsSourcePanelVisible` and `ToggleSourcePanelCommand`, which
  drive only presentation state and never touch any Editor Session's Markdown. What hiding the panel
  does to the space it occupied is INV-056's: its Panel Column gives every pixel back.
- **Tested by:** `WorkspaceViewModelTests.Constructor_StartsWithSourcePanelHidden_INV014`,
  `WorkspaceViewModelTests.ToggleSourcePanel_TogglesVisibility_WithoutChangingDocument_INV014`.

### INV-015 — Scroll Sync is proportional and view-only
- **Statement:** While both the Visual Document and the Source Panel are shown, scrolling either view
  scrolls the other to the same **proportional** position — the same fraction of its scrollable
  height — in both directions. The mapping is proportional, not line-for-line: offset `0` maps to
  offset `0`, the maximum scroll of one maps to the maximum scroll of the other, and a view with no
  scrollable content (its content fits) leaves its partner unmoved rather than dividing by zero.
  Scroll Sync moves viewports only and never changes the Markdown Document.
- **Enforced by:** The pure `ProportionalScroll` calculation (a function of the source offset and the
  two scrollable heights, guarded against a zero scrollable height) and the `ScrollSync` behaviour,
  which wires the two views' scroll events to that calculation and only moves viewports (it never
  touches any Editor Session's Markdown).
- **Tested by:** `ProportionalScrollTests.*`.

### INV-016 — Find is view-only
- **Statement:** Finding a query, highlighting its Matches, moving the Current Match with Find Next
  / Find Previous, and opening or closing the Find Bar never change the Markdown Document. Find is a
  read-only overlay on the Visual Document: it computes Matches from a snapshot of the document's
  text and highlights, scrolls, and selects, but the Captured Markdown source text is identical
  before and after any Find. Replacing a Match (INV-022) is a separate operation and is not part of
  Find: locating a Match never edits, and only Replace and Replace All do.
- **Enforced by:** The pure `MatchFinder` (which computes ordered, non-overlapping Matches from a
  text snapshot with no reference to the document), the pure `MatchScanner` (which maps those
  Matches onto a Visual Document as ranges and only reads it), the `FindHighlightAdorner` (which
  only draws), and Find state (`FindQuery`, Current Match, Find Bar visibility) being
  presentation-only on the `MarkdownRichEditor` Control — none of it feeds back into Capture.
- **Tested by:** `MatchFinderTests.*`, `MatchScannerTests.*`,
  `MarkdownRichEditorTests.Find_DoesNotChangeCapturedMarkdown_INV016`.

### INV-017 — Code Shading is view-only
- **Statement:** Drawing Code Shading behind the Code Blocks and Code Spans of the Visual Document
  never changes the Markdown Document. Code Shading is a read-only overlay: it computes its Code
  Regions from the document and only paints behind them, so the Captured Markdown source text is
  identical before and after Code Shading is drawn or recolored. Because the shading is an overlay
  rather than each code element's own background, recoloring it for a theme change repaints without
  re-formatting the Visual Document. (This is the Code-Shading counterpart of INV-016.)
- **Enforced by:** The pure `CodeShadingScanner` (which computes the ordered Code Regions from a
  Visual Document with no reference back to the source), the `CodeShadingAdorner` (which only draws),
  and the projector tagging code but assigning it no `Background` — the shade lives solely in the
  overlay. None of it feeds back into Capture.
- **Tested by:** `CodeShadingScannerTests.*`,
  `MarkdownToFlowDocumentProjectorTests.CodeElements_CarryNoBackground_SoShadingCannotReflow_INV017`,
  `MarkdownRichEditorTests.CodeShading_DoesNotChangeCapturedMarkdown_INV017`.

### INV-018 — A Formatting Action Captures to canonical Markdown
- **Statement:** Applying a Formatting Action (Toggle Strikethrough, Toggle Code, Set Heading Level,
  Insert Link, Insert Image, Toggle Block Quote, Insert Table, Add Row, Add Column, Remove Row,
  Remove Column, Toggle Unordered List, Toggle Ordered List, Toggle Task List, Insert Footnote,
  Toggle Definition List) edits the Visual
  Document using the
  same tagged elements a Project produces, so the Captured source text is canonical Markdown:
  Round-Tripping it preserves its semantics (INV-004) and converges (INV-005). A Formatting Action
  never corrupts the document — after it runs, the Visual Document and the Markdown Document still
  describe the same content.
- **A delimiter hugs its text.** `**bold **` and `~~struck ~~` do not close in Markdown: a closing
  delimiter preceded by whitespace is not right-flanking, so it emits literal asterisks or tildes
  rather than emphasis. `` `fast `now `` and `[docs ](url)here` do close, but shade or link the
  separator and leave the next word butted against it. A user selecting a word by double-click or
  Ctrl+Shift+Right takes its trailing space with it, so the whitespace surrounding a delimited span is
  kept **outside** the delimiters (`one ~~two~~ three`, never `one ~~two ~~three`). This holds in both
  directions: Capture hoists such whitespace out when it emits, and Toggle Code, Insert Link and Insert
  Image — which rebuild the selected text rather than setting a property on it — narrow the selection
  to its non-whitespace core first, so the Visual Document does not show the space inside the markup
  either. Whitespace alone carries no emphasis and is emitted bare; a Code Span, which may legitimately
  hold nothing but whitespace, keeps its backticks. Without this the Markdown would say "literal
  tildes" where the Visual Document says "struck through" — the two would stop describing the same
  content.
- **A fence replaces only whole top-level paragraphs.** Toggle Code makes a Code Block out of the
  paragraphs the selection touches, and a fence can only stand where a top-level block does. Inside a
  List, a Block Quote, or a Table the top-level block is the List, quote, or Table itself, so replacing
  it would swallow every sibling item, line, and cell — along with the bullets and column separators
  that hold them apart, which `TextRange.Text` hands back as literal `"•\t"` text. There Toggle Code
  makes a Code Span instead: one per line it touches, since a Code Span may not straddle a line break.
  The action is bounded by what Markdown can express, exactly as Toggle Block Quote is bounded to whole
  blocks (INV-028).
- **A selection that ends at the document's edge still ends in a block.** Select All leaves the
  selection's end at the Visual Document's own edge, which is inside no block — its parent is the
  `FlowDocument` itself. A block-spanning action (Toggle Code, Toggle Block Quote, Toggle Unordered /
  Ordered List) that asks only "which block is this position in" reads that as "the selection ends
  nowhere" and either declines to run or runs on the first block alone, so Ctrl+A followed by the
  toolbar button silently does nothing — or, for Toggle Code, leaves backticked lines where a fence
  belongs. A position between blocks is resolved to the block it borders: forward for the block a
  selection starts in, backward for the one it ends in.
- **Text is read from the runs, never from `TextRange.Text`, when it is about to be written back.** A
  range that starts at a List Item's first insertion position reads that item's bullet back as literal
  `"•\t"`, so an action that rebuilds the selected text would type the marker into the document as
  content — a Code Span or Link that says `•\tbeta item`. `VisualDocumentTraversal.TextIn` walks the
  range's own runs, taking only what the user really selected.
- **Enforced by:** The Formatting Actions on `MarkdownRichEditor` composing the identical roles the
  Projector emits (`InlineSemantic.Code`, `InlineSemantic.Strikethrough`, `HeadingRole`,
  `BlockSemantic.Quote`, `LinkRole`, `ImageRole`, `CodeBlockRole`, `TableRole`, `TaskMarkerRole`)
  through the shared `CodeFormatting` / `HeadingFormatting` / `InlineFormatting` / `QuoteFormatting` /
  `LinkFormatting` / `TableEditing` / `ListFormatting` / `TaskMarkerEditing` helpers, so Capture
  treats user-applied formatting and loaded formatting uniformly. A List carries no role of its own —
  its kind rides on the WPF `List`'s own `MarkerStyle` — so the Projector composes a List through
  `ListFormatting.ApplyList` and a Task Marker through `TaskMarkerEditing.CreateMarker`, the same
  seams the Formatting Actions use (mirroring `CodeFormatting.ApplyCodeSpan` / `TableEditing.WrapCell`).
  The whitespace-hoisting half of the delimiter rule lives in the Capturer's `Hug`, so it holds for
  every delimited span alike — including the bold and italic actions that predate it; the
  narrow-the-selection half lives in `VisualDocumentTraversal.WithoutSurroundingWhitespace`, which
  `CodeFormatting` and `LinkFormatting` both apply before they rebuild the selected text.
  `CodeFormatting.Toggle` chooses its path from the paragraphs the selection touches, taking the fence
  only when every one of them sits directly in the `FlowDocument` — and spanning the fence across
  exactly those paragraphs, so a Select All fences the whole document and a selection that merely stops
  at the next block's start does not reach into it. `VisualDocumentTraversal.TopLevelBlockOf` resolves
  a position that lies between blocks to the one it borders in the direction asked for, which is what
  lets `QuoteFormatting` and `ListFormatting` span a Select All too.
- **Tested by:** `MarkdownRichEditorToggleCodeTests.*_INV018`,
  `MarkdownRichEditorTableTests.*_INV018`, `MarkdownRichEditorListTests.*_INV018`,
  `MarkdownRichEditorHeadingTests.*_INV018`, `MarkdownRichEditorQuoteTests.*_INV018`,
  `MarkdownRichEditorStrikethroughTests.*_INV018` — in particular
  `ToggleStrikethrough_WithTrailingSpaceInSelection_KeepsTheSpaceOutsideTheDelimiters_INV018`,
  `ToggleBold_WithTrailingSpaceInSelection_KeepsTheSpaceOutsideTheDelimiters_INV018`,
  `ToggleCode_WithTrailingSpaceInSelection_KeepsTheSpaceOutsideTheDelimiters_INV018`,
  `MarkdownRichEditorLinkTests.InsertLink_WithTrailingSpaceInSelection_KeepsTheSpaceOutsideTheLink_INV018`,
  `ToggleCode_WithSelectionInsideAListItem_MakesACodeSpan_AndLeavesTheListIntact_INV018` (and its
  Block Quote and Table siblings),
  `ToggleCode_WithTheWholeDocumentSelected_MakesCodeBlock_INV018`,
  `ToggleCode_WithIndentedLines_KeepsTheIndentation_INV018`,
  `ToggleBlockQuote_WithTheWholeDocumentSelected_QuotesEveryBlock_INV028`,
  `ToggleUnorderedList_WithTheWholeDocumentSelected_MakesOneListItemPerParagraph_INV023`, and
  `WysiwygRoundTripTests.Capture_CodeSpanWithSurroundingWhitespace_KeepsTheBackticksAgainstItsText_INV018`.

### INV-019 — A Table stays rectangular
- **Statement:** Every row of a Table has exactly one cell per column, and the Table's per-column
  alignments list exactly one alignment per column. Insert Table creates such a Table; Add Row mints
  its new row at the Table's column count; Add Column extends every row — header and body — by one
  cell; Remove Row drops one whole row; Remove Column drops that column's cell from every row —
  header and body — and its alignment with it. No Table operation ever leaves a ragged Table.
- **A Table always keeps a header row and at least one column.** A GFM pipe table is nothing without
  its header and delimiter rows, so the two shrinking actions stop short of destroying the Table
  rather than producing source that no longer parses as one: **Remove Row is unavailable while the
  caret is in the header row**, and **Remove Column is unavailable while the Table has only one
  column**. Shrinking a Table is bounded by what Markdown can express, exactly as Toggle Block Quote
  is bounded to whole blocks (INV-028) — the action is offered only where the result is still a
  Table. Removing the Table itself is a deletion, not a Table operation.
- **Enforced by:** The `TableEditing` helper, which derives the new row's width from the Table's
  columns and inserts a cell into every row when adding a column, updating the `TableRole` alignments
  in the same operation; and, for the shrinking actions, `TableEditing.CanRemoveRow` /
  `CanRemoveColumn` — the same predicates that gate the commands' `CanExecute`, so an action that
  would ruin the Table is greyed out rather than refused after the fact.
- **Tested by:** `MarkdownRichEditorTableTests.AddRow_MatchesColumnCount_INV019`,
  `MarkdownRichEditorTableTests.AddColumn_ExtendsEveryRow_INV019`,
  `MarkdownRichEditorTableTests.RemoveRow_LeavesEveryRowRectangular_INV019`,
  `MarkdownRichEditorTableTests.RemoveColumn_ShrinksEveryRow_INV019`,
  `MarkdownRichEditorTableTests.RemoveColumn_PreservesRemainingColumnAlignments_INV019`,
  `MarkdownRichEditorTableTests.RemoveRow_CannotExecute_WhenCaretIsInTheHeaderRow_INV019`, and
  `MarkdownRichEditorTableTests.RemoveColumn_CannotExecute_WhenTableHasOneColumn_INV019`.

### INV-020 — A Startup Document opens in the one running Workspace
- **Statement:** Launching the editor with a Startup Document opens that file into the Workspace at
  startup. If the editor is already running, the Startup Document is forwarded to the running
  instance — whose Workspace opens it, or activates its existing Tab (INV-009) — and no second
  editor window appears (Single Instance). The holder is reachable the moment it starts listening —
  a launch that forwards while the holder is still starting up is heard, not dropped. Either way the
  Folder Panel opens on the folder the Startup Document lives in (INV-089); a launch that opens one
  does not reopen the previous run's Tabs (INV-090).
- **Enforced by:** `StartupArguments` (parsing the Startup Document from the command line),
  `WorkspaceViewModel.OpenPathAsync` (the same dedupe-and-load path the file picker uses), and the
  `SingleInstanceGuard` (a named mutex plus named pipe that forwards the path to the first instance) —
  whose `Listen` opens the pipe on the calling thread before it returns, so the holder never advertises
  itself through the mutex while its pipe is still waiting to be scheduled — wired together in the
  composition root (`Program`).
- **Tested by:** `StartupArgumentsTests.*`,
  `WorkspaceViewModelTests.OpenPath_WhenFileAlreadyOpen_ActivatesExistingTab_INV009_INV020`,
  `SingleInstanceGuardTests.*_INV020` (including
  `Listen_MakesTheHolderReachableBeforeItReturns_INV020`, which forwards with no connect timeout at
  all).

### INV-021 — Viewing the Conflict Difference is view-only and deterministic
- **Statement:** Computing a Conflict Difference is a pure, deterministic function of the two sides —
  the same session text and disk text always yield the same Difference Lines — and every line of both
  sides is accounted for: the Unchanged and Session Only lines are exactly the session's lines in
  order, and the Unchanged and Disk Only lines are exactly the disk's lines in order. Showing or
  hiding the Conflict Difference (View Difference) never changes the Markdown Document, the Watched
  File, or the Conflict itself: both sides are retained, unchanged, until the user resolves the
  Conflict with an explicit choice (INV-006), and resolving it hides the difference.
- **Enforced by:** The pure static `ConflictDifference.Compute` (Domain — no I/O, no state), and the
  Editor Session's View Difference state (`ViewDifferenceCommand`, `IsDifferenceVisible`,
  `DifferenceLines`) driving only presentation, with the conflicting disk text retained until
  `ClearConflict`.
- **Tested by:** `ConflictDifferenceTests.Compute_GivenSameInputsTwice_YieldsIdenticalLines_INV021`,
  `ConflictDifferenceTests.Compute_AccountsForEveryLineOfBothSides_INV021`,
  `EditorSessionViewModelTests.ViewDifference_ShowsDifference_WithoutChangingMarkdownOrConflict_INV021`.

### INV-022 — Replace is a real edit that Captures to canonical Markdown
- **Statement:** Replace swaps the Current Match for the Replacement; Replace All swaps every Match
  for it. Both are real edits (the counterpart of Find's INV-016 view-only guarantee), and both edit
  the Visual Document, so the result Captures as canonical Markdown: Round-Tripping it preserves its
  semantics (INV-004) and converges (INV-005). Three rules bound the edit:
  - **The Replacement is inserted verbatim** — exactly as typed, never adapting its case to the Match
    it replaces (a Match is found case-insensitively, but a Replacement is not rewritten to suit it).
    It inherits the Match's formatting when the Match *has* one: replacing a word inside bold text
    leaves it bold. A Match spanning a formatting boundary has no single formatting to inherit, so
    its Replacement is plain. An empty Replacement deletes the Match.
  - **Replace All spans the whole Markdown Document.** Because Find searches only the visible Visual
    Document, Replace All Unfolds every Folded Section first (INV-011, view-only) and re-finds, so an
    occurrence hidden inside a Folded Section Body is replaced rather than silently left behind.
  - **Replace All terminates.** It replaces exactly the Matches present when it is invoked, so a
    Replacement that contains the query does not re-match and cannot cascade.
- **Enforced by:** `MatchReplacer`, the one seam a Replacement goes through — Replace, Replace All,
  and a Spelling Suggestion correcting a Misspelling (`MarkdownRichEditor.CorrectMisspelling`) all
  swap a span for text through it, which is what makes the three inherit formatting identically. A
  Match lying wholly inside one `Run` is replaced by inserting the Replacement into that Run *first*
  and deleting the Match only afterwards, so the Run — and the `Bold`, `Italic`, Code Span, or
  Strikethrough element above it — is never empty and is kept whole. Assigning `TextRange.Text` on its
  own would not do, because a deletion that runs first costs the formatting two ways: emptying the Run
  removes it and takes the element above it along, and stopping at the Run's first character leaves the
  insertion point on its boundary, where WPF resolves formatting from the *preceding* content instead.
  Both came out plain — correcting a bolded word mid-sentence dropped it out of the bold. A Match that
  spans a formatting boundary lies in no single Run, so it falls to `TextRange.Text` and flattens —
  which is exactly the rule above. And `MarkdownRichEditor`'s
  `ReplaceCurrentMatch` / `ReplaceAllMatches`, which Unfold before Replacing All and iterate a
  snapshot of the Match ranges taken before the first edit. The edit then flows through the same
  `OnTextChanged` → Capture path as any other edit, which is what makes the Captured source
  canonical. Replace All's availability (`CanReplaceAll`) turns on the query alone and never on the
  Match count: Find cannot see into a Folded Section, so gating the command on the count would
  disable it in precisely the case this invariant exists to cover.
- **Tested by:** `MarkdownRichEditorReplaceTests.*_INV022`, in particular
  `ReplaceAll_CapturesCanonicalMarkdown_ThatRoundTrips_INV022` (anti-corruption),
  `ReplaceAll_UnfoldsFoldedSections_SoNoMatchIsMissed_INV022`,
  `ReplaceAll_WhenReplacementContainsQuery_ReplacesOnlyTheOriginalMatches_INV022` (termination),
  `Replace_MatchAtTheStartOfFormattedText_InheritsThatFormatting_INV022`,
  `Replace_MatchIsTheWholeFormattedSpan_InheritsThatFormatting_INV022` and
  `ReplaceAll_WithMatchesInOneFormattedSpan_ReplacesEveryOne_INV022` (the Run-boundary case, the
  emptied-Run case, and that replacing one Match in a Run leaves the others' ranges intact); and
  `MarkdownRichEditorSpellingCorrectionTests.*_INV022` (a Spelling Suggestion inherits the
  Misspelling's formatting wherever in the formatted span the Misspelling sits — including when the
  Misspelling *is* the whole span, a single bolded word — Captures canonical Markdown that
  Round-Trips, and ignores a range left over from a replaced document).

### INV-023 — A List Toggle preserves its List Items' content
- **Statement:** Toggle Unordered List, Toggle Ordered List, and Toggle Task List change a List's
  *kind* or its Task Markers — never the content of its List Items. Four rules bound them:
  - **Content survives every toggle.** Turning paragraphs into a List, a List back into paragraphs,
    or an Unordered List into an Ordered one preserves each item's text, its inline formatting, and
    the order of the items. One paragraph becomes one List Item, and one List Item becomes one
    paragraph.
  - **The two List kinds toggle between each other, never off through each other.** Toggle Ordered
    List applied to an Unordered List makes it Ordered (and vice versa); only the *same* kind's
    toggle turns a List back into paragraphs. So a List is never silently destroyed by reaching for
    the other kind.
  - **A Task Marker exists only on a List Item.** Applied outside a List, Toggle Task List makes the
    selected paragraphs an Unordered List first and then marks them — it never refuses the action.
    Turning a Task List back into paragraphs removes its Task Markers with it: no Task Marker can
    outlive the List Item that carries it.
  - **Toggle Task List is all-or-nothing over the selection.** It removes the Task Markers only when
    every selected List Item already carries one; otherwise it gives an unchecked Task Marker to
    those that lack one, so a partly-marked selection converges on marked rather than flip-flopping.
  - **A Task Marker's checkbox is its List Item's marker.** An Unordered List whose every item is a
    task item shows no bullet — a bullet beside a checkbox is one marker too many. It regains its
    bullets the moment any item is not a task item, because WPF gives a List one marker for all of
    its items and the unmarked items would otherwise be left with no marker at all. An Ordered Task
    List keeps its numbers. This is presentation only: it never changes the Captured source text.
  - **A Task List continues across a paragraph break.** Breaking the line in a task item gives the
    new List Item its own unchecked Task Marker, the way a bullet or a number carries to the next
    item — the new item is a task item, so the List does not regain its bullets. A Task Marker's
    checked state never carries: the new item always starts unchecked.
  - **A Task Marker's Run never swallows the item's text.** The marker is ordinary editable text and
    the caret legitimately sits inside its Run — a new task item's marker is its only inline, so WPF
    normalises the caret into it and the first thing typed lands there. Capture emits the marker from
    its role, and must emit whatever that Run holds beyond the checkbox glyph as the item's text.
    Otherwise a label the user can see on screen would never reach the Markdown Document.
- **Enforced by:** The `ListFormatting` helper, which composes its List through the same
  `ApplyList` seam the Projector uses (INV-018) and **moves each item's existing paragraph** into the
  List (and back out again) rather than re-creating it from text — so inline formatting cannot be
  flattened by a toggle. `ListFormatting.RefreshTaskMarkerStyle` is the one place the bullet rule
  lives, applied by the Projector and by every List Formatting Action alike; Capture tells an Ordered
  List from an Unordered one by `MarkerStyle == Decimal`, and `None` is not `Decimal`, so dropping the
  bullet cannot change the captured marker. `ListFormatting.TryContinueTaskList` leaves the paragraph
  break itself to WPF's `EditingCommands.EnterParagraphBreak` — which carries inline formatting across
  the break correctly — and `MarkContinuedTaskItem` then supplies the one thing WPF cannot know about,
  the new item's Task Marker, in the same `BeginChange` unit so one undo takes the whole new item back.
- **Tested by:** `MarkdownRichEditorListTests.*_INV023`. The paragraph break runs through a WPF editing
  command that needs a focused editor and so does nothing in a headless test; the tests cover the rule
  that marks the item the break creates, and Enter itself is verified by driving the real app.

### INV-024 — Toggle Task Marker flips only that Task Marker's state
- **Statement:** Clicking a Task Marker's checkbox toggles it between unchecked (`[ ]`) and checked
  (`[x]`) and changes nothing else: its List Item's content, its List's kind and numbering, and every
  other List Item are left exactly as they were. It is a real edit — the Captured source text differs
  in precisely that one marker — and it Captures as canonical Markdown, so Round-Tripping the result
  preserves its semantics (INV-004) and converges (INV-005). Toggling is reachable **only** by
  clicking a Task Marker itself: a click anywhere else in the Visual Document places the caret as it
  always has and never toggles a marker. The pointer says so before the click: over a Task Marker's
  checkbox it is a hand, and everywhere else the editor's I-beam. Because a Task Marker's checked state is carried by its role
  rather than by the glyph the user sees, a toggle updates both together — the glyph and the role can
  never disagree about whether the task is checked.
- **Enforced by:** `TaskMarkerEditing`, which resolves the clicked position to a `TaskMarkerRole`-tagged
  `Run` (returning without an edit when the click is not on one) and replaces both that `Run`'s `Tag`
  and its glyph in a single `BeginChange`/`EndChange` unit, and `MarkdownRichEditor.OnPreviewMouseLeftButtonDown`,
  which only forwards the click and lets it fall through to normal caret placement otherwise;
  `MarkdownRichEditor.PointerCursorAt`, which the editor's cursor query asks through the same hit-test.
- **Tested by:** `MarkdownRichEditorTaskMarkerTests.*_INV024`.

### INV-025 — A Conflict Difference compares Canonical Markdown
- **Statement:** The two sides a Conflict Difference compares are the **Canonical Markdown** of the
  Editor Session's unsaved source text and the Canonical Markdown of the Watched File's conflicting
  on-disk contents — each side Round-Tripped before it is compared. A difference of Markdown syntax
  style alone therefore never appears as a Difference Line: because Capture emits Canonical Markdown
  (INV-005), an edited Editor Session holds canonical source text, and a Watched File authored in
  another style would otherwise differ on every restyled line even where the two sides say the same
  thing. Every Difference Line shown is a difference of content, so View Difference answers the
  question a Conflict actually poses (INV-006) — what did the other writer change, and what would I
  lose — rather than burying it in formatting churn.
- **Consequence (accepted):** The Conflict Difference is a comparison of meaning, not of bytes. A line
  shown as Unchanged may still differ from the Watched File's own text, and resolving the Conflict
  with Keep My Edits then saving rewrites those lines to Canonical Markdown. The Conflict Difference
  does not claim to predict a save's byte-level output.
- **Enforced by:** `EditorSessionViewModel.RefreshDifference`, which Round-Trips both sides through
  its `IMarkdownRoundTrip` port before calling `ConflictDifference.Compute`; the `FlowDocumentRoundTrip`
  adapter realises the port as a Project immediately followed by a Capture. `Compute` itself stays pure
  and unaware — it compares whatever two sides it is given (INV-021).
- **Tested by:** `EditorSessionViewModelTests.ViewDifference_StillShowsARealChange_BesideChurn_INV025`,
  `FlowDocumentRoundTripTests.*_INV025`.
- **Note:** A Conflict Difference showing *every* line Unchanged is unreachable — INV-026 ignores a
  bytes-only External Change rather than raising a Conflict over it. Churn is therefore only ever
  seen beside a real change, which is what the test above pins.

### INV-026 — An External Change that changes no content is ignored
- **Statement:** An External Change whose new on-disk contents share the Editor Session's Canonical
  Markdown changes bytes but not content, and is acted on by neither INV-006 nor INV-007: no Conflict
  is raised, and no live reload occurs. This covers the Editor Session's own save (where the disk
  contents come to equal the session's source text outright) and any other writer restyling the
  Watched File — setext headings rewritten as ATX, `_` emphasis as `*`, blank-line spacing changed.
  It follows from INV-025: because a Conflict Difference compares Canonical Markdown, a Conflict
  raised by a bytes-only change would show every line Unchanged, demanding the user resolve a
  difference they cannot see. The rule is reached often, not rarely: Capture rewrites the *whole*
  Markdown Document as Canonical Markdown, so one keystroke in a Watched File authored in another
  style leaves an Editor Session that agrees with the file in content while differing from it in
  bytes on every restyled line.
- **Consequence (accepted):** The externally written bytes are not adopted — the Editor Session keeps
  its own source text, and a later save rewrites the Watched File as Canonical Markdown (INV-005).
  No content is discarded, so INV-006 holds: what is dropped is a styling of the same content, which
  the Editor Session would overwrite on its next save regardless.
- **Enforced by:** `EditorSessionViewModel.HandleExternalChangeAsync`, which returns before
  reconciling when the two sides share Canonical Markdown, Round-Tripping each through its
  `IMarkdownRoundTrip` port.
- **Tested by:** `EditorSessionViewModelTests.ExternalChange_ThatMatchesSession_IsIgnored_INV026`,
  `EditorSessionViewModelTests.ExternalChange_ThatOnlyRestylesTheWatchedFile_WhenSessionClean_IsIgnored_INV026`,
  `EditorSessionViewModelTests.ExternalChange_ThatOnlyRestylesTheWatchedFile_WithUnsavedEdits_RaisesNoConflict_INV026`.

### INV-027 — Set Heading Level changes a block's level, never its content
- **Statement:** Set Heading Level changes only the Heading Level of the block at the caret. Four rules
  bound it:
  - **Content survives.** Making a paragraph a Heading, changing a Heading's level, and turning a
    Heading back into a paragraph all preserve the block's text, its inline formatting, and its
    position in the document. One block goes in and the same block, relevelled, comes out.
  - **It sets, it does not toggle.** Choosing the level a Heading already has leaves it a Heading of
    that level, so the action is idempotent. Only **Paragraph** clears a Heading — a level is a value
    the user picks, so reaching for a level can never silently destroy the Heading.
  - **Paragraph is reachable as directly as a level.** Because the action does not toggle, Paragraph
    is a Heading's only exit, so it is never harder to reach than the levels it undoes: it leads the
    Heading Level Picker rather than trailing it, and carries the Ctrl+0 gesture beside the levels'
    Ctrl+1–Ctrl+6. An action with no way back that the user can find is an action they cannot undo.
  - **A Heading Level is always 1–6.** No other level is reachable: the Heading Level Picker offers
    exactly six, and Set Heading Level refuses any level outside 1–6 (Paragraph aside) rather than
    writing one. `#` repeats once per level, and a seventh `#` is not a heading in Markdown at all.
  - **A Heading is sized, never weighted.** The Heading a Set Heading Level produces is styled by the
    same seam the Projector uses, so it is distinguished by size alone — a bold weight would make
    Capture read the Heading's text as inline-bold and emit `# **text**` (INV-018).
  - **It reaches every paragraph a Heading can live in.** Markdown puts a Heading in two places: at
    the top level (`# Heading`) and inside a List Item (`- # Heading`). Set Heading Level relevels
    the caret's paragraph in either, at any nesting depth, leaving the surrounding List and its other
    Items untouched — a List Item is where a user writes a titled point, and the Heading Level Picker
    being dead there is the same action being unavailable for no reason the user can see. A **Table
    cell's** paragraph is not such a place (a GFM table cell holds inline content only), nor is a
    **Block Quote's** or a **Definition Description's**, whose paragraphs sit in a Section; a **Code
    Block** is a paragraph, but its text is code, and relevelling one would turn its first line into
    prose. A Heading inside a List Item is not a Section Heading: the Outline lists and Folding folds
    the document's top-level blocks, so a Heading buried in a list is neither listed nor foldable.
- **Enforced by:** The `HeadingFormatting` helper, which **relevels the caret's existing paragraph in
  place** — setting or clearing its `HeadingRole` and restyling it — rather than re-creating it from
  text, so inline formatting cannot be flattened by a change of level. `HeadingFormatting.ApplyHeading`
  is the one place a Heading's styling lives, applied by the Projector and by Set Heading Level alike
  (mirroring `ListFormatting.ApplyList`), and `HeadingFormatting.SetLevel` ignoring a level outside
  the Paragraph-or-1–6 range. `HeadingFormatting.ParagraphAt` accepts a top-level paragraph or a List
  Item's own; the Projector and Capture already carried a Heading through a List Item, so both
  directions of the Round-Trip were in place before the action reached it.
- **Tested by:** `MarkdownRichEditorHeadingTests.*_INV027`, in particular
  `SetHeadingLevel_PreservesInlineFormatting_INV027`,
  `SetHeadingLevel_ToTheSameLevel_LeavesItAHeading_INV027`, and
  `SetHeadingLevel_GivenLevelOutsideOneToSix_LeavesTheDocumentUnchanged_INV027`.

### INV-028 — Toggle Block Quote quotes whole blocks, and preserves them
- **Statement:** Toggle Block Quote turns the blocks the selection touches into a Block Quote, and
  turns a Block Quote's blocks back into plain blocks. Three rules bound it:
  - **It quotes whole blocks, never part of one.** A Block Quote is captured as a `> ` prefix on
    every line, so quoting half a paragraph cannot be expressed in Markdown. A selection that starts
    or ends mid-block quotes that whole block, and a caret alone quotes the block it sits in.
  - **Content survives both directions.** Quoting blocks and unquoting them preserves each block's
    text, its inline formatting, its kind (a Heading stays a Heading, a List stays a List), and the
    order of the blocks. The blocks are **moved** into the Block Quote and back out again, never
    re-created from their text.
  - **Unquoting restores the blocks at top level.** A Block Quote turned off leaves its blocks in the
    document in their original order, in its place — not merged into a neighbour, and not dropped.
- **Enforced by:** The `QuoteFormatting` helper, which moves the selected top-level blocks into a
  `Section` composed through the same `ApplyQuote` seam the Projector uses (INV-018) — so a loaded
  Block Quote and a user-made one are identical to Capture — and moves them back out on the reverse
  toggle, in both cases relocating the existing blocks rather than rebuilding them.
- **Tested by:** `MarkdownRichEditorQuoteTests.*_INV028`, in particular
  `ToggleBlockQuote_WithPartialSelection_QuotesTheWholeBlock_INV028`,
  `ToggleBlockQuote_PreservesInlineFormatting_INV028`, and
  `ToggleBlockQuote_OnAQuote_RestoresItsBlocksAtTopLevel_INV028`.

### INV-029 — Toggle Strikethrough is symmetric over where the Strikethrough came from
- **Statement:** Toggle Strikethrough strikes the selection through, or restores struck-through prose
  to plain text. It removes a Strikethrough the Projector loaded exactly as readily as one a previous
  toggle applied: the two are the same thing to the user, so the action cannot be able to undo only
  its own work. Its content survives both directions — striking text through and restoring it
  preserves the text and its other inline formatting (bold stays bold).
- **Rationale:** Unlike bold and italic — which ride on `FontWeight` / `FontStyle`, inherited
  properties an inner Run can override — a Strikethrough rides on `TextDecorations`, which Capture
  reads by walking a Run's **ancestors**. So clearing the decoration on the selected Run alone would
  leave an enclosing struck Span still striking it, and the text would still Capture as `~~text~~`
  while looking plain. The Strikethrough must be removed where it lives.
- **Enforced by:** The `StrikethroughFormatting` helper, which finds the struck Spans the selection
  touches — by the same `InlineSemantic.Strikethrough` role and `TextDecorations` that Capture reads
  — and clears them, and which otherwise wraps the selection in a Span composed through the same
  `ApplyStrikethrough` seam the Projector uses (INV-018), mirroring `CodeFormatting`'s treatment of a
  Code Span.
- **Tested by:** `MarkdownRichEditorStrikethroughTests.*_INV029`, in particular
  `ToggleStrikethrough_OnALoadedStrikethrough_RemovesIt_INV029` and
  `ToggleStrikethrough_PreservesOtherInlineFormatting_INV029`.

### INV-030 — Insert Link and Insert Image edit only on a complete answer
- **Statement:** Insert Link and Insert Image ask for their text and URL through the Link Prompt, and
  edit the Visual Document only when the user gives a usable answer. Four rules bound them:
  - **Dismissing the Link Prompt makes no edit.** Cancelling leaves the Markdown Document, the
    selection, and the Visual Document exactly as they were — asking a question is not an edit.
  - **A Link is nothing without a destination.** An empty URL inserts no Link and no Image: the
    Visual Document shows a Link by its text alone, so a Link with no destination would be
    indistinguishable from prose the user could never repair from the Visual Document.
  - **The selection seeds the text, and is replaced by the result.** The selected text is offered as
    the proposed Link text (or Image alt text), so the common case — select a word, press Ctrl+K,
    paste a URL — needs no retyping. At a caret with no selection, the Link's text is whatever the
    user gives; a Link with neither selection nor text falls back to its URL, so it is never invisible.
  - **An empty answer for the text alone is not fatal.** Only the URL is required.
- **Enforced by:** The `LinkFormatting` helper, which returns before touching the document when the
  `ILinkPrompt` port yields no answer or a blank URL, and otherwise composes a `Hyperlink` carrying a
  `LinkRole` (or an Image carrying an `ImageRole`) through the same `ApplyLink` seam and
  `ImageFormatting.CreateImage` seam the Projector uses, so Capture treats a user-inserted Link and a
  loaded one uniformly (INV-018/031).
  The port keeps the Link Prompt's WPF dialog out of the editor, so the rules above are testable
  headlessly against a stub.
- **Tested by:** `MarkdownRichEditorLinkTests.*_INV030`, in particular
  `InsertLink_WhenThePromptIsDismissed_MakesNoEdit_INV030`,
  `InsertLink_WithAnEmptyUrl_MakesNoEdit_INV030`, and
  `InsertLink_SeedsThePromptWithTheSelection_INV030`.

### INV-031 — An Image shows its picture, or its alt text
- **Statement:** An Image is shown in the Visual Document as the picture its Image Source names. Four
  rules bound it:
  - **A relative Image Source resolves against the Base Directory.** `![](cat.png)` names the file
    beside the Markdown Document, which is the form Markdown authors write most.
  - **An Image that cannot be shown falls back to its alt text.** A missing file, an unreachable
    address, a source that is not an image, or a relative source with no Base Directory to resolve
    against (an unsaved Editor Session) — every one of them shows the alt text instead. A picture
    that failed to load must never leave a hole where the author's words were: the alt text *is* the
    fallback, which is what it is for.
  - **An Image Captures as `![alt](url)` either way.** Whether its picture is shown or its alt text
    is, an Image re-emits the Image Source and alt text it was built with — never the resolved
    absolute path, so a relative Image Source stays relative and the Markdown Document remains
    portable (INV-004/INV-018).
  - **A failed load is not an edit.** An Image whose picture never arrives leaves the Markdown
    Document untouched: showing is not editing, and a broken link is the author's to fix.
- **Enforced by:** The `ApplyImage` seam the Projector and Insert Image share, which carries the
  `ImageRole` (the original Image Source and alt text) that Capture keys on regardless of which of
  the two presentations is shown (INV-018).
- **Tested by:** `MarkdownRichEditorImageTests.*_INV031`.

### INV-032 — Export as HTML writes the Rendered Output, and edits nothing
- **Statement:** Export as HTML writes the Active Session's Rendered Output to the file the user
  chooses. Five rules bound it:
  - **Exporting is not an edit.** It never changes the Markdown Document, the Watched File, or the
    Editor Session's unsaved-edits state. An export is a *read* of the document that happens to write
    a different file: the Watched File is the only file an Editor Session ever writes to (INV-006),
    and exporting must not quietly join it. A document with unsaved edits still has them afterwards.
  - **Cancelling the save dialog writes nothing.** Asking the user where to put a file is not an
    export — no file is created, and nothing changes (the Link Prompt rule of INV-030, applied to a
    save dialog).
  - **It exports the document as it stands, unsaved edits and all.** The Rendered Output is rendered
    from the Editor Session's current source text, never re-read from the Watched File, so an export
    can never quietly write a stale document while the user looks at a newer one.
  - **Fold state cannot reach it.** Render is a function of the source text alone (INV-002) and
    Folding never changes the source text (INV-011), so a Folded Section's Section Body exports
    exactly as an Unfolded one does. "Export" means the whole Markdown Document, never merely the
    visible part of it — the Replace All rule of INV-022, reached from the other direction.
  - **Both Export Shapes carry the same Rendered Output.** A Standalone Page is an HTML Fragment plus
    a fixed wrapper: the two never differ in the content they carry, only in what surrounds it. So
    the choice of Export Shape is a choice of packaging and can never be a choice of document.
- **Enforced by:** The pure static `HtmlExport.Compose` (Domain — no I/O, no state), which wraps a
  Rendered Output for the chosen Export Shape and is the one place the Standalone Page's wrapper
  lives; `ExportViewModel.ExportHtmlAsync`, which returns before writing when the `IFilePicker` port
  yields no target, renders the Editor Session's own `Markdown` through `IMarkdownRenderer`, and
  writes through the `IHtmlExportStore` port — never through `IDocumentStore`, so an export has no
  route to the Watched File at all.
- **Tested by:** `HtmlExportTests.*_INV032`, `ExportViewModelTests.*_INV032` — in particular
  `ExportHtml_WhenTheSaveDialogIsCancelled_WritesNothing_INV032`,
  `ExportHtml_WithUnsavedEdits_ExportsTheSessionsText_AndLeavesThemUnsaved_INV032`, and
  `Compose_StandalonePage_CarriesTheSameRenderedOutputAsTheFragment_INV032`.

### INV-033 — Export as PDF writes the document, and edits nothing
- **Statement:** Export as PDF writes the Active Session's Markdown Document to the PDF file the user
  chooses. Four rules bound it, the same discipline as Export as HTML (INV-032):
  - **Exporting is not an edit.** It never changes the Markdown Document, the Watched File, or the
    Editor Session's unsaved-edits state. An export is a *read* of the document that happens to write
    a different file: the Watched File is the only file an Editor Session ever writes to (INV-006),
    and exporting must not quietly join it.
  - **Cancelling the save dialog writes nothing.** Asking the user where to put a file is not an
    export — no file is created, and nothing changes.
  - **It exports the document as it stands, unsaved edits and all.** The PDF is produced from the
    Editor Session's current source text, never re-read from the Watched File, so an export can never
    quietly write a stale document while the user looks at a newer one.
  - **Fold state cannot reach it.** The export is re-laid-out from the whole source text (INV-011:
    Folding never changes it), so a Folded Section's Section Body exports exactly as an Unfolded one
    does. "Export" means the whole Markdown Document, never merely the visible part.
- **Consequence (accepted):** Because a PDF cannot embed the Visual Document, an Export as PDF is
  **re-laid-out** from the Markdown rather than captured from the on-screen document, so it need not
  match the Visual Document line for line. (Print, INV-034, is the full-fidelity path.)
- **Enforced by:** `ExportViewModel.ExportPdfAsync`, which returns before writing when the
  `IFilePicker` port yields no path, exports the Editor Session's own `Markdown` through the
  `IPdfExporter` port, and writes through the `IPdfExportStore` port — never through `IDocumentStore`,
  so an export has no route to the Watched File at all. The `MigraDocPdfExporter` adapter re-lays-out
  the Markdown (parsed through the shared `GfmPipeline`) into a PDF.
- **Tested by:** `ExportViewModelTests.*_INV033` — in particular
  `ExportPdf_WhenTheSaveDialogIsCancelled_WritesNothing_INV033`,
  `ExportPdf_WithUnsavedEdits_ExportsTheSessionsText_INV033`, and
  `ExportPdf_NeverWritesTheWatchedFile_INV033`; and `MigraDocPdfExporterTests.*` for the re-layout.

### INV-034 — Printing is not an edit
- **Statement:** Print sends the Active Session's Visual Document to a printer and changes nothing: not
  the Markdown Document, the Watched File, or the Editor Session's unsaved-edits state. Two rules bound
  it:
  - **Printing is not an edit.** It reads the document and produces no file the editor owns — the
    printout (and any PDF made through the print dialog's "Microsoft Print to PDF") leaves every
    document exactly as it was.
  - **It prints the whole document.** The document printed is re-projected from the current Markdown
    source, not taken from the live editing surface, so a Folded Section's hidden Section Body prints
    too (INV-011: Folding never changes the source) and the surface the user is editing is left
    undisturbed. Print means the whole document, never merely the visible part — the fold rule of
    INV-032/INV-033 reached from printing.
- **Enforced by:** `MarkdownRichEditor.PrintVisualDocument`, which re-projects `Markdown` through the
  same `MarkdownToFlowDocumentProjector` the editing surface uses (yielding a self-contained
  `FlowDocument` that references none of the live document's state) and hands it to the
  `IDocumentPrinter` port — doing nothing when no printer is set. The port keeps the WPF print dialog
  out of the editor, so the rules above are testable headlessly against a fake.
- **Tested by:** `MarkdownRichEditorPrintTests.*_INV034` — in particular
  `Print_PrintsTheWholeDocument_IncludingFoldedSections_INV034` and
  `Print_DoesNotChangeTheMarkdownDocument_INV034`.

### INV-035 — Copying is not an edit, and carries the selection in rich flavors
- **Statement:** Copy places the current selection on the clipboard. Four rules bound it:
  - **Copying is not an edit.** It reads the document and never changes the Markdown Document, the
    Visual Document, or the Watched File. (Cut is a separate, real edit; the flavors Copy adds do not
    make Copy one.)
  - **A normal Copy carries rich text.** The selection is placed as RTF — the editing surface's own
    serialization, which Word and Outlook paste formatted — and as HTML, so it also pastes formatted
    into web editors that read the clipboard's HTML flavor rather than its RTF.
  - **Copy as Markdown carries the selection's Markdown source.** A separate command places the
    canonical Markdown of the selection on the clipboard, for a Markdown-aware target.
  - **The HTML and Markdown flavors are Captured from the blocks the selection spans.** They are
    produced by the same Capture (and Render) seams the editor already uses, so a copied Link,
    Heading, or List is the same as a saved one (INV-018). A partial selection copies the whole blocks
    it touches (whole-block granularity), and a selection cannot include what a Fold has hidden — the
    counterpart of Print's whole-document rule (INV-034), reached from the other direction.
- **Enforced by:** `MarkdownRichEditor.CaptureSelection` (the top-level Blocks the selection overlaps,
  Captured through the same `FlowDocumentToMarkdownCapturer` a save uses), `SelectionAsCfHtml` (which
  Renders that Markdown through the `IMarkdownRenderer` port and wraps it with the pure `CfHtml`), the
  `DataObject.Copying` handler that adds the HTML flavor to a Copy, and `CopyAsMarkdown`. RTF is the
  `RichTextBox`'s own selection serialization, left untouched.
- **Tested by:** `CfHtmlTests.*` (the clipboard wrapper's byte offsets) and
  `MarkdownRichEditorCopyTests.*_INV035` — in particular
  `CaptureSelection_WithAPartialSelection_CapturesTheWholeBlock_INV035`,
  `SelectionAsCfHtml_RendersTheSelectionToTheHtmlFlavor_INV035`, and
  `Copy_SerialisesTheSelectionAsRichText_INV035`.

### INV-036 — Recent Files are distinct, newest-first, and capped
- **Statement:** The Recent Files list holds Watched File paths newest first, with no duplicates
  (compared case-insensitively) and no blank entries, and never more than a fixed capacity — adding
  beyond it drops the oldest. Adding a path already present promotes it to the front rather than
  duplicating it. It is a value object: adding returns a new list and never mutates the original.
- **Enforced by:** The immutable `RecentFiles` value object (Domain), whose `Add` rebuilds the list
  with the new path at the front, the prior copy of it removed, trimmed to `Capacity`.
- **Tested by:** `RecentFilesTests.*` — in particular
  `Add_AnExistingPath_MovesItToTheFront_WithoutDuplicating`,
  `Add_TrimsToCapacity_DroppingTheOldest`, and `Add_DoesNotMutateTheOriginal`.

### INV-037 — The Workspace restores its saved documents, and never persists unsaved ones
- **Statement:** The Workspace persists and restores across runs. Four rules bound it:
  - **Only saved documents are persisted.** The Workspace State records the open Tabs' Watched File
    paths and the Recent Files — never a Tab that has no Watched File, and never any unsaved edits.
    Restoring reopens the documents, not a snapshot of unsaved work.
  - **Restore reopens the saved Tabs by path, skipping any that have gone.** A path that no longer
    loads is simply not reopened; it never blocks the rest of the restore or the app from starting.
  - **An empty or unreadable state restores nothing, leaving the one empty Tab.** A first run, or a
    corrupt state file, starts with the single empty Tab (INV-008) rather than failing.
  - **Recent Files track opens and saves.** Opening or saving a Watched File records it in the Recent
    Files (INV-036), which are persisted, shown in the Open Recent menu, and mirrored to the Windows
    Jump List. Restoring is not itself an open, so it loads the persisted Recent Files without
    reordering them.
- **Enforced by:** `WorkspaceViewModel.RestoreAsync` / `PersistStateAsync` (which record only Tabs
  with a Watched File and reopen through the same `OpenPathAsync`, tolerating a load that fails), the
  Application `WorkspaceState` snapshot and `IWorkspaceStateStore` port, and the
  `JsonWorkspaceStateStore` adapter that treats a missing or corrupt file as `WorkspaceState.Empty`.
  `Program` restores at startup, persists on exit, and mirrors the Recent Files to the `IJumpList`.
- **Tested by:** `WorkspaceViewModelTests.*_INV037` (restore reopens saved Tabs, skips files that
  have gone, keeps the empty Tab when there is nothing to restore, and tracks Recent Files) and
  `JsonWorkspaceStateStoreTests.*` (round-trip and corruption tolerance).

### INV-038 — Following a Link is not an edit
- **Statement:** Ctrl+Clicking a Link follows its destination and changes nothing: not the Markdown
  Document, the Visual Document, or the Watched File. Where it leads is bounded:
  - **A web address opens in the default browser** (http, https, or mailto).
  - **A relative Markdown file opens in a new Tab**, its path resolved against the Base Directory
    (INV-031's resolution rule, reached from following rather than showing). An unsaved document has
    no Base Directory, so a relative Link resolves to nothing and is left alone.
  - **Anything else is left alone** — a relative link to a non-Markdown file, or a bare fragment,
    opens nothing rather than guessing.
- **Enforced by:** The pure `MarkdownLink.Classify`, which resolves a Link's `NavigateUri` to a web
  target, a Markdown-file target, or nothing; `MarkdownRichEditor.FollowLink`, which opens a web
  target in the browser and routes a Markdown-file target to the `FollowLinkCommand`; and
  `WorkspaceViewModel.FollowLinkCommand`, which opens that file in a Tab through the same
  `OpenPathAsync` as any other open, tolerating a file that is not there. The Link carries a real
  `NavigateUri` (INV-030), so WPF raises the follow on Ctrl+Click.
- **Tested by:** `MarkdownLinkTests.*` (classification) and
  `MarkdownRichEditorFollowLinkTests.*_INV038` (a Markdown Link opens a Tab; following is not an edit;
  a non-Markdown target does nothing).

### INV-039 — The Status Bar reflects the document, and never changes it
- **Statement:** The Status Bar shows the Active Session's Document Statistics — word count, character
  count, and estimated reading time — together with the caret's line and column and the Current
  Section. It is presentation-only: computing or showing it never changes the Markdown Document, the
  Visual Document, or the Watched File (the view-only guarantee of the Outline, INV-012, applied to the
  Status Bar). The Document Statistics are a deterministic function of the text — the same text always
  yields the same counts and reading time.
- **Enforced by:** The pure static `TextStatistics.Compute` (Domain), and `MarkdownRichEditor.Status`
  (a `DocumentStatus` the editor recomputes from the visible document text on every change and from the
  caret on every selection change) — a read of the document that makes no edit.
- **Tested by:** `TextStatisticsTests.*` (the counts, the reading time, and determinism) and
  `MarkdownRichEditorStatusTests.*_INV039` (the Status reflects and follows the document).

### INV-040 — An accepted word is never a Misspelling, permanently
- **Statement:** A word the user has accepted through Add to Dictionary is never marked a Misspelling,
  whatever the operating system's speller thinks, and the acceptance is permanent: the User Dictionary
  is persisted, so the word stays accepted across runs. Accepting a word is not an edit — it changes
  what counts as a Misspelling, never the Markdown Document — and Spell Check re-checks so the word's
  squiggle clears at once. Words are compared case-insensitively.
- **Enforced by:** The `UserAwareSpellDictionary` decorator, which reports a word not misspelled when
  the `IUserDictionary` contains it and otherwise defers to the inner speller; the `FileUserDictionary`
  adapter, which loads the accepted words from a per-user file and appends each newly accepted one; and
  `MarkdownRichEditor.AddToDictionary`, which accepts the Misspelling's word and calls the spell-check
  adorner's `Refresh` (a re-check, not an edit). Spelling Suggestions still come from the inner speller
  unchanged.
- **Tested by:** `UserAwareSpellDictionaryTests.*_INV040` (an accepted word is not a Misspelling; an
  unaccepted one is judged by the speller) and `FileUserDictionaryTests.*` (accepted words are held,
  case-insensitive, and persisted across instances).

### INV-041 — Smart Paste adapts to the clipboard, and only handles what it recognises
- **Statement:** A paste into the editing surface adapts to the clipboard's content. Three cases are
  handled specially, and anything else pastes as it normally would:
  - **A URL pasted over a selection becomes a Link.** The selected text is kept as the Link's text and
    the pasted URL as its destination — the common "select a phrase, paste a URL" gesture — composed
    through the same seam Insert Link uses (INV-030), so it Captures as `[text](url)` (INV-018). Over
    no selection a URL pastes as ordinary text.
  - **An image on the clipboard is written beside the Watched File and inserted as an Image.** The
    picture is saved as a file in the Base Directory and referenced by its relative name, so the
    Markdown Document stays portable (INV-031) and Captures as `![alt](file)`. An unsaved document has
    no folder to write beside, so a pasted image is dropped rather than inserted un-representably.
  - **HTML is converted to Markdown and pasted as formatted content.** HTML copied from a web page is
    converted to Markdown and projected into the Visual Document, so it lands formatted the same as any
    projected Markdown rather than as raw markup or plain text.
- **Preformatted HTML pastes as a Code Block, indentation intact.** A `<pre>`, or any element
  declaring `white-space: pre` — which is what a code editor puts on the clipboard, one element per
  line — says its whitespace *is* content. HTML's ordinary rules would collapse a snippet's
  indentation away and run its lines together, and a Markdown paragraph cannot carry leading spaces
  either, so a fenced Code Block is the only place that indentation survives a Round-Trip (INV-005).
  Its lines are read back from the elements the editor wrote them as, and a non-breaking space is read
  as the space it stands for. `pre-wrap` is *not* preformatted: chat clients set it on ordinary prose,
  which is not code.
- **Enforced by:** `MarkdownRichEditor.SmartPaste` (hooked through `DataObject.Pasting`), which
  classifies the clipboard data and either handles it — through `LinkFormatting.WrapSelectionAsLink`,
  an image written and inserted through `LinkFormatting.InsertImageSource`, or `HtmlToMarkdown.Convert`
  (over `CfHtml.ExtractFragment`) projected in at the selection — or reports it unhandled so the
  default paste proceeds. `HtmlToMarkdown.Convert` rewrites each outermost run of Preformatted HTML as
  a `<pre>` holding its lines verbatim before converting, and hands HTML with nothing preformatted in
  it on untouched.
- **Tested by:** `MarkdownRichEditorSmartPasteTests.*_INV041` (a URL over a selection becomes a Link;
  HTML pastes as Markdown; plain text is left to the default paste), `HtmlToMarkdownTests.*` — in
  particular `Convert_CodeCopiedFromACodeEditor_KeepsItsIndentation_INV041` and
  `Convert_PreformattedHtmlHoldingOneElementPerLine_KeepsTheLinesApart_INV041` — and
  `CfHtmlTests.ExtractFragment_*`.

### INV-042 — A Folder Workspace is every folder of its root, with its Markdown files, in order
- **Statement:** A Folder Workspace presents its root folder as a Folder Tree that is a pure,
  deterministic function of the root and its **Folder Listing** — the folders and files beneath it
  (the Folder-Workspace counterpart of INV-002/INV-003). It lays a folder out the way VS Code's
  Explorer does. Five rules bound it:
  - **Markdown files only.** A file becomes a **File** exactly when its name ends in `.md` or
    `.markdown` (compared case-insensitively); every other file is omitted.
  - **Every folder appears.** Every folder beneath the root is a **Folder** of the tree, whether it
    holds Markdown, only other files, or nothing at all — so a folder the user has just created, which
    is empty, is in the tree at once. A Folder a file path passes through appears even when the listing
    does not name it itself.
  - **Excluded Folders never appear.** A folder named `.git`, `.svn`, `.hg`, or `.jj` (compared
    case-insensitively) — the version-control stores VS Code's `files.exclude` hides by default — is
    omitted at any depth, together with every folder and file beneath it.
  - **An Unread Folder appears without its contents.** A Folder the listing names as an Unread Folder
    (INV-091) appears in its place like any other, and its contents appear once they are read.
  - **Deterministic ordering.** Within every folder, and at the root, the child **Folder**s precede
    the **File**s, and each group is ordered case-insensitively by name. Shuffling the input paths
    yields an identical Folder Tree.
  - **Portable, canonical paths.** Each Folder Entry carries its root-relative path, and
    `AbsolutePathOf` resolves one to a canonical absolute path — so a file opened from the Folder Tree
    is the same path string as the same file opened through the picker, which is what lets INV-009
    dedupe them (it compares absolute paths case-insensitively).
- **Why:** A tree that hides empty folders hides the one the user just made, so there is nowhere to
  put the first note of a new topic. Showing every folder is also what VS Code, and every other editor
  with a file tree, does — so the Folder Panel matches the disk the user sees in Explorer.
- **Enforced by:** The pure `FolderWorkspace.From` (Domain — no I/O), which builds the nested
  `FolderEntry` tree from a `FolderListing`'s `/`-separated relative paths, drops Excluded Folders
  (`FolderListing.IsExcluded`), and orders folders-before-files / case-insensitively; the shared
  `MarkdownFile.IsMarkdown` rule; and `FolderWorkspace.AbsolutePathOf`. Reading the listing from disk is
  Infrastructure's job (`FileSystemMarkdownFolderReader`, which does not descend into an Excluded Folder
  or follow a symbolic link or junction, so a link loop cannot hang it), so the Domain stays pure.
- **Tested by:** `FolderWorkspaceTests.*_INV042` (extension filter, empty folders and folders holding
  only other files kept, Excluded Folders dropped at any depth, folders-before-files ordering,
  determinism under shuffling, and the `AbsolutePathOf` path round-trip) and
  `FileSystemMarkdownFolderReaderTests.*_INV042` (every folder listed, including empty and hidden ones;
  only Markdown files; nothing beneath an Excluded Folder).

### INV-043 — Browsing a Folder Workspace is view-only; activating a File opens, never edits
- **Statement:** Opening a Folder Workspace, showing or hiding the Folder Panel, and Expanding or
  Collapsing a Folder never change any Markdown Document, any Editor Session, or the filesystem — the
  Folder-Workspace counterpart of INV-012/INV-014, extended to the filesystem because a Folder
  Workspace, unlike the Outline, is a view onto disk. Activating a **File** opens its Markdown Document
  in a Tab through the same path the file picker uses, so a file already open in the Workspace
  activates its existing Tab rather than duplicating it (INV-009), and opening it is not an edit.
  Activating a **Folder** does nothing but its own Expand/Collapse. **Depth does not matter:** a File
  nested any number of Folders down the Folder Tree activates exactly as one at the root does.
- **Note (INV-081, INV-082, INV-085, INV-086):** Delete File, Rename File, New File and New Folder are
  not browsing. They are the four Folder Panel actions that change the filesystem: Delete File only after the user
  confirms, Rename File only when the user commits a New Name, and New File and New Folder only when
  the user commits an Entry Name. This invariant governs everything else the panel does.
- **Enforced by:** `FolderWorkspaceViewModel` — its `OpenFolderCommand`, `ToggleFolderPanelCommand`,
  and `IsFolderPanelVisible` drive only presentation state, and its `ActivateEntryCommand` resolves a
  File to its absolute path and routes it to `WorkspaceViewModel.OpenPathAsync` (the same
  dedupe-and-load path the picker uses, tolerating a file that has gone) — and the `FolderPanel`
  Control, which reads the Folder Tree and raises activation without mutating any document.
- **Tested by:** `FolderWorkspaceViewModelTests.*_INV043` (opening a folder builds the tree; activating
  a File opens it through the callback with its canonical path; toggling the panel and browsing the
  tree change no document) and `FolderPanelTests.*_INV043` (double-clicking a File activates it at the
  root, one Folder down, and two Folders down; double-clicking a Folder activates nothing).

### INV-044 — A Folder Workspace tracks its root live
- **Statement:** While a Folder Workspace is open, a Markdown Document or a folder added, removed, or
  renamed anywhere under its root — or a `.gitignore` or `.git/info/exclude` changed, which changes
  what is Ignored (INV-084), including those *above* a root nested inside a Git repository — updates
  the Folder Tree to match — re-enumerated and rebuilt by the same
  deterministic projection (INV-042) — without changing any Markdown Document or Editor Session. It is
  the Folder-Workspace counterpart of INV-007's live reload, but view-only: the tree follows the disk,
  nothing is edited. A burst of filesystem events (an editor or tool often emits several for one
  change) is debounced into a single rebuild, and the bookkeeping Git does inside `.git` — every
  commit, fetch and status writes there — is not a change to the tree and rebuilds nothing.
- **The user's place survives a rebuild.** Rebuilding the Folder Tree, whether from the live refresh
  or after a Delete File (INV-081) or a Rename File (INV-082), changes only the Folder Panel Rows whose
  entries were added or removed. Every other row stays exactly as the user left it: an Expanded Folder stays Expanded and a
  Collapsed one Collapsed, at any depth; the highlighted row stays highlighted while it still exists;
  and the panel stays scrolled where it was. The user never has to navigate back to their place.
  Expansion is view state for the open root only: opening a different root starts with every Folder
  Collapsed.
- **Enforced by:** `FolderWorkspaceViewModel` subscribing to `IFolderWatcher.Changed`, marshalling to
  the UI thread through `IUiDispatcher`, and re-running its reader-and-rebuild (its `RefreshCommand`);
  the `FileSystemFolderWatcher` adapter — a recursive `FileSystemWatcher` with a debounce, mirroring
  `FileSystemDocumentWatcher` — whose `FileSystemFolderWatcher.IsTreeChange` rule decides which events
  rebuild the tree, and which also watches each file `FileSystemFolderWatcher.IgnoreSourcesAbove` names
  for a nested root. The user's place is kept by the `FolderPanel` Control, which lists its
  own `FolderPanelRow`s rather than the Folder Entries themselves. `FolderPanelRow.Sync` applies each
  rebuild of the same root to those rows as a change: a row whose entry has gone is removed, a new
  entry gets a new row in its place, and every other row is kept and updated in place, so WPF never
  re-creates, collapses, deselects, or scrolls it. Each row's `IsExpanded` is bound two ways to its
  WPF row, because WPF's virtualization clears a plain `IsExpanded` on every row it prepares. A
  different root builds fresh rows.
- **Tested by:** `FolderWorkspaceViewModelTests.*_INV044` (a `Changed` from a fake watcher re-reads the
  folder and the Folder Tree reflects the new file set, changing no document),
  `FileSystemFolderWatcherTests.*_INV044` (a Markdown file or a folder added, removed or renamed, and a
  changed `.gitignore` or `.git/info/exclude`, rebuild the tree — for a root nested in a repository,
  also a `.gitignore` above it and the repository's `.git/info/exclude`, over real file-system events;
  a saved Markdown file, another file above the root, and Git's own writes inside `.git` do not) and
  `FolderPanelTests.*_INV044`, run against a virtualized panel as the real one is (a rebuild keeps an
  Expanded Folder, a nested Expanded Folder, and a Collapsed Folder as they were; keeps the very same
  row for an unchanged entry, the highlighted row highlighted, and the scroll offset; lists exactly the
  new Folder Tree after additions, removals, and renames; a different root starts Collapsed).

### INV-045 — The open Folder Workspace is restored across runs
- **Statement:** The open Folder Workspace's root path is persisted in the Workspace State and reopened
  at startup, alongside the open Tabs and Recent Files (INV-037). Three rules bound it:
  - **Only the root is persisted, and the tree is re-enumerated.** The Folder Tree is never persisted —
    the disk is the source of truth — so Restore re-reads the root to rebuild the current tree.
  - **A root that has gone is skipped.** A persisted root folder that no longer exists, or cannot be
    read, leaves no Folder Workspace open, exactly as a vanished Tab is skipped (INV-037); it never
    blocks startup.
  - **No Folder Workspace persists nothing.** With no Folder Workspace open the Workspace State records
    no root, and an absent root restores none.
- **Enforced by:** `WorkspaceState` carrying the open Folder Workspace's root path;
  `WorkspaceViewModel.PersistStateAsync` / `RestoreAsync` recording and reopening it through
  `FolderWorkspaceViewModel`, tolerating a root that fails to read; the same `IWorkspaceStateStore` /
  `JsonWorkspaceStateStore` as INV-037 (a missing field loads as no folder).
- **Tested by:** `WorkspaceViewModelTests.*_INV045` and `FolderWorkspaceViewModelTests.*_INV045` (a
  persisted root reopens on Restore; a root that has gone is skipped) and `JsonWorkspaceStateStoreTests.*`
  (the root round-trips; old state without the field loads as no folder).

### INV-046 — The Side Dock shows exactly the navigation panels toggled on, one at a time
- **Statement:** The Side Dock hosts the Folder Panel and the Navigation Panel as tabs. It is shown
  while at least one of the two is toggled on and hidden when neither is; when shown it presents
  exactly one — the **Selected** tab — at a time. Toggling a panel on shows its tab and selects it;
  toggling the Selected panel off selects the other panel if it is still shown, and otherwise leaves
  the Side Dock hidden. Docking a panel, selecting a tab, and showing or hiding the Side Dock are
  presentation-only — none changes any Markdown Document, any Editor Session, or any Fold, Outline, or
  Folder-Tree state (the Side-Dock counterpart of INV-012/INV-014/INV-043).
- **Note (INV-062):** "Toggled on" means the panel is open; the strip shows a tab only while the
  panel is also **Docked**. An Auto-Hidden panel keeps its toggle on but leaves the strip for the
  left Auto-Hide Bar, returning — shown and Selected — when it is Pinned back.
- **Enforced by:** `SideDockViewModel`, which owns the Navigation Panel's open state
  (`IsNavigationPanelOpen` and `ToggleNavigationPanelCommand`) and the `SelectedTab`, observes the
  Folder Panel's visibility on the `FolderWorkspaceViewModel` it coordinates with (so opening a Folder
  Workspace shows and selects its tab), derives each tab's strip visibility as "open and not
  Auto-Hidden" (`SetAutoHidden`, pushed by the Workspace — INV-062), and derives `IsVisible` as "at
  least one tab is shown". It holds no document and drives only presentation state, so coordinating
  the two panels edits nothing.
- **Tested by:** `SideDockViewModelTests.*_INV046` (toggling a panel on shows and selects its tab;
  toggling the Selected panel off falls back to the other or hides the dock; the dock is hidden when
  neither panel is on; and coordinating the tabs opens or edits no document).

### INV-047 — A Mermaid Diagram renders as a picture in the Visual Document
- **Statement:** A Mermaid Diagram is shown in the Visual Document as its rendered picture, and
  rendering it never changes the Markdown Document — the counterpart of Code Shading (INV-017), reached
  for a whole diagram. Eight rules bound it:
  - **Identified by language alone.** A fenced Code Block whose info string is `mermaid` (compared
    case-insensitively) is a Mermaid Diagram; any other Code Block is not. Identifying it and reading
    its source is a pure function of the Visual Document.
  - **Rendered from its source, asynchronously and view-only.** The picture is produced from the
    diagram's source by a Mermaid renderer. The render is asynchronous — its pixels arrive after the
    projection and change no part of the Visual Document's structure, exactly as a remote Image's pixels
    do (INV-003) — and view-only: Capturing yields identical Markdown source text before and after any
    diagram is rendered or re-rendered.
  - **Rendered in the active theme.** The picture matches the editor's light/dark palette — the same
    Mermaid theme the Diagram Preview uses — and is re-rendered when the theme changes. Re-rendering for
    a theme change is equally view-only: it changes the picture, never the Markdown Document.
  - **Falls back to its source text.** A diagram the renderer cannot produce — no renderer available,
    or source Mermaid rejects — shows its source text instead, never a hole (the Image fallback of
    INV-031, reached for a diagram).
  - **Captured as the fenced block.** However it is shown, a Mermaid Diagram Captures as exactly the
    fenced ```mermaid``` Code Block it is, so its source Round-Trips (INV-004).
  - **Edited through the builder or the source, not inline.** Double-clicking the picture opens the
    Diagram Builder on it (INV-053); the Source Panel edits the raw source (INV-013). The picture
    itself is not an editable text surface.
  - **Rendered from a profile outside the installation directory.** The browser that renders a diagram
    keeps its own working profile, and that profile lives under the user's local application data —
    never beside the executable. An installed app sits in a directory the user may only read, so a
    profile defaulted next to the executable cannot be written and the browser never starts: every
    diagram would fall back to its source text on every machine but a developer's. The rendered assets
    (the host page and the Mermaid library) are read from beside the executable, but nothing is
    *written* there.
  - **Rendered as it nears the Viewport.** A diagram is rendered once it is on screen or within one
    Viewport of it, and a diagram further away keeps its source-text fallback until scrolling brings it
    that near; a picture already rendered in the active theme is shown wherever the diagram is. So
    opening a document with many diagrams renders the few the user can see, not every one, and the
    pictures that arrive while the user reads are the ones they are about to reach. A diagram whose place
    cannot be measured yet — the editor not laid out — is rendered rather than left waiting.
  The **Diagram Preview** in the Preview Panel shows the *selected* Mermaid Diagram larger; showing it
  is equally view-only (INV-048).
- **Enforced by:** The pure `MarkdownToFlowDocumentProjector`, which projects a `mermaid` fenced block
  as a `BlockUIContainer` hosting a `MermaidDiagramView`, tagged with a `MermaidDiagramRole` carrying
  the diagram's source (the projection stays a pure function of the source — INV-003 — the picture
  arriving later); `FlowDocumentToMarkdownCapturer`, which re-emits the fenced block from that role; the
  pure `MermaidDiagram.SourceOfBlock` (reading a diagram block's source); and the editor's
  `MermaidRenderCoordinator`, which renders each diagram through the `IMermaidImageRenderer` port in the
  editor's current theme (re-rendering, and caching by source *and* theme, when `IsDarkTheme` changes)
  and fills its picture, falling back to the source text when the port yields nothing; and
  `MermaidBrowserHost`, the one place the browser profile, the Mermaid assets folder and the virtual
  host are resolved, shared by both render surfaces so neither can drift from the other. None of it
  feeds back into Capture.
- **Tested by:** `MermaidDiagramTests.*_INV047` (a `mermaid` block projects to a diagram block whose
  source is read back; the language match is case-insensitive; another Code Block does not),
  `MarkdownRichEditorMermaidTests.*_INV047` (a Mermaid Diagram Round-Trips as its fenced block, and
  rendering never changes the Captured Markdown), `MermaidRenderCoordinatorTests.*_INV047` (a diagram
  far from the Viewport waits, nearing it renders it once, a cached picture fills at once) and
  `MarkdownRichEditorDiagramRenderTests` (a diagram
  renders in the current theme, re-renders when the theme changes, and is not re-rendered in a theme it
  has already been rendered in) and `MermaidBrowserHostTests.*_INV047` (the browser profile resolves
  under the local application data and never inside the installation directory, while the Mermaid
  assets still resolve beside the executable).

### INV-048 — Toggling the Preview Panel is view-only
- **Statement:** Showing or hiding the Preview Panel never changes the Markdown Document. The Preview
  Panel is hidden until the user toggles it on, and toggling it alters neither the Active Session's
  source text nor any Fold, Outline, Navigation, or Source-Panel state. (This is the Preview-Panel
  counterpart of the Source Panel's INV-014.)
- **Enforced by:** `WorkspaceViewModel.IsPreviewPanelVisible` and `TogglePreviewPanelCommand`, which
  drive only presentation state and never touch any Editor Session's Markdown. Its Panel Column gives
  its width back when it is hidden, as the Source Panel's does (INV-056).
- **Tested by:** `WorkspaceViewModelTests.Constructor_StartsWithPreviewPanelHidden_INV048`,
  `WorkspaceViewModelTests.TogglePreviewPanel_TogglesVisibility_WithoutChangingDocument_INV048`.

### INV-049 — Export as HTML renders Mermaid Diagrams
- **Statement:** A Standalone Page renders its Mermaid Diagrams. Three rules bound it, in addition to
  Export as HTML's own discipline (INV-032):
  - **Render stays pure.** The Rendered Output is unchanged — Markdig still emits a Mermaid Diagram as
    a `mermaid`-classed fenced code block (INV-002). The diagram is rendered client-side, in the page,
    never inside Render.
  - **A Standalone Page carries the Mermaid renderer; an HTML Fragment does not.** When the Rendered
    Output contains a Mermaid Diagram, the Standalone Page's fixed wrapper embeds the Mermaid script —
    bundled and inlined, so it needs no network — which renders those blocks in a browser. The
    Fragment carries the same Rendered Output alone, so both Export Shapes still carry identical
    Rendered Output and differ only in the wrapper (INV-032). A Rendered Output with no Mermaid Diagram
    embeds no script.
  - **Exporting is still not an edit** (INV-032).
- **Enforced by:** `HtmlExport.Compose`, which appends the supplied Mermaid script to the Standalone
  Page's wrapper only when the Rendered Output contains a Mermaid Diagram, leaving `output.Html`
  untouched; `ExportViewModel.ExportHtmlAsync`, which supplies the bundled script through the
  `IMermaidScriptSource` port.
- **Tested by:** `HtmlExportTests.*_INV049` (a Standalone Page with a mermaid block embeds the script
  and still contains the Fragment verbatim; a Fragment never does; a page without a mermaid block
  embeds no script) and `ExportViewModelTests.*_INV049`.

### INV-050 — Export as PDF renders Mermaid Diagrams as images
- **Statement:** An Export as PDF renders each Mermaid Diagram as an image placed where the diagram's
  Code Block was, the rest of the document re-laid-out as before (INV-033). Three rules bound it:
  - **A rendered diagram replaces its code.** Where a Mermaid Diagram is rendered to an image, the PDF
    shows the picture, not the diagram's source text. A Mermaid Diagram that cannot be rendered falls
    back to its source text as an ordinary Code Block — a diagram that failed to render must never
    leave a hole (the Image fallback rule of INV-031, reached from export).
  - **Re-laid-out, not captured.** As with all of INV-033, the PDF is composed afresh from the
    Markdown, so a diagram image need not match the on-screen Diagram Preview pixel for pixel.
  - **Exporting is still not an edit, cancelling writes nothing, and fold state cannot reach it**
    (INV-033).
- **Enforced by:** `ExportViewModel.ExportPdfAsync`, which exports the session's own Markdown through
  `IPdfExporter.ExportAsync`; the `MigraDocPdfExporter`, which renders each Mermaid Diagram through
  the `IMermaidImageRenderer` port and hands the images to the `MarkdownPdfComposer`; and the
  composer, which draws a provided diagram image for a `mermaid` Code Block and otherwise writes the
  code text. The WebView2-backed renderer realises the port, and a diagram it cannot render is passed
  as no image, so the composer falls back.
- **Tested by:** `MarkdownPdfComposerTests.*_INV050` (a mermaid Code Block with a provided image
  composes an image, not code text; without an image it composes the code text) and
  `MigraDocPdfExporterTests.*_INV050` (a Mermaid Diagram rendered through a fake renderer still
  produces a valid PDF, as does one the renderer cannot render).

### INV-051 — A Diagram Graph round-trips through its Mermaid source, canonically
- **Statement:** Emitting a Diagram Graph as Mermaid source and parsing that source back yields an
  equal Diagram Graph, and emission is **canonical** — parsing then re-emitting a builder-produced
  graph never keeps changing the source. Every part is preserved, in order: the **Diagram Kind**, the
  Flow Direction, each Diagram Node's Node Id, Node Label, and Node Shape, and each Diagram Edge's
  From, To, Edge Label, and Edge Kind. It is the Diagram-Graph counterpart of a Round-Trip preserving
  semantics and converging (INV-004/INV-005). Five rules bound it:
  - **The Diagram Kind rides on the header.** Emission writes the kind's own header keyword and
    node/edge syntax; parsing reads the kind back from that header, so a State Diagram never
    round-trips into a Flowchart. Exactly one kind can claim any given source. Source no kind claims —
    a sequence, gantt or pie diagram — does not parse at all, and the builder starts empty (INV-053).
  - **Structure round-trips; layout does not.** A Diagram Graph models nodes and edges, not where they
    sit. Mermaid computes layout, so node positions are neither emitted nor parsed — they are the
    Diagram Builder's view state alone (INV-053). Two graphs that differ only in on-canvas position
    are the same Diagram Graph.
  - **A kind whose Mermaid carries no Flow Direction always flows Top-Down.** A Flowchart writes its
    direction on the header and a State Diagram and a Class Diagram as a `direction` statement, but an
    **Entity Relationship Diagram has no such statement**: Mermaid renders `direction LR` inside an
    `erDiagram` as two further entities called "direction" and "LR". So an ER Diagram Graph is
    normalised to Top-Down at construction and writes no direction, and a `direction` line found in
    hand-authored ER source is skipped rather than read as an entity. Source and graph can therefore
    never disagree about which way a diagram flows.
  - **A Node Label survives verbatim.** A label is emitted quoted where its Diagram Kind's syntax
    allows quoting, and otherwise with its reserved characters written as Mermaid entity codes (a
    State's `:` as `#58;`), so spaces and punctuation round-trip; a label is never confused with the
    Node Id, which is emitted bare. Surrounding whitespace is not content: it is trimmed at the value
    object, because no kind's source can carry it outside quotation marks.
  - **A Terminal is not named in the source.** A State Diagram's Terminal is Mermaid's `[*]` start/end
    marker, which carries no identifier — and Mermaid draws one circle per occurrence of it. A
    Round-Trip therefore preserves every Terminal and every transition that touches one, but reads
    back one Terminal per occurrence with a **freshly minted Node Id**, gathered after the named
    States. It is the one part of a graph a Round-Trip renames, because the source never named it.
  - **Emission is deterministic.** The same Diagram Graph always emits the same source — the header,
    the Flow Direction, then nodes in declaration order, then edges in order — so re-emitting a parsed
    graph is a fixed point, Terminals included.
- **Enforced by:** The pure `DiagramGraph.ToMermaidSource` and the pure static `DiagramGraph.Parse` /
  `TryParse` (Domain — no I/O, no state), which delegate to `DiagramMermaidFormat` — one strategy per
  Diagram Kind (`FlowchartMermaidFormat`, `StateDiagramMermaidFormat`, `ClassDiagramMermaidFormat`,
  `EntityRelationshipMermaidFormat`), discriminated by their Mermaid header, sharing `MermaidText`'s
  quoting and entity codes and `MermaidDirection`'s Flow Direction spelling. They are inverse over the
  forms emit produces, and best-effort over hand-authored source.
- **Tested by:** `DiagramGraphTests.*_INV051`, `DiagramGraphStateDiagramTests.*_INV051`,
  `DiagramGraphClassDiagramTests.*_INV051` and `DiagramGraphEntityRelationshipTests.*_INV051` — in
  particular `ToMermaidSource_ThenParse_YieldsAnEqualGraph_INV051`,
  `Parse_ThenReEmit_IsAFixedPoint_INV051`,
  `RoundTrip_PreservesNodeLabelsWithSpacesAndPunctuation_INV051`,
  `TryParse_TellsTheDiagramKindFromItsHeader_INV051`, and
  `RoundTrip_MintsAFreshNodeIdForATerminal_BecauseTheSourceNamesNone_INV051`.

### INV-052 — A Diagram Graph is always valid
- **Statement:** A Diagram Graph can never be constructed in an invalid state. Four rules always hold:
  - **Node Ids are unique and non-empty.** No two Diagram Nodes share a Node Id, and no Node Id is
    blank — an edge could not otherwise say which node it means.
  - **Every Diagram Edge references declared Diagram Nodes.** An edge whose From or To names a node the
    graph does not declare cannot exist; there are no dangling edges.
  - **Removing a Diagram Node removes its incident Diagram Edges.** Deleting a node cascades to every
    edge that touches it, so the second rule is preserved rather than violated by a deletion.
  - **Every Node Shape and Edge Kind is one the Diagram Kind allows.** A node draws from its kind's
    **Shape Set** and an edge from its kind's **Edge Set**, so a Diamond in a State Diagram or a
    cardinality in a Flowchart cannot exist — the graph could not be written as that kind's Mermaid.
    Each set's first entry is that kind's default.
  It is the Diagram-Graph counterpart of a Table staying rectangular (INV-019).
- **Enforced by:** The `DiagramGraph` constructor guard (rejecting duplicate/blank Node Ids, edges to
  undeclared nodes, and shapes or edge kinds outside the kind's sets) and its operations returning new,
  re-validated graphs — `Connect` refusing an endpoint the graph does not declare, `AddNode` /
  `SetNodeShape` refusing a shape the kind does not allow, and `RemoveNode` dropping the node together
  with its incident edges. The sets themselves are `DiagramKinds.ShapeSet` / `EdgeSet`.
  `DiagramGraph` is an immutable value object, so an operation never mutates an existing graph (the
  `RecentFiles` pattern).
- **Tested by:** `DiagramGraphTests.*_INV052`, `DiagramKindsTests.*_INV052` and
  `DiagramGraphStateDiagramTests.*_INV052` — in particular
  `Create_WithDuplicateNodeIds_Throws_INV052`,
  `Connect_ToAnUndeclaredNode_Throws_INV052`,
  `RemoveNode_AlsoRemovesItsIncidentEdges_INV052`, and
  `Create_WithAShapeTheKindDoesNotAllow_Throws_INV052`.

### INV-053 — The Diagram Builder is view-only until Insert, which writes canonical Mermaid
- **Statement:** The Diagram Builder authors a Diagram Graph over the Mermaid Diagram at the caret,
  and touches the Markdown Document only when the user commits. Four rules bound it, the discipline of
  Insert Link (INV-030) and a Formatting Action (INV-018) applied to a whole diagram:
  - **Opening reads, it does not write.** Opening the builder parses the Mermaid Diagram at the caret
    into a Diagram Graph of whichever Diagram Kind its header names (or starts an empty Flowchart when
    the caret is not within a diagram any kind claims — INV-070). Reading the diagram is not an edit.
  - **Editing in the builder changes no document.** Adding, moving, renaming, reshaping, connecting,
    deleting, and changing the Diagram Kind on the canvas change only the builder's Diagram Graph and
    its view state — never the Markdown Document — until the user Inserts.
  - **Insert writes canonical Mermaid.** Insert writes the Diagram Graph's Mermaid source as a
    `mermaid` Code Block — **replacing** the Mermaid Diagram the builder was opened on, or **inserting**
    a new Code Block at the caret when it was not opened on one — and the edit Captures canonical
    Markdown, so Round-Tripping the result preserves its semantics (INV-004) and converges (INV-005), as
    any Formatting Action does (INV-018).
  - **Cancel writes nothing.** Dismissing the builder leaves the Markdown Document, the caret, and the
    Visual Document exactly as they were — the Link Prompt's dismissal rule (INV-030) for the whole
    dialog.
- **Enforced by:** The `IDiagramBuilder` port (which keeps the WPF builder window out of the editor,
  so these rules are testable headlessly against a stub) yielding the Mermaid source to write or
  `null` on Cancel; the `DiagramBuilderViewModel`, which drives the Diagram Graph and emits its
  source without touching any Markdown Document; and `MarkdownRichEditor.OpenDiagramBuilderAtCaret`,
  which returns before editing when the port yields `null`, and otherwise calls
  `DiagramBlockEditing.InsertOrReplaceDiagramAtCaret` — composing a `mermaid` Code Block through the
  same `CodeFormatting.ApplyCodeBlock` seam the Projector and Toggle Code use (INV-018), inside one
  `BeginChange` unit, so the edit flows through the ordinary Capture path.
- **Tested by:** `DiagramBuilderViewModelTests.*_INV053` (editing the builder yields no source until
  Insert; Cancel yields `null`; the emitted source is the Diagram Graph's own `ToMermaidSource`) and
  `MarkdownRichEditorDiagramBuilderTests.*_INV053` — in particular
  `Insert_WhenOpenedOnADiagram_ReplacesThatDiagram_AndCapturesCanonicalMarkdown_INV053`,
  `Insert_WithNoDiagramAtCaret_InsertsANewBlock_INV053`, and
  `Cancel_MakesNoEdit_INV053`.

### INV-054 — The Command Bar collapses a group to its dropdown only when the row would overflow
- **Statement:** The Command Bar shows each collapsible group of actions — the **Insert Menu** group and
  the **View Menu** group — as its individual Command Icons while they fit, and collapses a group to its
  single dropdown only when the row is too narrow to show everything. It collapses the lowest-priority
  group first, then the next, until the row fits, so nothing is ever pushed off-screen. Three rules bound
  it:
  - **Collapse only on overflow.** While the expanded icons fit the available width they are shown; a
    group collapses to its dropdown only when, and only as far as, the row would otherwise overflow.
  - **Lowest priority first.** Groups collapse in ascending collapse order — the View Menu group before
    the Insert Menu group — and expand again in the reverse order as the window grows.
  - **Collapsing is presentation-only.** It changes no Markdown Document, Editor Session, or any action's
    behaviour: the same command runs whether reached as an icon or a dropdown entry, and the choice is a
    pure function of the available width (the same width always yields the same collapsed groups).
- **Enforced by:** `CommandBarPanel`, a custom layout panel that measures each child at its natural width
  and collapses groups (each a pair of children — the expanded icons and the collapsed dropdown — sharing
  an `OverflowGroup`) by ascending `CollapseOrder` until the active items fit the width, reserving the
  right-docked theme toggle's width first. Hiding is by opacity, so a collapsed group takes no space yet
  reappears the instant the window grows.
- **Tested by:** `CommandBarPanelTests` (everything shown when it fits; a group collapses to its dropdown
  when too narrow; a group of several icons collapses as a whole; the lowest `CollapseOrder` collapses
  first; a right-docked item stays at the right edge).

### INV-055 — A Block Island never traps the caret at the end of the document
- **Statement:** A **Block Island** — a block the caret cannot type after from within, namely a Table
  and a Mermaid Diagram — is never the last block of a Visual Document. Whenever a Formatting Action
  places one at the end of the document, an empty paragraph follows it, so there is always a line
  below for the user to carry on typing in. Inserting a Block Island leaves the caret in a text
  position: in the Table's first header cell, or in the paragraph after the Mermaid Diagram — never
  inside the diagram's own container, which holds a picture rather than text and so swallows Enter.
- **Why:** A Mermaid Diagram is projected as a `BlockUIContainer`, which hosts a `UIElement` and no
  text at all. A caret placed inside one has nowhere to go: Enter cannot split it, and if it is the
  last block there is no position after it to move to. The user is stranded with a document they
  cannot add to — the diagram becomes a dead end rather than a block in a document.
- **It holds for a loaded document, not only an edited one.** Projecting Markdown that ends in a
  Table or a `mermaid` block appends the same trailing paragraph, so reopening a saved document
  leaves the user just as able to type below the diagram as inserting one did. The rule is about the
  document, not about the edit that happened to produce it.
- **The trailing paragraph costs the Round-Trip nothing.** It is a caret affordance, not content, so
  **Capture drops a trailing empty paragraph** rather than emitting it. Emitting it would append a
  blank line the user never typed — which Markdown discards on the way back in, so the source would
  not converge (INV-005) and a freshly opened document would Capture as something other than what
  was loaded. Dropping it keeps Capture a fixed point over the affordance.
- **Enforced by:** `TableEditing.PlaceTable`, `DiagramBlockEditing.InsertOrReplaceDiagramAtCaret`,
  and `MarkdownToFlowDocumentProjector.Project`, which all append a trailing paragraph when a Block
  Island ends the document, through the one shared `VisualDocumentTraversal.EnsureParagraphAfter`
  seam — so every Block Island is bounded the same way, and a future one inherits the rule by using
  it; and `FlowDocumentToMarkdownCapturer.Capture`, which trims the trailing empty paragraph back off
  so the affordance never reaches the source.
- **Tested by:** `MarkdownRichEditorDiagramBuilderTests.InsertOrReplace_AtEndOfDocument_LeavesALineBelow_INV055`,
  `MarkdownRichEditorDiagramBuilderTests.InsertOrReplace_PlacesTheCaretInTextAfterTheDiagram_INV055`,
  `MarkdownRichEditorDiagramBuilderTests.InsertOrReplace_WhenReplacingADiagram_StillLeavesALineBelow_INV055`,
  `MarkdownRichEditorDiagramBuilderTests.ADocumentEndingInADiagram_ProjectsALineBelowIt_INV055`,
  `MarkdownRichEditorDiagramBuilderTests.ADocumentEndingInADiagram_CapturesUnchanged_INV055`,
  `MarkdownRichEditorDiagramBuilderTests.InsertOrReplace_AtEndOfDocument_StillRoundTrips_INV055`, and
  `MarkdownRichEditorTableTests.InsertTable_AtEndOfDocument_LeavesALineBelow_INV055`.

### INV-056 — A hidden panel takes no width, and a shown one keeps the width it was dragged to
- **Statement:** A Panel Column occupies **zero width** whenever its panel is hidden — however the user
  has dragged its Panel Splitter — so the Visual Document fills the whole Workspace with no gap left
  where the panel was. Showing the panel again reopens it at the width it was last dragged to; a panel
  that has never been dragged opens at its own visible width. Neither end of a Panel Splitter drag can
  crush a pane out of existence: a shown panel keeps a minimum width, and so does the editing area.
  Resizing and toggling remain presentation-only (INV-014, INV-048).
- **Why the width cannot simply be bound.** Dragging a `GridSplitter` writes the column's `Width`
  **directly**, and a direct write replaces a one-way binding. A column whose width is projected from
  the visibility flag by a converter therefore works only until the first drag: after that the binding
  is gone, and hiding the panel collapses the panel's own view while leaving its column as wide as the
  user dragged it — a dead band of empty space the Visual Document can never reclaim. The toggle and
  the drag are two writers of one property, so one owner must hold both.
- **The minimum bounds the splitter, not the toggle.** The minimum width a shown panel keeps is what
  stops a drag from reducing it to a sliver; it must not survive into the hidden state, or hiding the
  panel would leave exactly the gap this invariant forbids. Hiding therefore gives up the minimum
  along with the width.
- **Note (INV-062/063):** "Hidden" means not Docked — an Auto-Hidden panel's column collapses
  exactly as a Closed one's does; only its Panel Flyout ever shows it, and a flyout overlays rather
  than takes a column. The **primary Document Pane**'s column (the Editor Pane's, or the Source
  Panel's while the Editor Pane is not Docked) is a *fill* Panel Column: shown, it takes the
  editing area's remaining width at the editor's minimum instead of a remembered dragged width;
  hidden, it too takes nothing.
- **Enforced by:** `PanelColumn`, the attached behaviour that owns a Panel Column's width — it sizes
  the column to the remembered dragged width (or the panel's visible width) with its minimum applied
  when the panel is shown, and to zero with no minimum when it is hidden, remembering the dragged
  width across the toggle; its `Fill` attached property, which stars a shown primary pane's column
  instead (INV-063); and the editor column's `PanelColumn`-owned minimum, which bounds how far a
  Panel Splitter can be dragged towards the Visual Document.
- **Tested by:** `PanelColumnTests.AHiddenPanel_TakesNoWidth_INV056`,
  `PanelColumnTests.AShownPanel_TakesItsVisibleWidth_INV056`,
  `PanelColumnTests.Hiding_AfterTheSplitterResizedThePanel_StillTakesNoWidth_INV056`,
  `PanelColumnTests.Showing_AfterTheSplitterResizedThePanel_RestoresTheDraggedWidth_INV056`,
  `PanelColumnTests.Showing_APanelThatWasNeverResized_UsesItsVisibleWidth_INV056`,
  `PanelColumnTests.Toggling_AfterAResize_KeepsTheDraggedWidthAcrossEveryRound_INV056`,
  `PanelColumnTests.TheSplitter_CannotCrushTheEditingArea_INV056`,
  `PanelColumnTests.TheSplitter_CannotCrushAShownPanel_INV056`, and
  `PanelColumnTests.AHiddenPanel_KeepsNoMinimumWidth_SoTheColumnTrulyCollapses_INV056` — each driving a
  real `GridSplitter` drag, so the tests exercise the very write that breaks a bound column.

### INV-057 — Right-clicking a Misspelling reaches its Spelling Suggestions
- **Statement:** Right-clicking a Misspelling opens the editor's **own** context menu, headed by that
  Misspelling's Spelling Suggestions and Add to Dictionary, above the clipboard commands. Right-clicking
  correctly-spelled text opens the same menu with the clipboard commands alone. The menu is the
  editor's, never WPF's built-in text-editor menu: WPF's is driven by the framework's own
  `SpellCheck`, which this editor replaces with the camelCase-aware [Spell Check](#inv-040) that marks
  Misspellings through the `SpellCheckAdorner` — so WPF's menu can only ever show a right-click with
  no suggestions on it.
- **Why the menu must exist before it is opened.** WPF registers its text-editor context menu as a
  **class handler** on `ContextMenuOpening`, and a class handler runs before any instance handler.
  Finding the editor's `ContextMenu` null, it builds and opens its own menu and marks the event
  handled — which means an instance handler that would have *assigned* a menu when the event fired is
  never reached, and the assignment never happens on any later right-click either. Building the menu
  on demand is right; creating the `ContextMenu` object on demand is not. The editor therefore owns a
  `ContextMenu` from construction and only ever refills its `Items`, which is what makes WPF stand
  aside and let the editor's own handler run.
- **Enforced by:** `MarkdownRichEditor`, which creates its `ContextMenu` in its constructor and never
  replaces it, and `EditorContextMenu.Fill`, which clears and refills that menu's items on each
  opening from the Misspelling under the pointer (`SpellCheckAdorner.MisspellingAt`) and the Spelling
  Suggestions the Dictionary offers for it (`SpellingSuggestions.For`).
- **Tested by:** `EditorContextMenuTests.*` — in particular
  `Editor_OwnsAContextMenuFromConstruction_SoWpfDoesNotPreemptIt` (the rule above),
  `Fill_OverAMisspelling_OffersItsSpellingSuggestionsFirst`,
  `Fill_OverAMisspelling_OffersAddToDictionary_INV040`,
  `Fill_OverAMisspellingWithNoSuggestions_SaysSo`,
  `Fill_AwayFromAMisspelling_OffersTheClipboardCommandsAlone`, and
  `Fill_ReplacesWhatTheMenuHeldBefore`.

### INV-058 — Page View lays the Visual Document on a Document Sheet of whole US Letter Pages
- **Statement:** In **Page View** the Visual Document is laid out on a **Document Sheet** of a single
  fixed width — the width the Page Setup's Page Orientation gives the US Letter Page (INV-061) — so
  every element it contains, **including tables**, is confined to that width no matter how wide the
  editing surface is; the Sheet floats on the editing canvas and scrolls as one piece. Page View is
  **on by default**. It is presentation-only: turning it on or off never changes the Markdown Document
  or the result of a Capture. Two further rules bound the Sheet:
  - **The Sheet is always a whole number of Pages.** A **Page** is US Letter, turned by the Page
    Orientation — 8.5 × 11 inches portrait, 11 × 8.5 landscape — so a Visual Document shorter than one
    Page still shows a full Page, and the Sheet gains its next Page the moment the content outgrows
    the last one, whether that content arrives by typing, a reload, or an Unfold. The Sheet never ends
    partway down a Page.
  - **A Page Break marks where a Page ends; it does not repaginate.** The boundary between Pages is
    drawn as a rule across the Sheet, behind the Visual Document so it never strikes through text.
    Content flows continuously across it: a Page Break moves nothing onto the next Page, and like the
    Sheet itself it changes no Markdown Document and no Capture.
  - **The Editor Gutter is never cut off.** The Sheet and the Editor Gutter beside it are centred on the
    canvas while they fit. When the Editor Pane is narrower than the two together — a pinned Side Dock on
    a modest window — they start at the canvas's left edge and the canvas scrolls sideways to the rest,
    rather than centring the Line Numbers off its left edge.
- **Why:** A `RichTextBox` lays its whole `FlowDocument` out at once — it does not virtualise — and a
  projected GFM table is a WPF `Table` with no fixed width, so it fills whatever width it is given. On
  an unbounded editing surface a table therefore spans the entire pane while prose wraps to a
  comfortable measure — an inconsistent, un-page-like layout — and because the surface tracks the pane,
  every widen (above all **maximising** the window) reflows and re-measures the entire document on the
  UI thread before the enlarged area can paint, so the content visibly lags the window frame. Laying the
  document out on a Document Sheet of one fixed width confines every element to the same page width and
  makes the layout width independent of the window width, so a table can no longer outrun the prose and
  maximising no longer reflows a single line.
- **Enforced by:** `DocumentSheet`, the pure rule that holds the US Letter page's `Width` and
  `PageHeight` and the whole-Page arithmetic — `PageCount`, `HeightFor`, and the `TrailingSpaceFor`
  filler that carries the Sheet down to the end of its last Page — each parameterized by the page
  height the Page Setup's orientation yields (INV-061); `PageView`, the behaviour that puts the editing
  surface into Page View — fixing the Visual Document's width to the Sheet at the Page Setup's oriented
  width and Print Margins, sizing the Sheet's drawing to whole Pages whenever its content's height
  changes,
  floating it on the outer scrolling canvas with the editing surface covering only the Sheet Window
  (INV-096) and the whole-Page filler drawn with the Sheet, so growing the Sheet never re-lays out the
  Visual Document — and keeping the caret in view by driving that canvas — and
  restores the plain full-pane surface when turned off; `DocumentSheetBackdrop`, which draws the Sheet's
  paper and its Page Breaks behind the (then-transparent) editing surface, so a break passes under the
  text; and `WorkspaceViewModel.IsPageViewEnabled`, the presentation flag it binds to (on by default).
- **Tested by:** `DocumentSheetTests` (the `Width` and `PageHeight` are the US Letter page; content that
  fits is one Page and content that overflows adds the next; `HeightFor` is always a whole number of
  Pages; `TrailingSpaceFor` fills out the rest of the last Page without ever going negative; and the
  arithmetic holds at the landscape page height too) and `WorkspaceViewModelPageViewTests` (Page
  View is on by default; `TogglePageViewCommand` flips it; and toggling it leaves the Active Session's
  Markdown Document unchanged), and `PageViewTests.APaneNarrowerThanTheSheet_KeepsTheGutterInView_INV058`
  and `PageViewTests.APaneWiderThanTheSheet_CentresIt_INV058`.

### INV-059 — Compact Layout is width-driven, view-only, and reversible
- **Statement:** When the Workspace's available width is too small to show the Visual Document at its
  minimum width beside the side panels the user has toggled on, it enters **Compact Layout**: the side
  panels are auto-collapsed one at a time — the **Preview Panel** first, then the **Source Panel**, then
  the **Side Dock** — until the Visual Document keeps its minimum width, so no window width ever hides
  the editor behind a panel or crushes it to nothing. Three rules bound it:
  - **Collapse only on overflow, lowest priority first.** A panel is auto-collapsed only when, and only
    as far as, the row would otherwise not leave the Visual Document its minimum width, and panels
    collapse in the fixed order Preview → Source → Side Dock (and reappear in the reverse order as the
    window grows). At every width the editor keeps at least its minimum.
  - **Intent is preserved, not toggled off.** Auto-collapsing a panel does not change the user's toggle:
    a panel hidden only for width is restored — exactly as it was toggled — the moment the window is
    wide enough again. This is what distinguishes a width-collapse from the user hiding a panel.
  - **Compact Layout is presentation-only and a pure function of width.** Entering or leaving it changes
    no Markdown Document, Editor Session, Folder Tree, or Fold state, and the same width with the same
    toggled-on panels always yields the same collapsed set — the panel-layout counterpart of the Command
    Bar's overflow collapse (INV-054).
- **Note:** The fit decision uses each side panel's nominal width, not a user-dragged Source/Preview
  width, so it decides whether an arrangement *fits* rather than laying it out pixel-exactly; a hidden
  panel's own column still gives back its exact space (INV-056).
- **Note (INV-062/063):** "Toggled on" means **Docked**: an Auto-Hidden or Closed panel takes no
  width, so it neither enters the fit decision nor is width-collapsed. And the last Docked Document
  Pane is never collapsed: while the Editor Pane is not Docked the Source Panel is the protected
  primary pane, kept at the editor's minimum width, with the collapse order running over the
  remaining panels (Preview, then the Side Dock).
- **Enforced by:** The pure static `CompactLayout.Resolve` (Domain-style pure logic — no I/O, no state —
  mapping an available width and the set of toggled-on panels to the set that stay visible, collapsing
  Preview → Source → Side Dock until the primary Document Pane keeps `CompactLayout.EditorMinWidth`);
  `WorkspaceViewModel`, which feeds it the measured `WorkspaceWidth` reported by the `SizeObserver`
  behaviour, gates the effective `IsSourcePanelVisible` / `IsPreviewPanelVisible` on the result, and
  drives the Side Dock's width-collapse; and `SideDockViewModel`, whose `IsVisible` combines its tab
  intent (`HasVisibleTab`) with the width-collapse so the dock hides on width without losing its
  Selected tab. A width of zero (before the surface is measured) leaves every panel at its intent, so
  the layout is unchanged until a real width arrives.
- **Tested by:** `CompactLayoutTests.*_INV059` (all fit → all shown; progressively narrower collapses
  Preview, then Source, then the Side Dock; the editor minimum always holds; an unmeasured width leaves
  the intent unchanged; the result is deterministic), `WorkspaceViewModelTests.*_INV059` (a narrow
  `WorkspaceWidth` hides the toggled-on Source/Preview and widening restores them, changing no Markdown
  Document), and `SideDockViewModelTests.*_INV059` (a width-collapse hides the dock even with a tab
  shown, restores it when the width returns, and preserves the Selected tab).

### INV-060 — A live reload shows what it changed, and changes nothing else
- **Statement:** When an External Change reloads live (INV-007), or the user resolves a Conflict by
  reloading from disk, the Visual Document briefly marks what the change did: the Reload Difference
  between the Markdown Document as the session held it and the contents that replaced it is computed
  as Changed Regions, and each is given a **Change Highlight** — a shade behind every Block a Changed
  region of kind Changed covers, and a thin rule at the seam of every Removed region. Three rules
  bound it:
  - **Exactly the changed content is marked.** The Changed Regions are the non-Unchanged runs of the
    Reload Difference and nothing else: an unchanged Block is never shaded, and a reload that changes
    no content produces no Changed Regions at all — indeed such a change never reaches here, being
    ignored outright (INV-026).
  - **The Change Highlight moves nothing.** It never changes the Markdown Document or the result of a
    Capture, and it never moves the caret, the selection, the scroll position, or any Fold state. It
    is drawn as a **read-only overlay** on the Visual Document — the same pattern Code Shading (INV-017)
    and the Find highlights (INV-016) use — so it recolors with the palette without re-formatting the
    document, and leaves nothing behind when it goes.
  - **It is transient, and never stale.** It holds briefly and then fades on its own, and it is cleared
    outright by anything that would make it a lie: an edit, a subsequent reload, or loading or saving a
    document. A Change Highlight therefore always refers to a change that is actually on screen.
- **Note:** Which Blocks a Changed Region covers is decided from the source line range the Project
  records on each Block, not by comparing rendered text — so a Block whose source moved but whose
  content did not is not marked. The Change Highlight is deliberately *not* offered for a Conflict:
  a Conflict is resolved through the Conflict Difference (INV-021), which shows both sides, whereas a
  Change Highlight can only ever show the side that won.
- **Enforced by:** The pure static `ReloadDifference.Compute` in the Domain (mapping the two source
  texts to Changed Regions over a `ConflictDifference`, holding no state and mutating neither side);
  `SourceLines`, the attached range `MarkdownToFlowDocumentProjector` records on each projected Block;
  the pure `ChangeHighlightScanner`, which resolves Changed Regions to the Blocks and seams that carry
  them; `ChangeHighlightAdorner`, which paints them and runs the hold-then-fade; and
  `EditorSessionViewModel.ChangeHighlight`, which publishes the regions after a reload and clears them
  on an edit, a load, or a save.
- **Tested by:** `ReloadDifferenceTests.*_INV060` (identical texts yield nothing; an altered line, an
  insertion, and a replaced run mark only the new lines; a deletion marks its seam and adds no shaded
  region; regions are ordered, non-overlapping, deterministic, and mutate neither side),
  `ChangeHighlightScannerTests.*_INV060` (the changed Blocks are targeted and the unchanged ones are
  not; a Removed seam targets the Block below it, or the last Block when it falls at the end; no
  regions target nothing), `MarkdownToFlowDocumentProjectorTests.*_INV060` (each projected Block
  records its source line range), and `EditorSessionViewModelTests.*_INV060` (a clean reload publishes
  the Change Highlight; resolving a Conflict by reloading publishes it; an edit, a load, and a save
  clear it; a content-free change publishes nothing).

### INV-061 — One Page Setup shapes the Sheet, the Print Preview, and the printout alike
- **Statement:** The **Page Setup** — a Page Orientation together with Print Margins — is a single,
  editor-wide choice, and every paged surface obeys it: the Document Sheet in Page View lays out at
  the oriented Page size with the Print Margins as its page margins; the Print Preview paginates at
  that size and those margins; and Print asks the printer for the same orientation and lays the
  printed page out with the same margins. Five rules bound it:
  - **One setup, every surface.** The Sheet, the Print Preview, and the printout never disagree about
    the Page's orientation or margins — what the user sees on screen is the page that prints.
  - **A Page is US Letter, whichever way it turns.** Portrait is 8.5 × 11 inches (816 × 1056
    device-independent units at 96 dpi); Landscape is 11 × 8.5 (1056 × 816). No other page size is
    reachable.
  - **Margins always leave room to write.** Each Print Margin is non-negative, and the four together
    always leave a positive writable area on the Page in either orientation — a Page Setup that would
    leave none cannot be constructed. The Margin Presets are Normal (1 inch all around, the default),
    Narrow (0.5 inch), Moderate (1 inch top and bottom, 0.75 inch left and right), and Wide (1 inch
    top and bottom, 2 inches left and right); Custom takes the user's own values through the Custom
    Margins Prompt, which changes nothing when dismissed (the INV-030 discipline).
  - **Changing the Page Setup is presentation-and-output only.** It never changes any Markdown
    Document or the result of a Capture. It is remembered across runs as an editor-wide preference
    (the Workspace State discipline of INV-037), and a missing or unreadable persisted setup loads as
    the default — Portrait with Normal margins — never stopping the app from starting.
  - **Previewing is not an edit.** The Print Preview re-projects the whole Markdown source the way
    Print does (INV-034) — a Folded Section's hidden Section Body is previewed too — and changes
    nothing: not the Markdown Document, the Watched File, nor the unsaved-edits state.
- **Enforced by:** `PageSetup`, the value object composing a `PageOrientation` with `PrintMargins`
  (whose guards refuse a negative margin and margins that leave no writable area) and yielding the
  oriented `PageWidth`/`PageHeight` from `DocumentSheet`'s US Letter dimensions; `MarginPreset`, the
  named margin choices; `WorkspaceViewModel.PageSetup` with `SetPageOrientationCommand` and
  `SetMarginPresetCommand`, loading through and persisting through the `IPageSetupStore` port
  (`JsonPageSetupStore`, which loads a missing or corrupt file as the default) and asking custom
  values through the `ICustomMarginsPrompt` port; `PageView`/`DocumentSheetBackdrop` laying the Sheet
  out at the setup's size and margins (INV-058); `PrintDialogDocumentPrinter` setting the print
  ticket's orientation and the document's page size and margins from the same setup; and
  `PrintPreviewViewModel` paginating the re-projected document under the same setup and printing
  through the same `IDocumentPrinter`.
- **Tested by:** `PageSetupTests.*_INV061` (the oriented Page sizes; the margin guards; the preset
  values; the default), `WorkspaceViewModelPageSetupTests.*_INV061` (the default setup; setting the
  orientation and a preset persists and never changes the Active Session's Markdown; a dismissed
  Custom Margins Prompt changes nothing; a stored setup is restored), `JsonPageSetupStoreTests.*_INV061`
  (a round-trip preserves the setup; a missing or corrupt file loads the default), and
  `PrintPreviewViewModelTests.*_INV061` (the preview paginates at the setup's size and margins;
  printing sends the same document and setup; previewing changes no document).

### INV-062 — A Dockable Panel's Placement is presentation-only, and never strands the panel
- **Statement:** Every Dockable Panel — the Editor Pane, the Source Panel, the Preview Panel, the
  Folder Panel, and the Navigation Panel — stands in exactly one Panel Placement: **Docked**,
  **Auto-Hidden**, or **Closed**. Five rules bound the Panel Chrome that moves a panel between them:
  - **Every Placement is reachable, and none is a dead end.** The Close Button sets a panel Closed;
    its Command Bar View Menu toggle reopens it **Docked** (and closes an open one, wherever it
    stands). The Pin Toggle sends a Docked panel to Auto-Hidden and an Auto-Hidden one back to
    Docked. A Closed panel therefore always has its toggle on the Command Bar, and an Auto-Hidden
    panel always has its Auto-Hide Tab — no Placement strands a panel out of reach.
  - **The Auto-Hide Bars list exactly the Auto-Hidden panels.** The left bar carries the Editor
    Pane, the Folder Panel, and the Navigation Panel; the right bar the Source Panel and the
    Preview Panel; each bar is shown only while it has tabs. A panel Pinned, Closed, or reopened
    leaves its bar in the same motion.
  - **A Panel Flyout is transient presentation.** Activating an Auto-Hide Tab shows its Auto-Hidden
    panel over the editing area; dismissing the flyout — by the tab, by Escape, or by clicking
    elsewhere — changes no Placement. At most one Panel Flyout is open at a time, and a flyout
    whose panel stops being Auto-Hidden closes with the change. Pinning from the flyout re-docks
    the panel; closing from it closes the panel — the flyout's header is the same Panel Header.
  - **Only a Docked panel takes width.** An Auto-Hidden or Closed panel's Panel Column gives every
    pixel back (INV-056), only Docked panels enter the Compact Layout fit decision (INV-059), and
    the Side Dock's strip shows exactly the Docked tabs — an Auto-Hidden tab leaves the strip for
    the left Auto-Hide Bar and returns when Pinned (INV-046).
  - **All of it is presentation-only.** Closing, reopening, Pinning, Unpinning, and opening or
    dismissing a Panel Flyout never change any Markdown Document, Editor Session, Fold, Outline,
    Folder-Tree, or Find state, or the result of a Capture — the discipline of INV-014/046/048,
    extended over every Placement.
- **Enforced by:** The pure static `PanelChrome` (placement derivation, the `CanClose` / `CanUnpin`
  guards, and the two Auto-Hide Bar projections — no I/O, no state), the `WorkspaceViewModel`
  panel-chrome surface (the pin and flyout state, `ClosePanelCommand`, `TogglePinCommand`,
  `ToggleFlyoutCommand`, `DismissFlyoutCommand`, and `ToggleEditorPaneCommand`), and
  `SideDockViewModel.SetAutoHidden`, which takes an Auto-Hidden tab out of the strip without
  touching the panel's own toggle.
- **Tested by:** `PanelChromeTests.*_INV062`, `WorkspaceViewModelPanelChromeTests.*_INV062`, and
  `SideDockViewModelTests.*_INV062`.

### INV-063 — A Document Pane is always Docked
- **Statement:** At least one Document Pane — the Editor Pane or the Source Panel — is Docked at
  every moment, so the user always has a docked surface that edits the Markdown Document. Three
  rules bound it:
  - **Close and Unpin stop short of the last Docked Document Pane.** Closing or Unpinning a Docked
    Document Pane is unavailable while the other Document Pane is not Docked — the command is
    greyed out rather than refused after the fact (the `CanExecute` discipline of INV-019's
    shrinking actions). To close the Editor Pane, dock the Source Panel first; and vice versa.
  - **Width pressure cannot take the last one either.** Compact Layout never collapses the last
    Docked Document Pane: while the Editor Pane is Docked it is the protected primary pane (as it
    always was, INV-059); while it is not, the Source Panel is — kept at the editor's minimum
    width, with the collapse order running over the remaining panels (Preview, then the Side Dock).
  - **The primary Document Pane fills the Workspace.** Whichever Document Pane is the primary one
    takes the editing area's remaining width, so closing or unpinning the Editor Pane leaves the
    Source Panel filling the space it vacated, not a fixed-width strip beside a hole.
- **Enforced by:** `PanelChrome.CanClose` / `CanUnpin`, which simulate the operation and refuse one
  that would leave no Document Pane Docked — the single seam every close/unpin command's
  `CanExecute` runs through; `CompactLayout.Resolve`, which takes whether the Editor Pane is Docked
  and protects the primary Document Pane's minimum width; and the `PanelColumn.Fill` attached
  property, which stars the primary pane's column (the Source Panel's exactly while the Editor
  Pane is not Docked).
- **Tested by:** `PanelChromeTests.*_INV063`, `WorkspaceViewModelPanelChromeTests.*_INV063`,
  `CompactLayoutTests.*_INV063`, and `PanelColumnTests.*_INV063`.

### INV-064 — Syntax Highlighting colors a Code Block, and changes nothing
- **Statement:** Coloring a Code Block's code by its Highlighting Language never changes the
  Markdown Document — the Code-Block counterpart of Code Shading (INV-017), reached for the code's
  meaning rather than its backdrop. Six rules bound it:
  - **Tokenizing is pure, and lossless.** The Code Tokens of a Code Block are a function of its code
    and its Highlighting Language alone. Their text, concatenated in order, is **exactly** the code
    that went in — every space, tab, newline, and unrecognised character is carried by some Code
    Token. This is what makes the coloring safe: Capture reads the Code Block's Runs back as its
    code (INV-004), so a tokenizer that dropped or added a character would silently rewrite the
    user's document.
  - **A Code Block with no Highlighting Language is plain.** No info string, or one no grammar
    claims, means no coloring at all — the code keeps the ordinary code foreground. The language is
    never guessed from the code's contents, because a wrong guess miscolors code that is not wrong.
  - **A Mermaid Diagram is not highlighted.** Its Code Block is shown as a rendered picture
    (INV-047), so there is no code text on screen to color.
  - **Color is a Code Token Kind, resolved by the palette.** On screen a Code Token is colored by
    referencing its Code Token Kind's brush in the active palette, so a theme flip recolors every
    Code Block without re-tokenizing and without re-projecting the document. A printout is the one
    exception, and for the same reason: it is composed detached from the window and lands on white
    paper whatever theme the app is in, so it carries the light palette's colors outright.
  - **Re-highlighting an edited Code Block is not an edit.** Typing inside a Code Block re-tokenizes
    that Code Block alone: it raises no Capture, and it leaves the caret at the same place in the
    code. The Captured Markdown is identical before and after.
  - **A re-highlight that would change nothing does nothing.** Before rebuilding, the Code Tokens are
    compared against what the paragraph already shows; if they agree, the paragraph is left entirely
    alone rather than rebuilt into an identical one. Without this, every keystroke would replace
    every Run of the block — moving the caret and putting an entry on the undo stack that undoes no
    edit.
  - **A re-highlight never costs the user their history.** Rebuilding a Code Block is one atomic
    change, so undoing it restores exactly the Runs that were there; and a re-highlight is never run
    in response to an undo or a redo. Both halves are load-bearing. Ungrouped, the rebuild's
    empty-then-refill lands as two undo entries and a single undo leaves the Code Block **empty** —
    the user's code destroyed. Unguarded, undoing a re-highlight is itself a text change that
    schedules another one, whose entry the next undo takes back instead, so the user can never reach
    their own typing. The cost of getting this right is that a re-colored block takes one extra undo:
    the first press takes back the coloring, the second the typing.
  - **What is exported carries the same colors, and the same code.** An Export as HTML, an Export
    as PDF, and a printout each color a Code Block by the same Code Tokens the Visual Document
    shows. The code text they carry is unchanged by the coloring, so an exported Code Block still
    holds exactly the Markdown Document's code (INV-032, INV-033, INV-034). A Standalone Page carries
    the rules that give those colors meaning; an HTML Fragment carries the token classes alone, being
    unstyled by nature.
- **Enforced by:** The `ISyntaxHighlighter` port and its `CodeToken` / `CodeTokenKind` vocabulary in
  the Domain; the `ColorCodeSyntaxHighlighter` adapter, which resolves the info string to a grammar
  (yielding no tokens when none claims it) and re-emits every character of the code exactly once;
  `SyntaxHighlighting.Apply`, which compares the Code Tokens against the paragraph's current Runs
  before touching it and, when they differ, rebuilds them binding each Run's `Foreground` to its
  kind's palette brush by resource reference rather than by color (`ApplyAllForPrint` writing fixed
  ink instead); the editor's debounced re-highlight pass, which runs inside `MutateVisualDocument`
  so it raises no Capture, wraps the rebuild in `BeginChange`/`EndChange` so it is one undo entry,
  stands down when `TextChangedEventArgs.UndoAction` says the change was an undo or a redo, and
  restores the caret by its character offset within the block; and the
  `HighlightedCodeBlockRenderer` and `MarkdownPdfComposer`, which color from the same tokens.
- **Tested by:** `CodeTokenTests.*_INV064`, `ColorCodeSyntaxHighlighterTests.*_INV064` (tokens
  concatenate back to the input across eighteen languages and every awkward shape of code —
  whitespace-only, empty, CRLF, unterminated literals, non-ASCII; an unknown language yields no
  tokens), `SyntaxHighlightingTests.*_INV064` (the code and the Captured Markdown survive a rebuild;
  a re-apply leaves the very same `Run` objects in place; print gets fixed ink),
  `MarkdownRichEditorSyntaxHighlightingTests.*_INV064` (highlighting and re-highlighting never change
  the Captured Markdown, and the caret stays after the same code),
  `MarkdigMarkdownRendererHighlightingTests.*_INV064` (the exported page carries token spans, the
  same code, and an untouched Mermaid Diagram), `HtmlExportTests.*_INV064` (a Standalone Page styles
  every kind, in both light and dark), and `MarkdownPdfComposerHighlightingTests.*_INV064`.
- **Not covered by a test:** the undo behavior. WPF records undo only for a loaded editor driven by
  real input, and the test harness edits the document through `TextPointer`, which bypasses the undo
  stack entirely — so the harness cannot observe it either way. It is verified by driving the running
  app: type inside a `csharp` block, then undo twice, and confirm the block still holds its code
  (the first press takes back the coloring, the second the typing). Both failure modes above were
  found that way, having passed every test.

### INV-065 — A Footnote is a Reference in the prose and a Definition in the Footnote Section
- **Statement:** A Footnote joins two halves through its Footnote Label: a Footnote Reference standing
  in the prose, shown as a superscript Footnote Number, and a Footnote Definition holding the note's
  own content, shown in the Footnote Section at the end of the Visual Document. Both are projected
  from the Markdown Document and Captured back to it, so a Footnote Round-Trips — the Captured source
  renders to the same Rendered Output (INV-004) and converges (INV-005). Seven rules bound it:
  - **The Reference shows a Number; the Label is what is Captured.** A Footnote Number is
    presentation, counted from the order the References appear — two References sharing a Label share
    a Number. The author's Footnote Label rides on the Reference and on its Definition, and Capture
    writes *it*: a Footnote labelled `alpha` shows as `¹` and Captures as `[^alpha]`, never renumbered
    into the user's document. Renumbering the display is not an edit.
  - **The Footnote Section is composed, not authored.** Project gathers every Footnote Definition into
    one block at the document's end, behind a thin rule, each Definition beside its Number — where a
    reader expects notes, and where the Rendered Output puts them. It holds Definitions and nothing
    else, and it is **not** itself Captured: capturing it as a block would write the notes twice.
  - **A Definition is Captured where it was authored, not where it is shown.** The Footnote Section
    sits at the end of the Visual Document, but each Definition remembers the block it followed in the
    source and is re-emitted **there**, so saving does not shuffle the author's notes to the bottom of
    their file. A Definition authored before any block is emitted first. A Definition whose remembered
    block is no longer in the document — the user deleted it — falls to the end rather than
    disappearing with it.
  - **Editing a Definition is an ordinary edit.** A Definition in the Footnote Section is real,
    editable Visual Document content: typing in one Captures back to the Markdown Document like typing
    anywhere else. A Definition may hold more than one block, and its continuation lines are Captured
    indented so they stay inside the note.
  - **An unreferenced Definition is kept.** A Definition no Reference cites is still shown in the
    Footnote Section (without a Number) and still Captured, even though Markdown itself omits it from
    the Rendered Output. This is the one place the Visual Document deliberately shows more than the
    Rendered Output does, and the trade is deliberate: dropping it would silently delete prose the
    author wrote the moment they removed a Reference. Deleting a Reference therefore does not delete
    its Definition — it leaves it unreferenced.
  - **A Reference with no Definition is not a Footnote.** `[^missing]` with nothing to match is the
    literal text the author typed, shown and Captured as that text — Markdown reads it that way, and
    inventing a Footnote for it would show a number the document cannot explain.
  - **The back-reference is not content.** Parsing a Footnote appends a back-link to the last block of
    its Definition, to jump from the note to the prose. It belongs to the Rendered Output, not to the
    document: it is never projected into the Visual Document and never Captured.
  - **No Formatting Action takes the Footnote Section in.** Because Project composes the Section rather
    than the author writing it, the block-spanning actions — Toggle Block Quote, Toggle Definition List,
    and the List toggles — stop short of it even under a Select All, and none of them is available with
    the caret inside it. Quoting or defining it would Capture every note behind a `> ` or a `:` it was
    never written with, moving the author's notes into a construct they never made.
- **Insert Footnote cites a new Footnote in one edit.** It inserts a Reference at the caret and an
  empty Definition in the Footnote Section — creating the Section when this is the document's first
  Footnote — and leaves the caret in the Definition, ready for the note. Its Footnote Label is the
  lowest number not already a Label in the document, so the new Reference always has a Definition to
  match (a Reference without one is not a Footnote at all, above). Like any Formatting Action it
  Captures canonical Markdown (INV-018), and it is one undo. Two rules place the Reference:
  - **A citation marks the phrase; it never replaces it.** Applied over a selection, the Reference is
    inserted at the selection's **end** and the selected prose is left exactly as it was — the words
    being cited are the last thing a citation should delete.
  - **A citation goes beside an inline span, not inside it.** With the caret in plain text the Run is
    split so the Reference lands exactly where the caret was; with the caret inside emphasis or a Link
    it is placed beside that span instead. A citation belongs to the phrase rather than to the emphasis
    carrying it, and `[text[^1]](url)` is not a Link at all — a Reference inside a Link's text would
    break the Link rather than cite it.
- **Enforced by:** `GfmPipeline` enabling Markdig's footnote extension, so the editing surface and the
  Rendered Output agree on the construct; `FootnoteProjection`, which projects a `FootnoteLink` as a
  `FootnoteReferenceRole`-tagged superscript `Run`, skips the back-link, recovers an unreferenced
  Definition from its `FootnoteLinkReferenceDefinition`, and composes the Footnote Section with each
  Definition carrying a `FootnoteDefinitionRole` naming its Label and its anchor block;
  `FlowDocumentToMarkdownCapturer`, which lifts the Definitions out of the Footnote Section and emits
  each after its anchor (and at the end when the anchor is gone); and `FootnoteFormatting`, which
  Insert Footnote drives.
- **Tested by:** `MarkdigMarkdownRendererTests.*_INV065` (the Rendered Output carries the reference and
  the notes section), `FootnoteProjectionTests.*_INV065` (the Reference is a superscript Number, the
  Section holds the Definitions, the back-link is absent, an unreferenced Definition survives, a
  Reference with no Definition stays literal text), `WysiwygRoundTripTests.*_INV065`/`_INV004`/`_INV005`
  (a Definition Captures at its authored position, and Footnotes Round-Trip against the render oracle
  and converge), `MarkdownRichEditorFootnoteTests.*_INV065` (Insert Footnote's Reference, Definition,
  Label choice, and caret; citing from inside emphasis, a Link, a List Item and a Table cell; citing
  over a selection; and the notes surviving a Fold), and
  `MarkdownRichEditorFootnoteSectionGuardTests.*_INV065` (Toggle Block Quote, the List toggles and
  Toggle Code all leave the Footnote Section alone under a Select All).

### INV-066 — A Definition List projects as flush Terms with indented Descriptions
- **Statement:** A Definition List projects into the Visual Document as each Definition Term flush
  against the margin with its Definition Descriptions indented beneath it, and Captures back to
  canonical Markdown definition-list syntax — so it Round-Trips, rendering to the same Rendered Output
  (INV-004) and converging (INV-005). Five rules bound it:
  - **An Item is zero or more Terms and the Descriptions that define them.** More than one Term is how
    two words share one Description; **zero** Terms is the ordinary shape of a second Description for
    the Item above it. Both survive a Round-Trip.
  - **Terms and Descriptions are ordinary content.** A Term carries inline formatting; a Description
    may hold more than one block — a further paragraph, a List, a Code Block — and its continuation
    lines are Captured indented so they stay inside the Description.
  - **Reading is lenient, emission is canonical.** A Description is *read* from a colon or tilde
    followed by **at least one** space — `: text`, `:  text`, and `:   text` all define — because that
    is what authors write and what PHP Markdown Extra accepts. The marker must still be followed by a
    space: `:text` with none is a paragraph, which is what keeps a table's `:---:` alignment row, a
    `~~~` code fence, and a `:shortcode:` from ever being mistaken for a Definition.
  - **Canonical emission is exact, because the wider ecosystem is unforgiving.** A Description is
    always emitted as a colon and **three** spaces (`:   text`), its continuation lines indented four;
    an Item that has a Term is preceded by a blank line, and a term-less one is **not**. None of this
    is cosmetic: three spaces is the form every other Markdown tool reads, and a blank line before a
    term-less Description makes the Description above it *loose*, which changes the Rendered Output.
    Emitting either wrongly would break INV-004 for every Definition List. A Definition List authored
    with one space is therefore normalised to the canonical three on its first Round-Trip — that is
    Capture converging (INV-005), not drift.
  - **A Term is not stolen from the prose above it.** A paragraph immediately above a Term becomes
    another Term of that Item, so a Definition List is always Captured separated from the block before
    it by a blank line.
- **Toggle Definition List works on whole blocks.** It turns the paragraphs the selection touches into
  a Definition List — the first a Term, the rest its Descriptions — or turns the selected Definition
  List back into plain paragraphs. A `:` prefix applies to a line, so defining part of a paragraph is
  not expressible in Markdown (the whole-blocks rule Toggle Block Quote is bound by, INV-028). A lone
  selected paragraph becomes a Term with one empty Description, which is where the caret lands. Like
  any Formatting Action it Captures canonical Markdown (INV-018).
- **Enforced by:** `GfmPipeline` enabling Markdig's definition-list extension and swapping in
  `LenientDefinitionListParser`, which lowers Markdig's "marker plus three spaces" threshold to
  "marker plus one space" while leaving every other parsing rule alone; `DefinitionListFormatting`,
  the one shared composition — a `DefinitionListRole`-tagged `Section` of `DefinitionTermRole` and
  `DefinitionDescriptionRole` paragraphs — used by both Project and Toggle Definition List, so a
  loaded Definition List and a user-made one are identical to Capture (INV-018); and
  `FlowDocumentToMarkdownCapturer`, which emits the canonical form the rules above fix.
- **Tested by:** `MarkdigMarkdownRendererTests.*_INV066` (the Rendered Output carries a `<dl>`),
  `LenientDefinitionListParserTests.*_INV066` (one and two spaces define, no space does not, and the
  `:---:`/`~~~`/`:shortcode:` neighbours are unharmed),
  `DefinitionListProjectionTests.*_INV066` (Terms flush, Descriptions indented, multiple Terms, a
  multi-block Description, and a one-space Description normalising to three), `WysiwygRoundTripTests.*_INV066`/`_INV004`/`_INV005` (every shape
  Round-Trips against the render oracle and converges — the exactness of the canonical form is what
  these catch), and `MarkdownRichEditorDefinitionListTests.*_INV066` (Toggle Definition List both ways,
  whole blocks, and the caret).

### INV-067 — The Panel Layout is restored across runs
- **Statement:** The Panel Layout — every Dockable Panel's open and pinned state, and so its Panel
  Placement (INV-062) — is persisted as part of the Workspace State and restored at startup, so the
  editor reopens with the panels the user left it with. Four rules bound it:
  - **Placement survives, not just visibility.** A panel left Docked comes back Docked, one left
    Auto-Hidden comes back Auto-Hidden, and one left Closed comes back Closed. Restoring is not a
    reopen, so it does not reset a pin the way opening a Closed panel does (INV-062).
  - **A missing or unreadable Panel Layout restores the default.** A first run, a state file written
    before the Panel Layout existed, or a corrupt one starts with the Editor Pane Docked and every
    other panel Closed — the state the Workspace opens with (INV-062), never a failure.
  - **The Document Pane rule outranks the persisted layout.** A Panel Layout that would leave no
    Document Pane Docked — both the Editor Pane and the Source Panel Closed or Auto-Hidden, however
    the file came to say so — restores with the Editor Pane Docked instead (INV-063).
  - **The Folder Panel is restored only alongside its folder.** The Folder Panel comes back open only
    when the Folder Workspace it browses did (INV-045); a persisted root that has gone takes its
    panel with it rather than restoring an empty tree.
- **Enforced by:** The Application `PanelLayout` snapshot carried on `WorkspaceState` (persisted and
  loaded by `JsonWorkspaceStateStore` exactly as the rest of the state is, INV-037, with a missing
  field loading as no layout); the pure `PanelChrome.ToLayout` / `PanelChrome.FromLayout`, which map
  it to and from the `PanelChromeState` the rest of the `PanelChrome` rules read and apply both rules
  that outrank the file — the Folder Panel's folder (INV-045) and the Document Pane guard (INV-063) —
  on the way in; and the `WorkspaceViewModel`'s `PanelLayoutOf` / `RestorePanelLayout`, which own only
  the *when*: applying a layout without letting the reopen pin reset touch it, and persisting whenever
  the chrome state changes rather than on every width-driven recomputation (INV-059).
- **Tested by:** `PanelChromeTests.*_INV067` (the mapping both ways, the Document Pane guard, and the
  Folder Panel rule, as pure cases), `WorkspaceViewModelPanelLayoutTests.*_INV067` (a round-trip of
  each Placement through the Workspace; the default for a missing layout; the Document Pane guard;
  the Folder Panel following its folder; and that a mere resize does not persist), and
  `JsonWorkspaceStateStoreTests.*_INV067` (the layout survives a file round-trip, and a state file
  without one loads as no layout).

### INV-068 — Row Banding is view-only, and follows a row's position
- **Statement:** Every other Body Row of a Table carries Row Banding — a shade behind the row — so a
  wide Table can be read across. Four rules bound it:
  - **Banding changes no Markdown.** A Table Captures identically whether its rows are banded or
    not: Row Banding is a shade, and Markdown has no way to say "shaded". Round-Tripping a Table
    therefore neither gains nor loses anything from it (INV-004/005). This is the Table counterpart
    of INV-017.
  - **The header row is never banded.** A Table has exactly one header row and it already carries its
    own emphasis; shading it would make it read as one of the Body Rows. Banding starts below it, and
    the *first* Body Row is left plain, so the header, the first row, and the shade form a rhythm
    rather than two stripes running together.
  - **Banding follows position, not identity.** A Banded Row is one whose place among the Body Rows
    is even (the second, fourth, sixth …), so Add Row and Remove Row re-band every row below the one
    they touched (INV-019). A row does not keep a shade it has been pushed out of, and Add Column /
    Remove Column leave banding exactly as it was — a column is not a row.
  - **A banded Table stays banded wherever it is shown.** The Visual Document, the Standalone Page an
    Export as HTML writes, and an Export as PDF all band the same rows, because they are all showing
    the one Table (INV-032). The shade is a translucent tint rather than an opaque color, so it reads
    over the light and the dark palette alike and never fights the text above it.
- **Enforced by:** `TableEditing.RefreshRowBanding`, the one place a row's shade is decided, called by
  the Projector when it composes a loaded Table and by Insert Table / Add Row / Remove Row after they
  change which rows there are — the same shared-seam discipline the rest of the Table actions follow
  (INV-018). It assigns the shade as Document Ink (`DocumentInk.RowBand`), so a theme change has
  nothing in the document to recolor and never re-formats it (INV-098). The Capturer reads
  nothing but cell content, alignment, and the header flag, so a shade cannot reach the Markdown. The
  Standalone Page's stylesheet bands with `tbody tr:nth-child(even)` and the PDF's `TableWriter` shades
  the same rows.
- **Tested by:** `MarkdownRichEditorRowBandingTests.*_INV068`,
  `HtmlExportTests.*_INV068`, `BlockWriterTests.*_INV068`.

### INV-069 — A Video plays in place, and Captures as the Image syntax it was written with
- **Statement:** A Video is written in Markdown exactly as an Image is — `![alt](clip.mp4)` — and
  shown in the Visual Document as a Video Player that plays it where it stands. Five rules bound it:
  - **The Media Source decides which it is.** A source naming a video file (`.mp4`, `.webm`, `.mov`,
    `.m4v`, `.mkv`, `.avi`, `.ogv`, `.wmv`) is a Video; a source naming anything else is an Image. The
    syntax is identical, so nothing else *could* decide it — and it is decided from the source alone,
    never from what the file turns out to contain, so the decision is the same before the file has
    been read as after (INV-003).
  - **A Video resolves and falls back exactly as an Image does.** A relative Video Source resolves
    against the Base Directory; a missing file, an unplayable one, or a relative source with no Base
    Directory to resolve against shows the alt text instead of a player (INV-031). A Video that cannot
    be played must never leave a hole where the author's words were.
  - **A Video Captures as `![alt](url)` either way.** Whether it is showing its player or its alt
    text, and whether it is playing, paused, or half-scrubbed, a Video re-emits the Media Source and
    alt text it was built with — never the absolute path a relative source resolved to, so the
    Markdown Document stays portable (INV-004/018/031).
  - **Playing is not an edit.** Starting, pausing, and seeking a Video leave the Markdown Document
    byte-for-byte unchanged: a Video Player is presentation, and watching a document is not editing
    it. Nor does a Video ever start itself — a freshly projected Video is paused, because a document
    that plays at the reader is a document that has taken something from them.
  - **One Video plays at a time.** Starting a Video pauses every other one, wherever it is — the same
    document, another Tab, it makes no difference. Two Videos talking over each other is never what a
    reader asked for, and the reader cannot be listening to both. Only *starting* has this effect:
    pausing a Video leaves the others exactly as they were, since nothing has taken their place. The
    rule holds however the play was asked for — the reader's click on the still plate, or the Video
    Player's own controls once it is running.
  - **The Rendered Output shows a Video as a video.** Render emits a `<video controls>` element for a
    Video rather than an `<img>` that could never play, so an Export as HTML carries the same content
    the editor showed (INV-032). An Export as PDF shows the alt text, which is the only honest thing a
    page can show of a video.
- **Enforced by:** `Domain.VideoSource.IsVideo`, the single decision of what a Video Source is, shared
  by the projection and the render so the two can never disagree; the `MediaSource.Resolve` seam an
  Image and a Video both resolve through (INV-031); `VideoFormatting.CreateVideo`, the one composition
  the Projector and Insert Video share, carrying the `VideoRole` (the authored source and alt text)
  that Capture keys on for either presentation (INV-018); the `VideoPlayerView` control, which owns
  playback and holds nothing Capture reads; and the `VideoLinkExtension` registered on the shared
  `GfmPipeline`, which renders the `<video>` element.
- **The player is browser-backed, and that is not an implementation detail.** WPF's `MediaElement`
  plays through the legacy Windows Media Player pipeline, which on current Windows fails to decode
  ordinary H.264 MP4s (`0xC00D109B`, natural video size 0×0) — so a `MediaElement` player would satisfy
  the fallback rule above by showing alt text for nearly every video a user owns, which is not a Video
  Player at all. `VideoPlayerView` shows a `<video>` element in the app's embedded browser, which is
  already carried for Mermaid Diagrams (INV-047) and brings its own codecs. It is created on the *first
  play*, so an unwatched Video costs nothing and cannot have started itself, and the one-at-a-time rule
  lives on the `IsPlaying` callback that every play passes through — the reader's click, and the page's
  own report that it started.
- **The player's controls are the editor's, drawn in WPF.** The page is hosted through
  `WebView2CompositionControl` so that it renders into the WPF visual tree — a plain `WebView2` is a
  native child window and paints straight over the editor's chrome, the status bar included. The cost of
  that hosting is that a WPF hit-test inside the `RichTextBox` lands on nothing at all where the video
  is, so the browser could never answer a click: the Play Toggle and the Scrubber are the control's own,
  the editor routes the click to them, and they drive the page by script. Controls the reader cannot
  click would be worse than none, so the page is given none.
- **Tested by:** `VideoSourceTests.*_INV069`, `MarkdownRichEditorVideoTests.*_INV069`,
  `MarkdigMarkdownRendererTests.*_INV069`.

### INV-070 — The Diagram Builder authors any node/arrow Diagram Kind, and changing the kind keeps the diagram
- **Statement:** The Diagram Builder is not a flowchart tool that happens to draw boxes: it authors
  **every** node/arrow Diagram Kind — a Flowchart, a State Diagram, a Class Diagram, or an Entity
  Relationship Diagram — over one canvas and one Diagram Graph. Four rules bound it, all of them
  view-only until Insert (INV-053):
  - **It opens on the kind the diagram already is.** Opening the builder on a Mermaid Diagram reads its
    Diagram Kind from its header (INV-051), so a state diagram opens as a State Diagram and is written
    back as one. A diagram no kind claims — a sequence, gantt or pie diagram — opens as an empty
    Flowchart rather than being guessed at, and nothing is written unless the user Inserts.
  - **The pickers offer exactly that kind's sets.** The shape picker offers the current kind's Shape
    Set and the edge picker its Edge Set, so a shape or edge the kind cannot express is never on
    offer — which is what keeps the Diagram Graph valid by construction (INV-052). A new Diagram Node
    takes the kind's default shape and is named after what that kind calls one (a **State**, a class,
    an entity); a newly drawn Diagram Edge takes the kind's default Edge Kind. The direction picker is
    off for a kind whose Mermaid carries no Flow Direction (INV-051), though the chosen direction is
    kept so it returns when the kind does.
  - **Changing the kind keeps the diagram.** Switching kind keeps every Diagram Node and Diagram Edge,
    with their Node Ids, labels and connections; only a Node Shape or Edge Kind the new kind does not
    allow is **coerced** to that kind's default. Work is never thrown away by a change of mind, and the
    result is valid the moment it is made.
  - **Each kind draws itself on the canvas.** A Terminal is drawn as a filled circle rather than a box,
    a class relationship's marker sits at the **From** end, and an Entity Relationship cardinality
    marks both ends with a bar or a crow's foot — so the canvas reads as the kind it is, while the live
    Diagram Preview beside it stays the exact Mermaid rendering.
- **Enforced by:** `DiagramKinds` (the Shape Set, Edge Set, defaults and coercion, in the Domain);
  `DiagramGraph.WithKind`, which rebuilds the graph as another kind through that coercion and
  re-validates it; `DiagramBuilderViewModel.Kind`, whose setter coerces the presenters and re-raises
  the pickers and the source; and `DiagramEdgeGeometry` / `NodeShapeGeometryConverter`, which draw each
  Node Shape and Edge Kind on the canvas — hollow markers on their own layer, so Aggregation reads
  apart from Composition.
- **Tested by:** `DiagramBuilderViewModelKindTests.*_INV070`, `DiagramKindsTests.*_INV070`,
  `DiagramGraphTests.WithKind_*_INV070` and `DiagramEdgeGeometryTests` — in particular
  `New_FromExistingSource_OpensOnTheKindThatSourceAlreadyIs_INV070`,
  `ThePickers_OfferExactlyTheKindsOwnShapeSetAndEdgeSet_INV070`,
  `ChangingTheKind_CoercesAShapeOrEdgeKindTheNewKindDoesNotAllow_INV070`, and
  `WithKind_KeepsEveryNodeAndEdge_INV070`.

### INV-071 — Pinning a Tab moves it to the Pinned Row and changes nothing else
- **Statement:** A Tab is either an ordinary Tab or a **Pinned Tab**, and pinning is bookkeeping about
  a Tab rather than about what it holds. Four rules bound it:
  - **The two rows partition the Tabs.** Every open Tab is in exactly one row — the Pinned Row holds
    precisely the Pinned Tabs, the Ordinary Row precisely the rest — so no Tab is in both rows or in
    neither, and the two rows together are the Workspace's Tabs in Tab order (the Pinned Row first).
  - **A row with no Tabs collapses.** The Pinned Row is shown only while at least one Tab is pinned,
    and the Ordinary Row only while at least one Tab is unpinned: neither leaves an empty band behind
    when its last Tab goes, and either returns the moment a Tab joins it. The single exception keeps
    the strip from vanishing altogether — while **nothing** is pinned the Ordinary Row is shown even
    when empty, so an empty Workspace still presents a tab strip (and the new-tab button beside it,
    which sits outside both rows and is therefore never collapsed away with one).
  - **A Tab joins the end of the row it moves to.** Pin Tab appends the Tab to the Pinned Row and
    Unpin Tab appends it to the ordinary row; neither disturbs the order of the Tabs already there.
    A pin followed by an unpin may therefore leave a Tab further right than it started — a row is
    ordered by when its Tabs joined it, not by where they once were — but no Tab is ever lost or
    duplicated by the move.
  - **Pinning changes nothing but the row.** Pin Tab and Unpin Tab never change any Markdown Document,
    never end an Editor Session, and never change which Editor Session is the Active Session — pinning
    the Tab the user is *not* on does not steal them away from the one they are on, and pinning the
    Active Session's own Tab leaves it active. A Pinned Tab is not "pinned open": Close Tab and Close
    All Tabs close it like any other (INV-010, INV-072).
  - **A pin persists with its Tab.** Which Tabs are pinned is part of the Workspace State, so Restore
    reopens a Pinned Tab pinned (INV-037). Only saved documents are persisted, so an unsaved Tab's pin
    is not — there is no path to record it against.
- **Enforced by:** `WorkspaceViewModel` (the `PinnedTabs` / `UnpinnedTabs` rows, `PinTabCommand` and
  `UnpinTabCommand`, which move a Tab between the rows without touching `ActiveSession`), and
  `EditorSessionViewModel.IsPinned`, which the Workspace alone sets. `WorkspaceState.PinnedDocuments`
  and `JsonWorkspaceStateStore` carry the pins across runs; a state file written before pins existed
  simply restores nothing pinned.
- **Tested by:** `WorkspaceViewModelTabsTests.*_INV071` — in particular
  `Pin_MovesTheTabToTheEndOfThePinnedRow_INV071`,
  `Pin_LeavesTheActiveSessionAndTheDocumentAlone_INV071`,
  `Unpin_MovesTheTabToTheEndOfTheOrdinaryRow_INV071`,
  `TheTwoRows_PartitionTheOpenTabs_INV071`, and
  `Restore_ReopensAPinnedTabPinned_INV071`.

### INV-072 — Closing many Tabs never silently discards unsaved edits
- **Statement:** Close All Tabs closes every Tab; Close All But Pinned closes every Tab that is not a
  Pinned Tab, leaving the Pinned Row untouched. Both are bulk applications of Close Tab and neither
  weakens INV-010: each Tab holding unsaved edits is asked about in its turn, and **Cancel on any one
  Tab stops the whole action** — that Tab and every Tab not yet reached stay open, while the Tabs
  already closed (each saved or discarded by an explicit choice) stay closed. Closing every Tab leaves
  the Workspace empty rather than re-seeding a fresh one (INV-008).
- **Enforced by:** `WorkspaceViewModel.CloseAllTabsAsync` and `CloseAllButPinnedAsync`, which walk a
  snapshot of the Tabs to close and route each through the same `CloseSessionAsync` that INV-010
  governs, stopping at the first Tab the user keeps.
- **Tested by:** `WorkspaceViewModelTabsTests.*_INV072` — in particular
  `CloseAll_ClosesEveryTabIncludingPinned_INV072`,
  `CloseAllButPinned_LeavesThePinnedRowIntact_INV072`,
  `CloseAll_WhenCancelledOnOneTab_StopsAndKeepsTheRest_INV072`, and
  `CloseAll_PromptsForEachTabWithUnsavedEdits_INV072`.

### INV-073 — A Tab Tip names its Watched File in full
- **Statement:** Hovering a Tab shows its **Tab Tip**: the full path of the Watched File that Tab's
  Editor Session is editing, because the Tab itself shows only the file's name and two files of the
  same name are otherwise indistinguishable. A Tab whose Editor Session has **no** Watched File — an
  unsaved document — has no path to show and says so instead, rather than showing an empty tip or the
  bare name a second time. A Tab Tip is presentation-only in the strongest sense: showing one never
  changes the Markdown Document, the Editor Session, the Active Session, or which Tabs are pinned.
- **Enforced by:** `EditorSessionViewModel.TabTip`, a pure projection of `FilePath` alone, bound to
  each Tab's tooltip in the tab strip.
- **Tested by:** `EditorSessionViewModelTests.TabTip_GivenAWatchedFile_IsItsFullPath_INV073` and
  `EditorSessionViewModelTests.TabTip_WhenUnsaved_SaysThereIsNoFileYet_INV073`.

### INV-074 — A repaint on scroll costs by the Viewport, not by the document
- **Statement:** Scrolling repaints presentation only — the Editor Gutter's Line Numbers and Fold
  Toggles, Code Shading, the Spell Check squiggles, the Find highlights, the Change Highlight — and
  the work a repaint does is bounded by what the **Viewport** shows, not by how long the document is
  or by how far it has been scrolled. Four rules bound it:
  - **An overlay draws its Viewport Slice, and resolves layout for nothing else.** Asking WPF where a
    span sits (`TextPointer.GetCharacterRect`) forces it to resolve text layout, and that is the whole
    cost of a repaint. An overlay therefore resolves layout only for the members of its Viewport
    Slice: culling *after* asking is not culling at all. The count of layout resolutions per repaint
    is bounded by what the Viewport can hold — a few tens of lines — however many Code Regions,
    Misspellings or Matches the document contains.
  - **A Line Number is found from the Viewport, not counted from the start of the document.** The
    Editor Gutter numbers the lines the Viewport shows. It reaches them by anchoring at the Viewport
    and reading forward, so scrolling to the end of a long document costs no more than scrolling to
    the beginning. The ordinal a Line Number displays still counts every rendered line above it —
    including soft-wrapped continuations, excluding a Folded Section Body (INV-011) — but that count
    is *remembered* across repaints and recomputed only when the document's layout changes.
  - **A Document Extent is remembered until layout changes it.** What a repaint may cache is where
    things sit, keyed to a layout: an edit, a resize, a Fold or a re-Project invalidates it. Nothing
    about the Markdown Document is cached, and a stale cache can only mean an overlay draws in the
    wrong place for a frame — never that a document is read or written wrongly. Every one of these
    repaints stays presentation-only in the sense the surrounding invariants require (INV-011,
    INV-016, INV-017, INV-040, INV-060): making them cheaper never makes them writers.
  - **An overlay on a surface an outer view scrolls draws its Drawn Band.** In Page View the editing
    surface is laid out at its full height and the canvas around it scrolls, so the surface's own
    bounds are the whole document. An overlay there finds the Viewport through the canvas, draws the
    **Drawn Band** — the Viewport and one Viewport above and below — and draws again only when the
    Viewport leaves it, so a repaint never resolves layout for the whole document and most scroll
    frames cost the overlay nothing (the Spell Check squiggles of a 730 KB document took 2.1 s to draw
    before this rule).
- **Enforced by:** `UI.Scrolling.ViewportSlice` (the pure slice of a document-ordered set that a
  Viewport reaches) together with `EditorGutter`, `CodeShadingAdorner`, `SpellCheckAdorner`,
  `FindHighlightAdorner` and `ChangeHighlightAdorner`, each of which resolves layout only within its
  slice; `UI.Scrolling.DrawnBand`, which `SpellCheckAdorner` draws within and repaints by as the Page View
  canvas scrolls.
- **Tested by:** `ViewportSliceTests.*_INV074` and `DrawnBandTests.*_INV074`.

### INV-075 — A Wheel Notch moves the Viewport by a Scroll Step, and the Viewport travels there smoothly
- **Statement:** A Wheel Notch over a scrollable surface moves that surface's **Scroll Target** by one
  **Scroll Step**, and the Viewport then **Smooth Scrolls** to meet it. Four rules bound it:
  - **A Scroll Step is measured in lines of the surface, not in pixels.** One notch moves the number
    of lines the system is configured to scroll, multiplied by the surface's own line height — so a
    notch moves the same amount of *reading* whatever the surface's font, rather than a fixed distance
    that happens to be a line and a half here and three lines elsewhere. Where the system asks for a
    screen at a time, one notch is one Viewport.
  - **A wheel delta moves proportionally to its size.** A delta of more than one notch — which is how
    Windows reports a fast spin — travels proportionally further, and a sub-notch delta from a
    precision touchpad travels proportionally less rather than being rounded up to a whole step.
    Spinning harder therefore covers more ground, which is the whole of what makes a wheel feel
    responsive.
  - **Notches accumulate onto the Scroll Target.** A notch arriving while the Viewport is still
    travelling moves the Scroll Target further on rather than restarting the travel from where the
    Viewport currently is, so a burst of notches sums. The Scroll Target never leaves
    `[0, scrollable height]`.
  - **The Viewport's travel always terminates.** Each frame closes a fixed fraction of the remaining
    gap, and once the gap is under a pixel the Viewport lands exactly on the Scroll Target and the
    travel ends. An approach that only ever halves the distance would animate forever.
  Wheel handling is presentation-only in the sense INV-015, INV-058 and INV-074 require: it moves
  Viewports and never reads or writes a Markdown Document. A notch a surface cannot act on — it has
  no scrollable height, or it is already at the limit the notch pushes toward — is left unhandled for
  whatever else may want it, rather than swallowed.
- **Enforced by:** `UI.Scrolling.ScrollStep` (the pure arithmetic — the Scroll Step, the Scroll Target
  and the settling of a Viewport onto it) together with the `UI.Controls.SmoothScroll` behaviour,
  which reads the surface's metrics and moves its Viewport and does no arithmetic of its own.
- **Tested by:** `ScrollStepTests.*_INV075`.

### INV-076 — A Visual Document always has a line to type in
- **Statement:** A Visual Document is **never empty of blocks**. Projecting Markdown that yields no
  block at all — an empty document, or one holding nothing but whitespace — yields a single empty
  paragraph, so there is always a line the caret can sit in and a block a Formatting Action can act
  on. It is the counterpart of INV-055 at the other end of the document: that rule keeps the *last*
  block from trapping the caret, this one keeps a document from having no block to place it in.
- **Why:** Every block-level Formatting Action — Toggle Unordered List, Toggle Ordered List, Toggle
  Task List, Set Heading Level, Toggle Block Quote, Toggle Code — resolves the caret to the top-level
  block containing it and edits that block. In a document with no blocks the caret's own parent is
  the `FlowDocument`, and there is no block on either side of it to fall back to, so every one of
  those actions has nothing to act on and silently does nothing. The user clicks a live-looking
  button on a new document and the document does not change — the action appears broken until they
  happen to type a character first.
- **The paragraph is an affordance, not content.** **Capture drops it** — it is a trailing empty
  paragraph, which Capture already trims (INV-055) — so an empty document still Captures as the empty
  string. Projecting is unchanged as a pure function of its inputs (INV-003), and the Round-Trip
  still converges (INV-005): empty Markdown projects to one empty paragraph and Captures back to
  empty Markdown.
- **Enforced by:** `MarkdownToFlowDocumentProjector.Project`, which appends an empty paragraph when
  the projected document holds no blocks, and `FlowDocumentToMarkdownCapturer.Capture`, whose
  existing trailing-empty trim takes it back off again.
- **Tested by:** `MarkdownToFlowDocumentProjectorTests.*_INV076`,
  `WysiwygRoundTripTests.*_INV076`, and `MarkdownRichEditorListTests.*_INV076`.

### INV-077 — Enter on a Table's last row leaves the Table
- **Statement:** Pressing Enter while the caret is in the **last row** of a Table puts the caret on
  the **line below the Table** — the line INV-055 guarantees is there — rather than splitting the
  cell. It is the gesture that reaches that line: INV-055 promises the line exists, and this promises
  the user can get to it from where they are, without hunting for it with the mouse or reaching for
  the Source Panel.
- **Why:** A Table is a Block Island, and the last row is where a user runs out of document. Enter is
  what anyone reaches for to start a new line, and inside a cell WPF answers it by splitting the cell
  into a second paragraph — which a pipe table cannot express, so Capture discards it. The keystroke
  changes what is on screen and changes nothing in the Markdown Document: the one gesture the user
  tries is also the one that lies to them.
- **It never splits a cell.** A pipe table cell is one line, so Enter anywhere else in a Table moves
  the caret to the same column of the row below instead of splitting. Enter's meaning — go to the
  next line — is kept, and no edit is made that Capture would silently drop.
- **Moving the caret is not an edit.** Neither move changes a block, so the Markdown Document is
  untouched and the Editor Session gains no unsaved edits — a selection inside the Table is
  **collapsed rather than replaced**, because Enter here means "go to the next line" and not "type
  over this". The one document change it can make is the trailing line itself, when the Table ends
  the document and INV-055's paragraph is not there yet — and that paragraph is Capture-invisible for
  exactly the reason INV-055 gives.
- **Enforced by:** `TableEditing.TryLeaveTableAtCaret`, reached from
  `MarkdownRichEditor.OnPreviewKeyDown` alongside the Task List's Enter (INV-023), and using the same
  `VisualDocumentTraversal.EnsureParagraphAfter` seam INV-055 uses so the line below a Table is minted
  in exactly one place.
- **Tested by:** `MarkdownRichEditorTableTests.*_INV077`.

### INV-078 — Enter on an empty line in a Block Quote leaves the quote
- **Statement:** Pressing Enter while the caret sits on an **empty line of a Block Quote** takes that
  line out of the quote: it becomes a plain paragraph below the quote, and the caret goes with it.
  Two Enters at the end of a quoted paragraph are therefore how a user stops quoting and carries on
  writing — the first opens the empty line, the second leaves.
- **Why:** A Block Quote has no closing mark to type past. Everything a user writes inside one stays
  inside it, and the only other ways out are Toggle Block Quote (which unquotes the paragraph they
  are standing in rather than starting a new one) and the mouse. Enter on a blank line is the gesture
  every editor answers with "you are done with this block", and the empty quoted line it otherwise
  leaves behind is captured as a bare `>` the user never meant to write.
- **It leaves from where the caret is.** An empty line in the middle of a Block Quote splits it: the
  blocks above it stay in the quote, the blocks below it become a second Block Quote, and the new
  paragraph sits between them. Those blocks are **moved**, never rebuilt, so their content and kind
  survive exactly as they do under Toggle Block Quote (INV-028).
- **A quote left with nothing in it goes away.** When the empty line was the Block Quote's only
  block, the quote is removed rather than left behind empty — an empty quote is a left rule
  around nothing, and Capture would emit a stray `>` for it.
- **Only an empty line leaves.** A line holding anything at all — text, a soft break, an Image —
  is a line the user is still writing, so Enter breaks it exactly as WPF always has. So does Enter on
  an empty line inside a List or a Definition List within a quote: that line belongs to the structure
  it is in, which answers Enter its own way.
- **It leaves one level at a time.** Inside a nested Block Quote the line leaves into the quote
  around it, not straight to the top level, because that is the one level the user asked to leave.
- **Enforced by:** `QuoteFormatting.TryLeaveQuote`, reached from
  `MarkdownRichEditor.OnPreviewKeyDown` alongside the Task List's Enter (INV-023) and the Table's
  (INV-077), and moving blocks through the same rules `QuoteFormatting` already applies (INV-028).
- **Tested by:** `MarkdownRichEditorQuoteTests.*_INV078`.

### INV-079 — A Pointer Selection selects exactly what the pointer passed over
- **Statement:** Dragging the pointer across the Visual Document selects exactly the characters the
  pointer travelled over — no more. Two rules bound it:
  - **It selects by character, never by word.** A drag that stops half-way through a word selects
    half a word. WPF's `RichTextBox` turns **Auto Word Selection** on by default (its `TextBox`
    sibling leaves it off), which rounds both ends of a drag out to whole words and, in a block that
    wraps, runs the selection on past the pointer to the end of the block. The editing surface turns
    it off.
  - **The surface's inset is part of the text layout, not padding around it.** The space between the
    editing surface's edge and its text — the **Content Inset**, in Page View the Page's Print
    Margins (INV-061) — rides on the Visual Document's own page padding, never on the control's
    `Padding`. WPF does not account for a `RichTextBox`'s `Padding` when a drag extends a selection on
    a surface whose own scrolling is off, which the Page View surface was until it covered only the Sheet
    Window (INV-096) — and the Margins stay on the document either way: the moving end lands
    `Padding.Top` pixels *below* the pointer, so an inch of Page Margin dragged the selection a full
    inch down the page and, on a short document, on to its last line. The whole-Page filler below the
    last line is not part of the inset at all: it is drawn behind the surface with the rest of the Sheet
    (INV-096), because it changes whenever the content grows by a line and changing the Visual
    Document's page padding re-lays out every line of the document.
- **Why:** A selection is the user pointing at text. An editor that selects something other than what
  was pointed at cannot be used to edit precisely — every Formatting Action, Copy, and typed
  replacement lands on the wrong text, and the user cannot see why.
- **Enforced by:** `MarkdownRichEditor` setting `AutoWordSelection` to false in its constructor (in
  the control rather than its ResourceDictionary: it is selection behaviour, not look, and no Style is
  in play before the control is in a window), and its `ContentInset` dependency property, which
  applies the inset to `Document.PagePadding` and re-applies it after each projection (a projection
  mints a fresh Visual Document), and again once its template is in place (a `RichTextBox` resets the
  page padding then). `PageView` sets the Print Margins through `ContentInset` and keeps the surface's
  own `Padding` at zero while Page View is on, so the Margins are exactly what the Page Setup asked for.
- **Tested by:** `MarkdownRichEditorSelectionTests.*_INV079` (Auto Word Selection is off; a partial
  word stays a partial word; the inset reaches the document and survives a re-projection) and
  `PageViewTests.*_INV079` (entering Page View puts the Margins on the document and leaves the
  control's `Padding` at zero; exiting restores it). A real drag is a pointer gesture the headless STA
  tests cannot make — it was observed in the running app.

### INV-080 — A new Markdown Document is saved where the user is browsing
- **Statement:** Saving a Tab that has no Watched File yet opens the save prompt in the **Save
  Folder** — the folder the open Folder Workspace is showing. Four rules bound it:
  - **Nothing selected means the root.** With a Folder Workspace open and no row highlighted in the
    Folder Panel, the Save Folder is the open root.
  - **A Selected Folder is that folder.** Highlighting a Folder in the Folder Tree makes it the Save
    Folder, so a new document lands in the subfolder the user is looking at.
  - **A Selected File is the folder holding it.** A new document lands *beside* the document being
    read, not inside it. A File at the root therefore names the root.
  - **It offers, it never redirects.** The Save Folder is only where the prompt opens; the user is
    free to save anywhere from there. A Tab that already has a Watched File is saved where that file
    lives and is never prompted at all, and with no Folder Workspace open no folder is offered.
- **Note (INV-083):** The Selected Folder Entry follows the Active Session, so switching to an unsaved
  Tab leaves nothing selected and the Save Folder falls back to the root. Highlighting a Folder after
  that still names it: the highlight changes only when the Active Session does.
- **Note (INV-087, INV-088):** New Document no longer makes an unsaved Tab — it makes its file first,
  in place in the Folder Panel or through this same prompt — so the rule matters for the untitled Tab
  the Workspace starts with, and for Save As, which opens its prompt here too.
- **Why:** A Folder Workspace turns the editor into a knowledge base, and every document a user makes
  while browsing one belongs in it. Opening the prompt at whatever folder Windows last used makes the
  user navigate back to where they already were, and quietly scatters a vault across the disk.
- **Enforced by:** `FolderWorkspace.SaveFolderFor` — the pure rule, which resolves a Selected Folder
  Entry to a folder path against the root and falls back to the root for an entry the Folder Tree no
  longer holds (the live refresh rebuilds the tree, INV-044); `FolderWorkspaceViewModel.SelectedEntry`
  and its derived `SaveFolder`, with the `FolderPanel` Control republishing its highlighted row through
  its `SelectedEntry` dependency property (a `TreeView`'s own `SelectedItem` is read-only, so it cannot
  carry the binding) and the Workspace binding it `OneWayToSource`; and
  `WorkspaceViewModel.TrySaveAsync` passing it to `IFilePicker.PickSave`, which the `Win32FilePicker`
  applies as the dialog's `InitialDirectory` when that folder still exists. Selecting a row remains
  browsing — it opens and edits nothing (INV-043).
- **Tested by:** `FolderWorkspaceTests.SaveFolderFor_*_INV080` (the pure rule for nothing selected, a
  Folder, a nested Folder, a File, and a root-level File), `FolderWorkspaceViewModelTests.*_INV080`
  (no folder open offers none; the root, a subfolder, and a File's folder; a selection the tree has
  lost falls back to the root; a new root clears the selection),
  `FolderPanelTests.*_INV080` (a highlighted Folder and File are republished, and highlighting
  activates nothing), and `WorkspaceViewModelTests.Save_ANewDocument_*_INV080` (the picker is offered
  the open folder, the selected subfolder, or nothing at all).

### INV-081 — Delete File removes a File only when the user confirms, and never silently discards unsaved edits
- **Statement:** Delete File removes a File's Markdown Document from disk. It is one of the two Folder
  Panel actions that change the filesystem, with Rename File (INV-082); everything else the panel does
  is browsing (INV-043). Five rules bound it:
  - **Only a File.** Delete File applies to a File that the Folder Tree holds. A Folder cannot be
    deleted from the Folder Panel, and neither can an entry the live refresh has already dropped
    (INV-044).
  - **Only when the user confirms.** The user is always asked whether they are sure, and the question
    names the File. Answering No deletes nothing and changes nothing: not the Folder Tree, not any Tab,
    and not the Recent Files.
  - **Recoverable.** The file goes to the Recycle Bin rather than being erased, so a mistaken delete
    can be undone from Windows. Where Windows cannot recycle it (a file on a network share, say),
    Windows itself warns before erasing it for good, and declining keeps the file.
  - **An open File's Tab closes first, through Close Tab.** If the File is open in a Tab, that Tab is
    closed the same way Close Tab closes it, so its unsaved edits are asked about (INV-010). Save writes
    them before the file is recycled, so the recycled copy holds them. Discard drops them. Cancel keeps
    the Tab and cancels the delete, and the file stays on disk.
  - **The Folder Tree and the Recent Files let it go.** Once the file is deleted, the Folder Tree is
    refreshed so the File no longer appears, and its path leaves the Recent Files. A File that had
    already gone from disk counts as deleted.
- **Why:** Tidying a knowledge base means removing notes as well as adding them, and the Folder Panel
  is where the user is already looking at them. Deleting is the one thing there that cannot be undone
  from inside the editor, so it is gated twice: by the question, and by the Recycle Bin.
- **Enforced by:** `FolderWorkspace.CanDelete`, the pure rule (a File that the tree still holds);
  `FolderWorkspaceViewModel.DeleteAsync` and its `DeleteEntryCommand`, which ask the
  `IDeleteFilePrompt`, close the Tab through the `CloseFile` callback (wired to
  `WorkspaceViewModel.CloseFileAsync`, which goes through `CloseSessionAsync`), delete through the
  `IFileDeleter` port, refresh the Folder Tree, and then report `FileDeleted` (wired to drop the path
  from the Recent Files); the `RecycleBinFileDeleter` adapter; and the `FolderPanel` Control, which
  raises its `DeleteCommand` from a File row's context menu or the Delete key, and never from a Folder.
- **Tested by:** `FolderWorkspaceTests.CanDelete_*_INV081` (a File in the tree, a nested File, a
  Folder, an entry the tree no longer holds, nothing); `RecentFilesTests.Remove_*_INV081`;
  `FolderWorkspaceViewModelDeleteFileTests.*_INV081` (the question names the File; No changes
  nothing; Yes deletes the canonical path and refreshes the tree; the Tab closes before the delete and
  a cancelled close cancels it; a Folder is never asked about; a File already gone counts as deleted;
  a declined permanent delete keeps the file); `WorkspaceViewModelDeleteFileTests.*_INV081` (an open
  File's Tab closes; unsaved edits are asked about, Save writes them before the file is recycled, and
  Cancel keeps both Tab and file; the path leaves the Recent Files; other Tabs are left alone);
  `FolderPanelTests.*_INV081` (the Delete key and the context menu reach a File, never a Folder, and
  the context menu selects the File it opens on); and `RecycleBinFileDeleterTests.*_INV081` (the file
  leaves its folder; a missing file is reported).

### INV-082 — Rename File gives a File a valid New Name in its own folder, never overwrites, and an open Tab follows it
- **Statement:** Rename File gives a File's Markdown Document a New Name on disk, in the folder it
  already sits in. It is the other Folder Panel action that changes the filesystem, with Delete File
  (INV-081); everything else the panel does is browsing (INV-043). Six rules bound it:
  - **Only a File.** Rename File applies to a File that the Folder Tree holds. A Folder cannot be
    renamed from the Folder Panel, and neither can an entry the live refresh has already dropped
    (INV-044).
  - **Only when the user commits.** The name is edited in place on the File's row. Enter, or moving
    away from the row, commits the New Name. Escape changes nothing, and neither does a New Name that
    is exactly the File's current name.
  - **The New Name is tidied, and stays a Markdown Document in the same folder.** Spaces before and
    after it, and dots after it, are dropped, as Windows would drop them. A New Name without a Markdown
    extension keeps the File's own, so `Ideas` renames `note.md` to `Ideas.md` and `v1.2` renames it
    to `v1.2.md`. A renamed File therefore never leaves the Folder Tree by becoming something that is
    not Markdown.
  - **A New Name that cannot be used is refused, and never overwrites.** It is refused when it is
    blank; when it holds a character Windows forbids in a file name (`\ / : * ? " < > |`, or a control
    character), which also keeps the File in its own folder; when it is a name Windows reserves for a
    device (`CON`, `PRN`, `AUX`, `NUL`, `COM1`–`COM9`, `LPT1`–`LPT9`, with or without an extension);
    when another entry in the same folder already has it, compared without regard to capitals; and
    when another Tab already holds the file of that name, which would open one file in two Tabs
    (INV-009). Changing only the capitals of the File's own name is allowed. A refusal tells the user
    why and changes nothing: not the file, not the Folder Tree, not any Tab, and not the Recent Files.
    A name the disk itself will not accept (a file the Folder Tree does not show already has it, say)
    is refused the same way, since the file is never overwritten.
  - **An open File's Tab follows it.** If the File is open in a Tab, that same Tab now holds the file
    at its new path, and shows its New Name. Its text, its unsaved edits, and any Conflict are kept
    exactly as they were: nothing is asked, loaded, or saved. Watching follows the file to its new path
    (INV-007), and the rename itself is not an External Change.
  - **The Folder Tree and the Recent Files follow it.** Once the file is renamed, the Folder Tree is
    refreshed so the File appears under its New Name, still highlighted, and its path in the Recent
    Files is replaced by the new one, in the same place. A File that has already gone from disk is not
    renamed: the user is told, and the Folder Tree is refreshed so it no longer appears.
- **Why:** A knowledge base grows by renaming notes as well as adding them, and the Folder Panel is
  where the user is already looking at them. F2 is where every Windows file tree puts it. Renaming a
  document must not cost the user their open Tab or their unsaved work, and a typo in the New Name must
  never destroy another file.
- **Enforced by:** `FolderWorkspace.CanRename` and `FolderWorkspace.Rename`, the pure rules: a File the
  tree still holds, and the tidied New Name, its new relative path, or its `NameRefusal`, returned as
  a `FileRename`; `RecentFiles.Rename`; `FolderWorkspaceViewModel.RenameAsync` and its
  `RenameEntryCommand`, which apply the rule, refuse a New Name another Tab holds through the
  `IsFileOpen` callback, rename through the `IFileRenamer` port, explain a refusal through the
  `IRenameFileNotice` port, report `FileRenamed` (wired to `WorkspaceViewModel.FollowRenamedFileAsync`,
  which points the Tab at the new path through `EditorSessionViewModel.FollowRename` and renames the
  path in the Recent Files), and refresh the Folder Tree; the `FileSystemFileRenamer` adapter, which
  moves the file without overwriting; and the `FolderPanel` Control, which starts editing a File row's
  name in place from F2 or the File's context menu (never a Folder's), commits it on Enter or on focus
  leaving the edit box, cancels it on Escape, raises its `RenameCommand` with a `RenameFileRequest`,
  and highlights the renamed row once the rebuilt Folder Tree holds it.
- **Tested by:** `FolderWorkspaceTests.CanRename_*_INV082` and `FolderWorkspaceTests.Rename_*_INV082`
  (a File in the tree, a nested File, a Folder, a dropped entry; the New Name is tidied and keeps a
  Markdown extension; each refusal; a change of capitals is allowed; an identical name is unchanged);
  `RecentFilesTests.Rename_*_INV082`; `FileSystemFileRenamerTests.*_INV082` (the file moves; a change of
  capitals works; a taken name is never overwritten; a missing file is reported);
  `EditorSessionViewModelTests.FollowRename_*_INV082`; `FolderWorkspaceViewModelRenameFileTests.*_INV082`
  (the canonical paths are renamed and the tree refreshed; each refusal is explained and changes
  nothing; an unchanged name does nothing; a Folder is never renamed; a disk failure is explained; a
  File already gone is explained and drops out of the tree); `WorkspaceViewModelRenameFileTests.*_INV082`
  (an open File's Tab follows with its unsaved edits, asking nothing and saving nothing; the Recent Files
  follow; a New Name another Tab holds is refused); and `FolderPanelRenameTests.*_INV082` (F2 and the context
  menu start editing a File, never a Folder; Enter commits the typed New Name, Escape and an unchanged
  name commit nothing, focus leaving the edit box commits; Enter and Delete while editing neither open
  nor delete the File; the renamed row is highlighted after the rebuild).

### INV-083 — The Folder Panel follows the Active Session
- **Statement:** While a Folder Workspace is open, the Selected Folder Entry is the **File holding the
  Active Session's Watched File** — so the Folder Tree shows where the document being edited lives,
  without the user going to find it. Five rules bound it:
  - **Changing the Active Session changes the highlight.** Selecting a Tab follows it, and so does
    every other way a Tab becomes the Active Session: opening a document, activating a File in the
    Folder Panel itself, and Restoring the last run's Tabs. So does the Active Session getting a
    different file without a change of Tab — Save As (INV-088), or saving an untitled Tab — once the
    Folder Tree has been refreshed to hold it.
  - **Only a File the Folder Tree holds.** The Watched File is followed only when it resolves to a
    File of the open Folder Tree, compared as absolute paths without regard to capitals (as INV-009
    compares them). A document outside the open root has no row to highlight.
  - **Anything else leaves nothing selected.** An Active Session with no Watched File (an unsaved
    Tab), a Watched File the Folder Tree does not hold, and an empty Workspace with no Active Session
    at all, each leave **no** Selected Folder Entry — so the panel never highlights a row that is not
    the document on screen. The Save Folder then falls back to the open root (INV-080), and
    highlighting a Folder by hand afterwards still names it.
  - **Opening a Folder Workspace follows it too.** A newly opened or Restored root highlights the
    Active Session's File when the new tree holds it, so opening the folder a document lives in shows
    it at once (INV-045). A different root is otherwise a fresh tree with nothing selected.
  - **Following is browsing.** It highlights and reveals only — every Folder above the File is
    Expanded and the row scrolled into view — and it activates nothing: no Tab opens, no Markdown
    Document, Editor Session, or file on disk changes (INV-043).
- **Why:** A Folder Workspace turns the editor into a knowledge base, and the panel is the map of it.
  A map that does not say where you are makes the user hunt down the document they already have open
  every time they come back to it — and the hunt is worst exactly where it matters, deep in a tree of
  folders. Following the Tabs is also what every editor with a file tree does, so it is what a user
  arrives expecting.
- **Enforced by:** `FolderWorkspace.FileFor` — the pure rule resolving an absolute path to the File the
  Folder Tree holds for it, or none; `FolderWorkspaceViewModel.FollowActiveSession`, which sets the
  `SelectedEntry` from it and remembers the path so a root opened later follows it as well; the
  `WorkspaceViewModel`'s `ActiveSession` setter pushing the new Tab's `FilePath` through it; and the
  `FolderPanel` Control, whose `SelectedEntry` is bound `TwoWay` so the Workspace can drive it, and
  which reveals the pushed entry's row — Expanding every Folder above it and bringing it into view —
  without running its `ActivateCommand`.
- **Tested by:** `FolderWorkspaceTests.FileFor_*_INV083` (a File at the root, a nested File, a
  different capitalisation, a path outside the root, a path the tree does not hold, a Folder's own
  path, and null); `FolderWorkspaceViewModelFollowActiveSessionTests.*_INV083` (the File is selected;
  a path outside the root and no path at all select nothing; following opens no document; a root
  opened or Restored afterwards follows the remembered path);
  `WorkspaceViewModelFollowActiveSessionTests.*_INV083` (changing the Active Session follows it,
  opening a document follows it, an unsaved Tab clears the highlight, and an emptied Workspace clears
  it); and `FolderPanelFollowTests.*_INV083` (a pushed entry highlights its row, a nested one Expands
  the Folders above it and is brought into view, an entry the tree does not hold highlights nothing,
  and following activates nothing).

### INV-084 — What Git ignores is dimmed in the Folder Tree, never hidden
- **Statement:** A Folder Entry the Git repository holding the root ignores is **Ignored**, and the
  Folder Panel draws its name in the Ignored color — exactly as VS Code's Explorer draws an ignored
  resource (`gitDecoration.ignoredResourceForeground`: `#8C8C8C` on the dark theme, `#8E8E90` on the
  light). Five rules bound it:
  - **Git decides.** An entry is Ignored when `git check-ignore` reports it — through a `.gitignore` at
    any level, `.git/info/exclude`, or the user's global excludes — and not when the pattern that
    matched it is a `!` negation, which re-includes it. A file Git tracks is not Ignored, whatever the
    patterns say, because `git check-ignore` does not report it.
  - **Ignoring is inherited.** Everything beneath an Ignored Folder is Ignored, at any depth, as it is
    to Git itself: a folder Git skips is skipped whole.
  - **Dimmed, never hidden.** An Ignored entry stays in the Folder Tree in its place and order
    (INV-042). It browses, opens, highlights, Follows the Active Session, and is deleted, renamed, or
    created in exactly as any other entry is — Ignored is how it looks, not what it can do. A
    highlighted row draws its name in the highlight's own color, so it stays readable.
  - **No Git, nothing Ignored.** A root that is not inside a Git repository, a machine without Git, and
    a Git that fails or takes too long each leave nothing Ignored, rather than failing to open the
    folder. The Folder Tree is still built.
  - **It follows the disk.** A changed `.gitignore` or `.git/info/exclude` rebuilds the tree, so an
    entry becomes Ignored, or stops being, without the user reopening the folder (INV-044). For a root
    opened inside a repository, that includes every `.gitignore` above it up to the repository's root,
    and the repository's own `.git/info/exclude`.
- **Why:** Showing every folder (INV-042) brings build output, package caches and other generated
  folders into the tree. Hiding them would hide real folders from the user; dimming them says "this is
  not your content" while leaving it one click away — which is what VS Code does, so it is what a user
  who knows VS Code expects.
- **Enforced by:** `FolderListing.Ignored` and the pure `FolderWorkspace.From`, which marks
  `FolderEntry.IsIgnored` for every listed Ignored path and everything beneath an Ignored Folder; the
  `GitIgnoreChecker` (Infrastructure), which runs `git check-ignore -v -z --stdin` in the root exactly
  as VS Code's Git extension does, drops `!` matches, and answers nothing when Git is absent, fails, or
  times out; `FileSystemMarkdownFolderReader`, which asks it, level by level through one
  `GitIgnoreSession`, about every path it lists and lists an Ignored Folder unread (INV-091); and the
  `FolderPanel`'s `FolderTreeTemplate`, which draws an Ignored row's name in `IgnoredTextBrush` unless
  the row is highlighted.
- **Tested by:** `FolderWorkspaceIgnoredTests.*_INV084` (a listed Ignored folder and file are Ignored,
  their descendants inherit it, nothing else is, and the tree is otherwise unchanged);
  `FolderPanelNewFolderTests.*_INV084` (a row is Ignored exactly when its entry is, and a rebuild that
  changes it updates the same row);
  `GitIgnoreCheckerTests.*_INV084` (ignored folders and files, a file inside an ignored folder, a `!`
  negation, a tracked file, a root that is not a repository, and a root nested inside one); and
  `FileSystemMarkdownFolderReaderTests.*_INV084` (the listing names what Git ignores); and
  `FileSystemFolderWatcherTests.IgnoreSourcesAbove_*_INV084` (the ignore files above a nested root; none
  for a repository's root or outside any repository).

### INV-085 — New Folder creates an empty Folder in the Save Folder, only when the user commits a valid Entry Name
- **Statement:** New Folder creates an empty folder on disk. It is one of the Folder Panel actions that
  change the filesystem, with Delete File (INV-081), Rename File (INV-082) and New File (INV-086);
  everything else the panel does is browsing (INV-043). It is VS Code's Explorer **New Folder**. Five
  rules bound it:
  - **It is created in the Save Folder.** A Selected Folder gets the new folder inside it; a Selected
    File gets it beside itself, in the folder holding it; and with nothing selected — or an entry the
    live refresh has dropped — it goes in the root (INV-080). Right-clicking empty space in the panel
    selects nothing, so its New Folder goes in the root, as it does in VS Code.
  - **Only when the user commits.** The **New folder** button in the panel's header and **New folder** on
    the panel's context menu — over any row or over empty space — each open an empty name editor at the
    top of the Save Folder, which is Expanded to show it. Enter, or moving away from the editor, commits
    the Entry Name. Escape, and an Entry Name that is blank once tidied, create nothing and say nothing,
    as in VS Code.
  - **The Entry Name may be a path.** `a/b` (or `a\b`) creates `b` inside `a`, creating `a` too when it
    is not there, as VS Code does. Every name in it is tidied — spaces before and after, and dots after,
    dropped — and gains no extension.
  - **An Entry Name that cannot be used is refused, and never overwrites.** It is refused when one of its
    names is blank; when it starts with a separator; when a name holds a character Windows forbids
    (`: * ? " < > |`, or a control character) or is one Windows reserves for a device, with or without
    an extension; and when the Folder Tree already holds an entry at that path, or a File on the way to
    it, compared without regard to capitals. A refusal tells the user why and changes nothing. A path
    the disk itself holds already (a file the Folder Tree does not show, say) is refused the same way,
    since nothing is ever overwritten.
  - **The new Folder is shown, highlighted.** Once created, the Folder Tree is refreshed; the new Folder
    appears in it, empty (INV-042), and is the Selected Folder Entry, revealed — so it is the Save Folder
    for the next new document. No Tab and no Markdown Document changes.
- **Why:** A knowledge base grows new topics as well as new notes, and the Folder Panel is where the
  user is already organising them. Going out to Windows Explorer to make a folder, then back, breaks
  the flow — and VS Code, the tree the user knows, makes a folder in place.
- **Enforced by:** `FolderWorkspace.SaveFolderEntryFor` and `FolderWorkspace.NewFolder`, the pure
  rules: where the new folder goes, and the tidied Entry Name, the new Folder's relative path, or its
  `NameRefusal`, returned as an `EntryCreation`; `EntryName`, which splits, tidies and checks a path of
  names; `FolderWorkspaceViewModel.NewFolderAsync` and its `NewFolderCommand`, which apply the rule,
  create through the `IEntryCreator` port, explain a refusal or a disk failure through the
  `INewEntryNotice` port, and refresh the Folder Tree; the `FileSystemEntryCreator` adapter, which
  refuses a path that anything already has; and the `FolderPanel` Control, whose `CreateFolder` command
  opens the name editor at the top of the Save Folder, commits it on Enter or on focus leaving it,
  abandons it on Escape or a blank name, raises its `NewFolderCommand` with a `NewEntryRequest`, and
  highlights the new Folder once the rebuilt Folder Tree holds it.
- **Tested by:** `FolderWorkspaceNewFolderTests.*_INV085` (the Save Folder for a Folder, a File,
  nothing, and a dropped entry; the Entry Name is tidied, may be a path, and gains no extension; each
  refusal); `FileSystemEntryCreatorTests.*_INV085` (the folder is created, with the folders on the way;
  a path a folder or a file already has is never overwritten); `FolderWorkspaceViewModelNewFolderTests.*_INV085`
  (the canonical path is created and the tree refreshed; each refusal is explained and creates nothing;
  a disk failure is explained; nothing is created with no Folder Workspace open); and
  `FolderPanelNewFolderTests.*_INV085` (the command opens an empty editor in the Save Folder, Expanding
  it; Enter and focus leaving commit the typed name; Escape and a blank name commit nothing; a rebuild
  while typing keeps the editor; the context menu offers New folder over a Folder, a File, and empty
  space, and only the new-entry actions over a Folder; the new Folder is highlighted after the rebuild).

### INV-086 — New File creates an empty Markdown Document in the Save Folder and opens it
- **Statement:** New File is VS Code's Explorer **New File**: it creates an empty Markdown Document on
  disk and opens it in a Tab. It is New Folder's twin (INV-085) — the same Save Folder, the same name
  editor, the same Entry Name rules and refusals, never overwriting — with four differences:
  - **Where the editor goes.** The empty name editor appears at the top of the Save Folder's **files**,
    below its Folders, where VS Code puts it.
  - **It stays Markdown.** A last name without a Markdown extension gains `.md` — `ideas` creates
    `ideas.md` — so the new file is a Markdown Document the Folder Tree shows; `ideas.markdown` keeps its
    own. An Entry Name ending in a separator (`drafts/`) creates a Folder instead, exactly as New Folder.
  - **It opens, ready to type into.** Once created, the file opens as a Watched File in a new Tab,
    which becomes the Active Session, the Folder Tree highlights it (INV-083), and keyboard focus moves
    to the editor, as VS Code's does. Nothing is saved: the file is created empty and the Tab starts
    with no unsaved edits. A file gone again before it could open opens nothing.
  - **Where it is reached.** The **New file** button in the Folder Panel's header, **New file** on the
    panel's context menu, and New Document while a Folder Entry is selected (INV-087).
- **Why:** In a knowledge base a new note belongs somewhere from its first keystroke. Naming it where it
  goes, as VS Code does, means it never needs a save prompt at all, and Rename File and Delete File
  (INV-081, INV-082) make changing one's mind cheap.
- **Enforced by:** `FolderWorkspace.NewFile`, the pure rule, returning an `EntryCreation`;
  `FolderWorkspaceViewModel.NewFileAsync` and its `NewFileCommand`, which create through
  `IEntryCreator.CreateFileAsync`, refresh the Folder Tree, open the file through the `OpenFile`
  callback (the same dedupe-and-load path as the picker, INV-009), and ask for the editor through the
  `FocusEditor` callback (wired to `WorkspaceViewModel.RequestEditorFocus`, which the editor answers
  through the `FocusOnRequest` behavior); `FileSystemEntryCreator`, which never
  overwrites; and the `FolderPanel`'s `CreateFile` command and its `NewFileCommand`.
- **Tested by:** `FolderWorkspaceNewFileTests.*_INV086` (the Save Folder; `.md` added, a Markdown
  extension kept; a path; a trailing separator makes a Folder; each refusal);
  `FileSystemEntryCreatorTests.*_INV086`; `FolderWorkspaceViewModelNewFileTests.*_INV086` (the file is
  created, the tree refreshed, the file opened, and the editor asked for; a refusal, a disk failure,
  or a file gone before it opens opens nothing); `FocusOnRequestTests.*_INV086`; and
  `FolderPanelNewFileTests.*_INV086` (the editor goes below the Folders; Enter commits; Escape and a
  blank name commit nothing).

### INV-087 — New Document always makes a file: in place with a Folder Entry selected, otherwise through the save prompt
- **Statement:** New Document (Ctrl+N, and the New document buttons) never leaves an untitled document
  behind. Two rules bound it:
  - **A Folder Entry selected: New File.** With a Folder Workspace open and a Folder Entry selected, New
    Document is New File in the Save Folder (INV-086): the Folder Panel is shown, on its Side Dock tab,
    and its name editor opens there.
  - **Nothing selected: ask first.** With nothing selected, or no Folder Workspace open, the save prompt
    opens at once — in the Save Folder, which is the open root when a Folder Workspace is open (INV-080)
    — suggesting `Untitled.md`. The picked file is created empty (the prompt itself asks before
    replacing a file that is there) and opened in a new Tab, which becomes the Active Session, with the
    Folder Tree refreshed first so it highlights the file (INV-083) and keyboard focus in the editor.
    A file another Tab already holds brings that Tab forward instead and is not overwritten (INV-009).
    Cancelling the prompt creates nothing and opens no Tab.
- **Why:** The user asked for it: a new document should be saved from the start, not at the first
  Ctrl+S, where the folder the user meant has long since been lost to a change of Tab.
- **Enforced by:** `WorkspaceViewModel.NewDocumentAsync`, run by `NewCommand`, which asks the
  `FolderWorkspaceViewModel` to start New File (`RequestNewFile`, observed by the `FolderPanel` through
  its `NewFileRequest` property) or otherwise prompts through `IFilePicker.PickSave`, creates the file
  through the `IDocumentStore`, and opens it through `OpenPathAsync`.
- **Tested by:** `WorkspaceViewModelNewDocumentTests.*_INV087` (a selected Folder or File requests New
  File and shows the Folder Panel; nothing selected, and no Folder Workspace, prompt in the Save Folder
  and open the created file, highlighted and with the editor asked for; a file another Tab holds is
  not overwritten; cancelling creates and opens nothing) and
  `FolderPanelNewFileTests.ANewFileRequest_*_INV087` (the request opens the name editor once).

### INV-088 — Save As saves the Active Session to a file the user picks
- **Statement:** Save As (Ctrl+Shift+S) always prompts, even for a Tab with a Watched File: the prompt
  opens in that file's own folder with its name, or in the Save Folder for a Tab without one (INV-080).
  The Tab's text is saved to the picked file, and the Tab then holds and watches it (INV-007); the file
  it had before is left on disk as it was. The Folder Panel Follows the Tab to its new file (INV-083) —
  highlighting it, or nothing when it lies outside the open root — so the Save Folder the next New
  Document uses names where the document now lives. Cancelling saves nothing. Picking a file another Tab holds
  saves nothing and brings that Tab forward instead, so the user sees at once why, and one file is never
  open in two Tabs (INV-009). Picking the Tab's own file is a plain save.
- **Why:** With New Document saving into the folder being browsed (INV-087), Save As is the one way to
  put a document somewhere else — as in every editor.
- **Enforced by:** `WorkspaceViewModel.SaveAsActiveAsync` and its `SaveAsCommand`, bound to Ctrl+Shift+S.
- **Tested by:** `WorkspaceViewModelNewDocumentTests.SaveAs*_INV088` (the prompt's folder and name for a
  Tab with and without a file; the Tab holds the picked file and the old one is untouched; the tree
  highlights the new file, or nothing outside the open root; cancelling; a file another Tab holds;
  available with nothing unsaved) and `WorkspaceViewModelNewDocumentTests.Save_AnUntitledTab_*_INV080_INV083`.

### INV-089 — A Startup Document opens the Folder Workspace it lives in
- **Statement:** Opening a Startup Document (INV-020) — at launch, or forwarded to the running editor
  by a later launch — also brings the Folder Panel to where that file lives, so the user who
  double-clicked a `.md` file in Windows Explorer sees its folder. Four rules bound it:
  - **Its folder becomes the root.** When no Folder Workspace is open, or the open Folder Tree does not
    hold the Startup Document's File (INV-083), the folder containing the Startup Document is opened as
    the Folder Workspace, and the new root is persisted (INV-045).
  - **A root that already holds it is kept.** When the open Folder Tree already holds the Startup
    Document's File, the root stays as it is — the user's wider Folder Workspace is not narrowed to one
    of its subfolders.
  - **Either way it is shown and followed.** The Folder Panel is shown, its tab is the Side Dock's
    Selected tab even when the Outline was in front (INV-046), and it highlights the Startup Document's
    File (INV-083).
  - **Only a document that opened.** A Startup Document that fails to open changes no Folder Workspace,
    and a folder that cannot be read leaves the open one as it was. Only the Startup Document does this:
    opening a file from inside the editor (the file picker, Recent Files, a followed Link) never changes
    the root.
- **Why:** An editor that is the default application for `.md` files is mostly entered by
  double-clicking a file. Showing the previous run's folder then puts the sidebar somewhere unrelated to
  the document on screen, and the user has to go and find the folder they just came from.
- **Enforced by:** `WorkspaceViewModel.OpenStartupDocumentAsync`, which opens the Tab through
  `OpenPathAsync` (INV-009, INV-020) and then asks `FolderWorkspaceViewModel.OpenFolderHoldingAsync`,
  which keeps a root whose Folder Tree holds the file (`FolderWorkspace.FileFor`) and otherwise opens the
  file's folder — selecting the Side Dock's Folder tab *before* the tree is built, since the
  `FolderPanel` can highlight only a row it has laid out; `Program` routes both the launch's and a
  forwarded Startup Document through it.
- **Tested by:** `WorkspaceViewModelStartupDocumentTests.*_INV089`.

### INV-090 — Launching with a Startup Document does not Restore the previous run's Tabs
- **Statement:** When the editor is launched with a Startup Document (INV-020) — the user double-clicked
  an `.md` file while the editor was not running — that document opens on its own: the previous run's
  Tabs, and their pins, are not reopened. Four rules bound it:
  - **The rest of the Workspace State is still Restored.** The Recent Files, the Panel Layout, and the
    Folder Workspace's root come back as in any Restore (INV-037, INV-045, INV-067); INV-089 then keeps
    that root or opens the Startup Document's folder instead.
  - **The Startup Document takes the placeholder's place.** The Workspace holds exactly one Tab — the
    Startup Document, as the Active Session — with no empty Tab beside it (INV-008).
  - **Only at launch.** A Startup Document forwarded to the running editor joins the Tabs already open
    (INV-020); none of them is closed.
  - **A Startup Document that fails to open Restores as usual.** A launch whose Startup Document cannot
    be opened reopens the previous run's Tabs exactly as a launch without one would, so a bad path never
    costs the user their Tabs.
- **Why:** This is what VS Code does. Its default `window.restoreWindows` (`all`) reopens the previous
  session *unless* a file is opened from the command line — which is how the shell opens a
  double-clicked file — and then shows that file without the previously open editors. Reopening the
  last run's Tabs around a file the user just double-clicked, often from an unrelated folder, buries
  the document they asked for among ones they did not.
- **Enforced by:** `WorkspaceViewModel.RestoreForStartupDocumentAsync`, which Restores everything but
  the Tabs, opens the Startup Document through `OpenStartupDocumentAsync` (INV-089), removes the
  placeholder Tab, and falls back to reopening the persisted Tabs when the open fails; `Program` calls
  it instead of `RestoreAsync` when it was launched with a Startup Document that exists.
- **Tested by:** `WorkspaceViewModelStartupDocumentTests.*_INV090`.

### INV-091 — An Ignored Folder is read when the user Expands it
- **Statement:** Opening, Restoring or refreshing a Folder Workspace reads the root's folders one level
  at a time, asks Git which of each level's entries it ignores (INV-084), and **does not descend into an
  Ignored Folder**. The Ignored Folder is still listed — dimmed, in its place and order (INV-042) — as an
  **Unread Folder**: a Folder whose contents the Folder Listing does not hold yet. Five rules bound it:
  - **Expanding reads it.** The first time the user Expands an Unread Folder, its own folders and
    Markdown files are read from disk and appear beneath it; its folders come back as Unread Folders in
    turn, so build output is only ever read as deep as the user goes. Everything read inside an Ignored
    Folder is Ignored (INV-084), so it needs no further question to Git.
  - **An Unread Folder can always be Expanded** — by the mouse, the keyboard, or UI Automation —
    even though no children are known yet: it holds a single *Loading…* placeholder row until it is
    read, because WPF lets a row with no items be Expanded by none of them but the mouse.
  - **Read stays read.** A Folder the user has read is held in the Folder Listing until a different
    root is opened, and a refresh (INV-044) re-reads it, so the live tree still follows the disk inside
    it and the user's place survives the rebuild.
  - **Following reads the way down.** Following the Active Session (INV-083) to a Watched File that lies
    beneath an Unread Folder reads each Unread Folder on the way, then highlights the File, so following
    works however deep in build output the document lives.
  - **No Git, nothing Unread.** With nothing Ignored there is no Unread Folder: the whole tree is read,
    exactly as before (INV-084).
- **Why:** Build output is where the time goes. A real repository's `bin` and `obj` folders held 84,501
  folders against 724 of the user's own; reading them all, then asking Git about every one of the 92,943
  paths, took about ten seconds before the Folder Panel showed anything — only for Git to report that
  92,255 of those paths were ignored. Not descending into what Git ignores reads the same repository's
  real content in about a third of a second, and is what VS Code's Explorer does: it reads a folder when
  the user opens it.
- **Enforced by:** `FolderListing.Unread` and `FolderListing.WithFolderRead` (a pure merge of a read
  folder's contents into the listing), and `FolderWorkspace.From`, which marks `FolderEntry.IsUnread`;
  `FolderWorkspace.UnreadFolderToward`, the pure rule naming the Unread Folder on the way to a path;
  `FileSystemMarkdownFolderReader.ReadListingAsync`, which walks level by level through one
  `GitIgnoreSession` and does not enter an Ignored Folder, and its `ReadFolderAsync`, which reads one
  folder's own entries; `FolderWorkspaceViewModel.ReadFolderCommand`, which reads a folder, remembers it,
  and rebuilds the tree, and its refresh and follow, which re-read and read the way down; and the
  `FolderPanel` Control, which raises `ReadFolderCommand` when an Unread Folder's row is Expanded, and
  `FolderPanelRow`, which gives an Unread Folder its placeholder row.
- **Tested by:** `FolderWorkspaceUnreadTests.*_INV091`; `FileSystemMarkdownFolderReaderTests.*_INV091`;
  `GitIgnoreSessionTests.*_INV091`; `FolderWorkspaceViewModelReadFolderTests.*_INV091`; and
  `FolderPanelReadFolderTests.*_INV091`.

### INV-092 — Go to File finds the Folder Tree's Files by a File Query, and picking one opens it
- **Statement:** Go to File lists the **File Matches** for the **File Query** the user types, and
  picking one activates its File exactly as the Folder Tree does — through the same open path, so a
  File already open activates its existing Tab (INV-009, INV-043). Five rules bound it:
  - **Every File the tree holds, but nothing Ignored.** It searches each File of the open Folder Tree
    that is not Ignored (INV-084); a File inside an Unread Folder has not been read, and so is not
    found either (INV-091).
  - **A File Query matches in order.** A File matches when each part of the query (parts are separated
    by spaces) is a subsequence of its root-relative path, compared without regard to capitals. A blank
    query matches nothing.
  - **Ranked and deterministic.** A match found within the File's own name ranks above one that needs
    the folders above it; then fewer characters skipped ranks higher; then the shorter path; then the
    path A–Z. The same query over the same Folder Tree always lists the same File Matches in the same
    order, and the list holds at most 50 of them.
  - **Picking is activating.** Picking a File Match opens it and clears the File Query; nothing is
    edited, and searching itself never changes any Markdown Document, Editor Session, or file
    (INV-043).
  - **It follows the tree.** A rebuilt Folder Tree (INV-044) re-runs the File Query over the new tree.
- **Why:** In a Folder Workspace of hundreds of documents, finding one by expanding folders is slow
  even when the tree is not. Typing a few letters of a name is how VS Code users find a file, so it is
  what a user arrives expecting.
- **Enforced by:** The pure `FolderWorkspace.FilesMatching` (Domain) and `FileQuery`;
  `GoToFileViewModel`, which re-runs the query on every keystroke and on every rebuild of the tree and
  routes a pick to the Folder Workspace's activation; and the Go to File box in the Folder Panel, bound
  to it, with Ctrl+E to reach it (VS Code's second Quick Open gesture; Ctrl+P is Print here).
- **Tested by:** `FileQueryTests.*_INV092`, `FolderWorkspaceFilesMatchingTests.*_INV092`, and
  `GoToFileViewModelTests.*_INV092`.

### INV-093 — A Spell Check costs by the edit, not by the document
- **Statement:** Spell Check (INV-040) judges each block of the Visual Document once, and an edit
  re-judges only the blocks it changed. Three rules bound it:
  - **An edit re-judges what it touched.** After an edit settles, the Misspellings of the blocks the
    edit changed are found again; every other block keeps the Misspellings it had. Refreshing after Add
    to Dictionary, and a fresh projection, judge every block again, since what counts as a Misspelling
    — or the whole document — has changed.
  - **Judging yields to the user.** Judging a whole document runs in slices of a few milliseconds at
    background priority, so a long document's first Spell Check never holds the UI thread long enough
    to swallow a click, a key, or a scroll; the squiggles appear as their blocks are judged.
  - **The result is the same.** However the work is split, the Misspellings found are exactly those a
    judgement of the whole document would find, in document order (INV-040, INV-074).
- **Why:** Judging a 730 KB document took about 1.5 seconds on the UI thread, and the old Spell Check
  judged the whole document again 400 ms after every pause in typing — so a large document froze for a
  second and a half each time the user stopped to think.
- **Enforced by:** `DocumentMisspellings`, which keeps the Misspellings per top-level block, forgets
  only the blocks an edit changed, and judges one block at a time; `ChangedBlocks`, which names the
  blocks a `TextChangedEventArgs` touched; and `SpellCheckAdorner`, which judges in background slices of
  a few milliseconds. Each run is judged by the pure `SpellCheckScanner`.
- **Tested by:** `DocumentMisspellingsTests.*_INV093` and `ChangedBlocksTests.*_INV094`.

### INV-094 — An edit re-Captures only the blocks it changed, and Captures exactly what a whole Capture would
- **Statement:** Capturing after an edit (INV-018) re-Captures only the top-level blocks the edit
  changed, reusing every other block's Captured text, and the Markdown it produces is **exactly** the
  Markdown a Capture of the whole Visual Document would produce. A block is re-Captured when any change
  the editor reports falls inside it, when it holds the caret, or when it is new; a fresh projection, a
  Fold, and any programmatic rebuild of the Visual Document's blocks forget every remembered block.
  The Status Bar's counts (INV-039) are recomputed once the typing settles rather than on every key.
- **Why:** Capturing the whole of a 730 KB document took over 100 ms on every keystroke, so typing in a
  large document lagged behind the keys.
- **Enforced by:** `IncrementalCapture` (UI.Wysiwyg), which remembers each top-level block's Captured
  text and is told which blocks changed, and assembles the document's Markdown through the same
  `FlowDocumentToMarkdownCapturer`; `MarkdownRichEditor.OnTextChanged`, which marks the changed blocks
  from the reported `TextChange`s and the caret.
- **Tested by:** `IncrementalCaptureTests.*_INV094`.

### INV-095 — A Large Document is Projected in pieces, read-only until it is whole
- **Statement:** A Large Document — source text of at least 64 KB — is opened by Progressive
  Projection: its first blocks are Projected and shown at once, and the rest are Projected a few
  milliseconds at a time at background priority, so the user can scroll, click and read while it loads.
  Five rules bound it:
  - **The whole is the same.** Once the last piece is in, the Visual Document is exactly what Projecting
    the source in one go gives — the same blocks in the same order, Capturing to the same Markdown — so
    Projection stays a pure function of the source (INV-003, INV-005).
  - **Read-only until whole.** While pieces are still arriving the editor accepts no typing and Captures
    nothing; the Markdown Document is the source it was given, so saving mid-load saves the whole
    document, never the part shown.
  - **A newer source wins.** Projecting another source before the last piece — switching Tabs, a reload
    from disk — abandons the rest of the old one; none of it is ever added to the new Visual Document.
  - **View work waits for the whole.** Syntax Highlighting (INV-064), the diagrams (INV-047), the Outline
    (INV-012) and Find (INV-016) are brought up to date once the last piece is in.
  - **The Source Panel is not spell-checked.** WPF's own spell check of the Source Panel's raw Markdown
    runs only while the panel is shown and never for a Large Document: it re-reads the whole text after
    every change and, on a document of hundreds of kilobytes, never finishes — it held a processor core
    for as long as such a document was open, shown or not. The Visual Document's Spell Check is
    unaffected (INV-093).
  A Markdown Document under 64 KB is Projected in one go, exactly as before.
- **Why:** Projecting a 730 KB document took over a second on the UI thread — two on the first open of a
  run, while .NET compiled the code — before the user saw anything, and nothing they clicked or typed
  in that time was handled.
- **Enforced by:** `MarkdownToFlowDocumentProjector.Begin` and the `ProgressiveProjection` it returns,
  which Projects the parsed blocks in order a piece at a time — `Project` itself runs one to the end, so
  the two cannot differ; and `MarkdownRichEditor`, which shows the first piece, adds the rest at
  background priority while read-only and synchronising, abandons a load when a newer source arrives, and
  runs the view work once it is whole; `MarkdownSource.IsLargeDocument`, the threshold; and
  `WorkspaceViewModel.IsSourceSpellCheckEnabled`, which the Source Panel's spell check binds to.
- **Tested by:** `ProgressiveProjectionTests.*_INV095`, `MarkdownRichEditorProgressiveTests.*_INV095`,
  `MarkdownSourceTests.IsLargeDocument_*_INV095` and `WorkspaceViewModelPageViewTests.SourceSpellCheck_*_INV095`.

### INV-096 — Page View lays out only the Sheet Window
- **Statement:** In Page View the canvas scrolls the Document Sheet as one piece, exactly as it looks to
  the user (INV-058, INV-061), but the editing surface covers only the **Sheet Window** — the part of
  the Sheet the canvas shows, cut off where the content ends — and scrolls itself to keep its text where
  the Sheet is. Four rules bound it:
  - **The window is what the canvas shows.** The editing surface's top is the Sheet Window's top and
    its height the window's height, never more than the canvas's Viewport; its own scroll offset is the
    window's top, measured down the Sheet, so every line is drawn exactly where the whole Sheet would
    put it.
  - **Either scroll moves both.** Scrolling the canvas — the wheel, the scroll bar, a Reveal — moves the
    Sheet Window and the editing surface's own scroll with it; the editing surface scrolling itself —
    typing past the window's edge, a Pointer Selection dragged beyond it — scrolls the canvas to match.
  - **The Sheet is drawn behind the window.** The paper, its edge and the Page Breaks are drawn for the
    whole Sheet behind the editing surface, which is transparent, and the whole-Page filler (INV-061) is
    part of that drawing — the Sheet is whole Pages tall because the drawing is, and nothing about the
    filler touches the editing surface or its Visual Document.
  - **Nothing else changes.** Turning Page View on or off, scrolling, and the window moving are
    presentation only: no Markdown Document, Capture, Fold or selection changes because of them
    (INV-058).
- **Why:** With the editing surface grown to the full height of its document, WPF treated the whole
  document as on screen and rebuilt the drawing of every line on every layout pass — in a 730 KB
  document, fifteen seconds of every twenty spent on lines nobody could see.
- **Enforced by:** The pure `SheetWindow`, which works out the window from the canvas's offset and
  Viewport, the Sheet Band, the content height and the Sheet height; `PageView`, which sizes and places
  the editing surface and the Editor Gutter to the window, keeps the editing surface's own scroll and the
  canvas in step both ways, and sizes the `DocumentSheetBackdrop` to the whole Sheet; and
  `DocumentSheetBackdrop`, which draws the paper, its edge and the Page Breaks.
- **Tested by:** `SheetWindowTests.*_INV096` and `PageViewTests.*_INV096`.

### INV-097 — A Find costs by the document once, not by the document per Match
- **Statement:** Finding a query in the Visual Document (INV-016) reads the document's text once and
  resolves every Match in a single pass forward through it, so the work grows with the length of the
  document plus the number of Matches — never with their product. Four rules bound it:
  - **One pass resolves every Match.** Matches are found in document order, so the text run each one
    starts and ends in is found by moving forward from the previous Match's, never by searching again
    from the start of the document.
  - **A query change re-reads nothing.** The Find Snapshot — the document's plain text and where each
    run of it sits — is kept until the Visual Document changes. Typing in the Find Bar searches the
    kept snapshot again; an edit, a Fold or a fresh Projection discards it, and the next Find reads it
    afresh.
  - **A query is compared character by character.** A Match is found ignoring case but comparing each
    character as itself (an ordinal comparison), never by the rules of a culture — which, once the text
    holds anything beyond ASCII, cost hundreds of milliseconds per one-letter query.
  - **A Match is resolved only when it is used.** Matches are kept as offsets into the Find Snapshot;
    one becomes a document range only when it is drawn (the Viewport's Matches, INV-074), revealed
    (the Current Match) or replaced. Replace All resolves them all, in the one forward pass.
  The Matches found are exactly those a search from scratch would find, in the same order (INV-016).
- **Why:** In a 730 KB document a one-letter query has over twelve thousand Matches, and each was
  resolved by scanning the document's twenty-three thousand text runs from the top — over four seconds
  on the UI thread for every key typed in the Find Bar.
- **Enforced by:** `FindSnapshot`, which holds the text and its runs, finds Matches as offsets, and
  resolves them on demand or in one forward pass; `MatchFinder.Within`, which slices the Matches the
  Viewport reaches; `FindHighlightAdorner`, which resolves only that slice; and `MarkdownRichEditor`,
  which keeps its Find Snapshot until the Visual Document changes.
- **Tested by:** `FindSnapshotTests.*_INV097`, `MatchFinderTests.*_INV097` and
  `MarkdownRichEditorFindSnapshotTests.*_INV097`.

### INV-098 — A theme change never re-formats the Visual Document
- **Statement:** Switching between the light and the dark theme repaints the Visual Document but never
  re-formats it, however long it is. Two rules bound it:
  - **Text follows the palette.** The document's text colors — its ordinary text, a Block Quote's muted
    text, a Code Span, a Footnote Reference, Syntax Highlighting — are palette brushes recolored in
    place, which WPF repaints without re-formatting anything.
  - **Rules and shades are Document Ink.** Everything the document draws as a border or a background —
    a Table cell's border, a Banded Row (INV-068), a Block Quote's bar, a thematic break, the Footnote
    Section's divider — is **Document Ink**: a fixed translucent color that reads over each palette's
    paper as that palette's own border or band. A theme change has nothing of it to recolor. (Code
    Shading and the other overlays are drawn outside the document altogether — INV-017, INV-060.)
- **Why:** WPF re-formats a text element whenever the brush on its border or background changes color,
  not only when it is replaced — unlike a foreground brush, which it only repaints. Every Table cell's
  border and every Banded Row held a palette brush, so in a 730 KB document with 1,600 Table rows each
  theme switch re-formatted almost the whole document: two seconds on the UI thread, more on a slower
  machine.
- **Enforced by:** `DocumentInk`, the frozen Document Ink brushes; the Projector's thematic break,
  `QuoteFormatting.ApplyQuote`, `FootnoteProjection.CreateEmptySection`, and `TableEditing.WrapCell` and
  `RefreshRowBanding`, the only places the Visual Document is given a border or a background, all of
  which assign it.
- **Tested by:** `DocumentInkTests.*_INV098` and `MarkdownRichEditorRowBandingTests.*_INV098`.

<!--
Add new invariants above using the next INV-### number. Never reuse a retired number.
Every invariant MUST have at least one corresponding test before it is considered done.
-->
