using SwimLog.Web.Domain;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// The workout form's Text mode: the text being typed, what it parses to, and whether it can be
/// applied back to the workout. Switching to Builder applies the text; unparsable text blocks it.
/// </summary>
public sealed class TextEditState
{
    private string _textAtOpen = "";

    /// <summary>How many parse errors to list before "…and N more".</summary>
    public const int MaxErrorsShown = 6;

    public bool Active { get; private set; }

    /// <summary>The text in the box; bound to the textarea.</summary>
    public string Text { get; set; } = "";

    public SetShorthand.Result? Parsed { get; private set; }

    /// <summary>Domain rules the parsed text breaks (one main set, segment sums…): hints only, saving enforces them.</summary>
    public IReadOnlyList<string> RuleWarnings { get; private set; } = [];

    /// <summary>True after a failed attempt to leave Text mode, until the errors are fixed or the text discarded.</summary>
    public bool Blocked { get; private set; }

    /// <summary>True when the text has been edited since it was opened or last applied.</summary>
    public bool HasUnappliedChanges => Active && Text != _textAtOpen;

    public int ParsedTotal => Parsed?.Sections.Sum(s => s.TotalDistance) ?? 0;

    public int Rows => Math.Clamp(Text.Count(c => c == '\n') + 3, 10, 30);

    /// <summary>Starts Text mode from the workout's current sections.</summary>
    public void Open(IEnumerable<WorkoutSection> sections)
    {
        if (Active) return;
        Text = _textAtOpen = SetShorthand.Format(sections);
        Active = true;
        Reparse();
    }

    /// <summary>Starts Text mode with text typed earlier (a restored draft); it counts as edited.</summary>
    public void Restore(IEnumerable<WorkoutSection> sections, string text)
    {
        _textAtOpen = SetShorthand.Format(sections);
        Text = text;
        Active = true;
        Reparse();
    }

    public void Reparse()
    {
        Parsed = SetShorthand.Parse(Text);
        Blocked = Blocked && !Parsed.Succeeded;
        RuleWarnings = Parsed.Succeeded
            ? WorkoutRules.Validate(new Workout { Sections = Parsed.Sections })
            : [];
    }

    /// <summary>Replaces the workout's sections with the parsed text. False (and Blocked) if the text has errors.</summary>
    public bool TryApply(Workout workout)
    {
        if (Text == _textAtOpen) return true;   // untouched: keep the original objects
        Reparse();
        if (Parsed is not { Succeeded: true } ok)
        {
            Blocked = true;
            return false;
        }
        workout.Sections = ok.Sections;
        _textAtOpen = Text;
        return true;
    }

    /// <summary>Applies the text and returns to the builder; stays in Text mode if the text has errors.</summary>
    public void Close(Workout workout)
    {
        if (Active && TryApply(workout)) Active = false;
    }

    /// <summary>Leaves Text mode and throws the typed text away.</summary>
    public void Discard()
    {
        Active = false;
        Blocked = false;
    }

    /// <summary>The text now matches what was saved.</summary>
    public void MarkSaved() => _textAtOpen = Text;
}
