namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// What the card walk needs besides <see cref="Dialogs.DialogServices"/> (design note docs/dev/phase3-card-assignment.md
/// D2): the tones (<see cref="IScanFeedback"/>) now, the factory of PC/SC and COM sources later (D17). Application-wide and
/// stateless, so the App registers it as a singleton; the connection window's <c>DialogViewModelFactory</c> takes it as an
/// optional argument and hands it to the batch editor in Cards mode. Anything that belongs to one window (a keyboard
/// source, a PC/SC context) is created by that window and disposed with it - never kept here.
/// </summary>
public sealed class CardServices
{
    public CardServices(IScanFeedback feedback)
    {
        Feedback = feedback ?? throw new ArgumentNullException(nameof(feedback));
    }

    /// <summary>The tones of the walk.</summary>
    public IScanFeedback Feedback { get; }
}
