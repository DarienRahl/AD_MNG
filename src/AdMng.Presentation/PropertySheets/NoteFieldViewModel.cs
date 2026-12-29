using AdMng.Core.Batch;
using AdMng.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.PropertySheets;

/// <summary>
/// A warning line of a page that concerns the fields around it and writes nothing: shown when the object read calls for
/// it (the email address policy note of the E-mail Addresses tab, docs/dev/p3-exchange-attributes.md 3).
/// </summary>
public sealed partial class NoteFieldViewModel : PropertyFieldViewModel
{
    private readonly Func<DirectoryObject, bool> _visible;
    private readonly IReadOnlyList<string> _read;

    /// <param name="context">The sheet.</param>
    /// <param name="attribute">The attribute the note is about.</param>
    /// <param name="label">The name of the line (for screen readers).</param>
    /// <param name="text">The localized sentence.</param>
    /// <param name="read">The attributes <paramref name="visible"/> needs.</param>
    /// <param name="visible">Whether the object read calls for the line.</param>
    internal NoteFieldViewModel(
        FieldContext context,
        string attribute,
        string label,
        string text,
        IReadOnlyList<string> read,
        Func<DirectoryObject, bool> visible)
        : base(context, attribute, label)
    {
        Text = text ?? throw new ArgumentNullException(nameof(text));
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _visible = visible ?? throw new ArgumentNullException(nameof(visible));
        IsInformational = true;
    }

    /// <summary>The localized sentence.</summary>
    public string Text { get; }

    /// <summary>The object read calls for the line.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; private set; }

    internal override IReadOnlyList<string> WrittenAttributes => [];

    internal override IReadOnlyList<string> ReadAttributes => _read;

    /// <summary>The state only: no directory value.</summary>
    public override string ToString() => $"Note (visible={IsVisible})";

    protected override void LoadCore(DirectoryObject obj) => IsVisible = _visible(obj);

    protected override void RevertCore()
    {
    }

    protected override bool ComputeIsDirty() => false;

    protected override IEnumerable<BatchOperation> CreateOperations() => [];
}
