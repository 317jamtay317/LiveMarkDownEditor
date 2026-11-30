# PageView

**Page View**: the presentation mode that lays the [MarkdownRichEditor](MarkdownRichEditor.md)'s Visual
Document out on a **Document Sheet** of whole US Letter **Pages** floating on a scrolling canvas — the
way a word processor shows a page — so every element, **tables included**, is confined to one page width
instead of stretching to the pane, and the Sheet gains its next Page as soon as the content needs it.
The Page is turned and inset by the one editor-wide **Page Setup**: its **Page Orientation** (8.5 × 11
portrait, 11 × 8.5 landscape) and its **Print Margins** — the same setup the Print Preview and the
printout obey (INV-061). Page View is **on by default**; turned off, the editor fills the pane as a
plain editing surface. It is presentation-only: turning it on or off never changes the Markdown
Document or the result of a Capture (INV-058).

- **Class:** `UI.Controls.PageView` (a `static` attached behaviour)
- **Rule:** `UI.Controls.DocumentSheet` — the US Letter page's `Width` (816) and `PageHeight` (1056) at
  96 dpi, and the whole-Page arithmetic (`PageCount`, `HeightFor`, `TrailingSpaceFor`), each
  parameterized by the page height the Page Setup's orientation yields
- **Setup:** `UI.Core.PageSetup` — the orientation and margins the Sheet is laid out under (INV-061)
- **Sheet:** [DocumentSheetBackdrop](DocumentSheetBackdrop.md) — the paper and the Page Break rules,
  drawn behind the editor
- **Canvas color:** `EditorCanvasBrush` (in `Palette.Light.xaml` / `Palette.Dark.xaml`)

Authored as an attached behaviour — the sanctioned home for view-interaction logic outside a ViewModel
— so the page-view concern lives here rather than swelling `MarkdownRichEditor`. The editor gets only a
tiny, page-agnostic seam: a `RevealRectOverride` the behaviour sets so find-match and heading jumps
scroll the canvas instead of the editor's own (now-disabled) scroll.

## How it works

A `RichTextBox` does not virtualise — it lays its whole `FlowDocument` out at once — and a projected
GFM table is a WPF `Table` with no fixed width, so on an unbounded surface a table spans the entire
pane while prose wraps, and every widen (above all **maximising**) reflows the whole document. Page
View fixes this at the root: it lays the document out on a Sheet of one fixed width, so content width
no longer tracks the pane.

The behaviour is attached to the surface `Grid` that holds the [Editor Gutter](EditorGutter.md) and the
editor, inside an outer `ScrollViewer` (the canvas). On enter it:

