using System.ComponentModel;
using Domain;

namespace UI.ViewModels;

/// <summary>
/// Whether the Source Panel's raw Markdown is spell-checked by WPF's own checker (INV-095). It is only
/// while the Source Panel is shown and the Active Session is not a Large Document: WPF's checker re-reads
/// the whole text after every change at idle priority, and on a document of hundreds of kilobytes it never
/// finishes — it held a processor core for as long as such a document was open, shown or not.
/// </summary>
public sealed partial class WorkspaceViewModel
{
    private EditorSessionViewModel? _spellCheckedSession;
    private bool _isActiveSessionLarge;

    /// <summary>
    /// Whether the Source Panel spell-checks its text: only while it is shown, and never for a Large
    /// Document (INV-095). Presentation-only — it never changes any Markdown Document.
    /// </summary>
    public bool IsSourceSpellCheckEnabled => IsSourcePanelVisible && ActiveSession is not null && !_isActiveSessionLarge;

    // Follows the Active Session, so an edit that takes it across the Large Document threshold is heard.
    private void FollowSourceSpellCheck()
    {
        if (!ReferenceEquals(_spellCheckedSession, ActiveSession))
        {
            if (_spellCheckedSession is not null)
            {
                _spellCheckedSession.PropertyChanged -= OnSpellCheckedSessionChanged;
            }

            _spellCheckedSession = ActiveSession;
            if (_spellCheckedSession is not null)
            {
                _spellCheckedSession.PropertyChanged += OnSpellCheckedSessionChanged;
            }
        }

        _isActiveSessionLarge = ActiveSession is { } session && new MarkdownSource(session.Markdown).IsLargeDocument;
        Raise(nameof(IsSourceSpellCheckEnabled));
    }

    private void OnSpellCheckedSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorSessionViewModel.Markdown) || sender is not EditorSessionViewModel session)
        {
            return;
        }

        var isLarge = new MarkdownSource(session.Markdown).IsLargeDocument;
        if (isLarge != _isActiveSessionLarge)
        {
            _isActiveSessionLarge = isLarge;
            Raise(nameof(IsSourceSpellCheckEnabled));
        }
    }
}
