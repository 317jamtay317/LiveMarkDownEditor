# FindHighlightAdorner

The **FindHighlightAdorner** draws the Find highlights over the
[MarkdownRichEditor](MarkdownRichEditor.md)'s Visual Document: a translucent fill behind every
Match, with the Current Match filled more strongly and outlined. It is the visible half of Find; the
matching itself is the pure [`MatchFinder`](../../src/UI/Find/MatchFinder.cs).

- **Class:** `UI.Controls.FindHighlightAdorner` (derives from `System.Windows.Documents.Adorner`)
- **Attached by:** `MarkdownRichEditor` on `Loaded`, into the editor's `AdornerLayer`.

## Division of labour

Find is split so that only the editor Control touches the document:

1. **The editor computes.** `MarkdownRichEditor` reads the Visual Document's **Find Snapshot**
   ([`FindSnapshot`](../../src/UI/Find/FindSnapshot.cs)) — its text runs concatenated, with a
   separator at block boundaries so a Match never bridges two blocks — and keeps it until the document
   changes, so typing in the Find Bar never re-reads the document. It runs `MatchFinder` over the
   snapshot and holds the Matches as **offsets** into it, tracks which Match is the **Current Match**,
   and exposes `MatchCount` / `MatchSummary` for the Find Bar (INV-097).
2. **The adorner draws.** The editor calls `Update(snapshot, matches, currentIndex)`; `OnRender`
   paints a rounded fill behind each on-screen Match, using a stronger fill and an outline for the
   Current Match. `SetColors` lets the editor pass palette-derived brushes so the highlights follow the
   light/dark theme.

## How it works

- **Only what is on screen is resolved (INV-074, INV-097).** A repaint hit-tests the Viewport's top and
  bottom edges, locates them in the snapshot (`FindSnapshot.OffsetOf`), slices the Matches between them
  (`MatchFinder.Within`), and turns only those into document ranges (`FindSnapshot.RangeOf`). A
  one-letter query with twelve thousand Matches therefore costs a repaint no more than one with three.
- **Repaint (cheap).** Scrolling and resizing only repaint from the Matches already held — they never
  re-run the search. Off-screen and wrapped Matches are skipped rather than painted.
- **View-only (INV-016).** The adorner is presentation-only (`IsHitTestVisible = false`) and only
  ever draws. Neither it nor the Find state on the editor feeds back into Capture, so finding,
  highlighting, and moving the Current Match never change the Markdown Document. Replacing a Match
  does edit (INV-022), but that is the editor's own `Replace` / `Replace All` — the adorner is not
  involved, and simply repaints from the fresh ranges afterwards.
- **Stale snapshots.** When the document is replaced the editor re-finds against the new one; until
  it does, a repaint sees that its snapshot no longer `Describes` the editor's document and draws
  nothing, rather than resolving offsets into the old document.