- **covers only the Sheet Window** (INV-096). The canvas scrolls the whole Sheet as one piece, as it
  looks to the user, but the editor is only as tall as the part of the Sheet the canvas shows — cut off
  where the content ends — and is placed there (its `Margin.Top` and `Height`, and the Editor Gutter's
  alongside). It scrolls itself, with its scroll bar hidden (`VerticalScrollBarVisibility = Hidden`),
  to the window's top, so every line is drawn exactly where the whole Sheet would put it while WPF lays
  out only the lines on screen. Laid out at the full height of its document instead, the editor made
  WPF rebuild the drawing of every line on every layout pass — fifteen seconds of every twenty in a
  730 KB document. The pure `SheetWindow` works the window out; the canvas's `ScrollChanged` moves it,
  and the editor scrolling itself (typing past the window's edge, a selection dragged beyond it) scrolls
  the canvas to match. The offset Page View last asked the editor for is remembered, so a resize that
  reports the editor's offset before a pending scroll lands never pushes the canvas back;
- **fixes the editor to the Sheet** — `Width` at the Page Setup's oriented page width, its Print
  Margins as the editor's `ContentInset` — and its Grid column to `Auto`, so `[gutter | Sheet]` hugs its
  content. Changing the `Setup` while in Page View re-lays the Sheet out (INV-061). The Margins ride on
  the `ContentInset` (which reaches the Visual Document's own page padding) rather than on the editor's
  `Padding`, because WPF does not account for a `RichTextBox`'s padding when a drag extends a selection
  on a surface whose own scrolling is off, so an inch of Page Margin once dragged the selection an inch
  down the page (INV-079). The editor's own `Padding` is zeroed while Page View is on, so the Margins are
  exactly what the Page Setup asked for;
- **sizes the Sheet in whole Pages**: the [DocumentSheetBackdrop](DocumentSheetBackdrop.md) is made
  `DocumentSheet.HeightFor` the editor's content height — at the Page Setup's oriented page height — so
  a short document still shows a full Page and the Sheet gains its next Page the moment the content
  outgrows the last. That height is the canvas's extent, so the scroll bar covers the whole Sheet. It is
  recomputed when the editor's extent changes. The filler is only drawn: it never touches the editor or
  its Visual Document, whose page padding would re-lay out every line each time it changed;
- **hands the paper to the [DocumentSheetBackdrop](DocumentSheetBackdrop.md)** by making the editor's
  `Background` transparent, so the Sheet's fill and its Page Break rules are drawn *behind* the Visual
  Document and a break passes under the text instead of striking through it;
- **centres the pair on the canvas** natively — while the pair fits, the canvas arranges the surface at
  the viewport width and `HorizontalAlignment=Center` centres it with equal gray margins on both sides,
  free of any layout-timing recomputation. The canvas's horizontal scroll bar is `Auto`, so when the
  Editor Pane is narrower than the pair (a pinned Side Dock on a modest window) the surface starts at
  the canvas's left edge and the canvas scrolls sideways to the rest, instead of centring the Editor
  Gutter off-screen (INV-058);
- **paints the canvas** with `EditorCanvasBrush` (darker than the Sheet, so the page edge reads);
- **follows the caret** by scrolling the canvas to keep it a margin away from the Viewport's edges as
  the user types or navigates;
- **re-points [Scroll Sync](../Invariants.md#inv-015)** so the Source Panel syncs to the canvas, which is
  what the user scrolls.

On exit it restores every one of these to the plain full-pane surface, and the editor scrolls itself
again exactly as before, keeping the place it was scrolled to.

## Attached properties

Set these on the surface `Grid`:

| Property | Type | Description |
| --- | --- | --- |
| `IsEnabled` | `bool` | Whether the surface is in Page View. Bind to `WorkspaceViewModel.IsPageViewEnabled` (on by default). |
| `Editor` | `MarkdownRichEditor` | The editing surface laid out as a Document Sheet. |
| `Canvas` | `ScrollViewer` | The outer scroller the Sheet floats on and that follows the caret. |
| `Source` | `TextBoxBase` | The Source Panel to keep Scroll-Synced with the page. |
| `Setup` | `PageSetup` | The Page Setup the Sheet is laid out under — orientation and Print Margins. Bind to `WorkspaceViewModel.PageSetup`; left unset, the default (Portrait, Normal margins) applies (INV-061). |

## Usage

```xml
<ScrollViewer x:Name="EditorScroller" Focusable="False"
              VerticalScrollBarVisibility="Disabled" HorizontalScrollBarVisibility="Disabled">
    <Grid controls:PageView.IsEnabled="{Binding IsPageViewEnabled}"
          controls:PageView.Editor="{Binding ElementName=Editor}"
          controls:PageView.Canvas="{Binding ElementName=EditorScroller}"
          controls:PageView.Source="{Binding ElementName=SourcePanel}"
          controls:PageView.Setup="{Binding PageSetup}">
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="Auto" />
            <ColumnDefinition Width="*" />
        </Grid.ColumnDefinitions>
        <controls:EditorGutter Grid.Column="0" Editor="{Binding ElementName=Editor}" />
        <!-- Before the editor, so the Sheet is drawn behind it. -->
        <controls:DocumentSheetBackdrop Grid.Column="1"
                                        HorizontalAlignment="Left" VerticalAlignment="Top"
                                        Width="{Binding ActualWidth, ElementName=Editor}"
                                        Height="{Binding ActualHeight, ElementName=Editor}"
                                        Visibility="{Binding IsPageViewEnabled, Converter={StaticResource BooleanToVisibilityConverter}}" />
        <controls:MarkdownRichEditor x:Name="Editor" Grid.Column="1"
                                     Markdown="{Binding ActiveSession.Markdown, UpdateSourceTrigger=PropertyChanged}" />
    </Grid>
</ScrollViewer>
```
