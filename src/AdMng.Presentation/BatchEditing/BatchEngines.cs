using AdMng.Core.Batch;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Csv;
using AdMng.Core.Security;
using AdMng.Core.Templates;

namespace AdMng.Presentation.BatchEditing;

/// <summary>
/// The Core engines used by the batch editor, CSV import and password reset (parameter object, singleton).
/// The default AdMng.Core implementations are registered by <see cref="ServiceCollectionExtensions.AddAdMngPresentation"/>
/// unless the host registered its own. Without <paramref name="bulkCreate"/> (hosts and tests from before the bulk creation
/// wizard) the default <see cref="BulkCreatePlanner"/> with a new generator and the system clock is used; without
/// <paramref name="valueAssignment"/> the default <see cref="ValueAssignmentPlanner"/> on the system clock and without
/// <paramref name="sheet"/> the default <see cref="SheetPlanner"/> on it.
/// </summary>
public sealed class BatchEngines(
    IChangePlanner planner,
    ICsvImportPlanner csvPlanner,
    IRollbackPlanner rollback,
    IPowerShellExporter powerShell,
    ICsvCodec csv,
    ITemplateEngine templates,
    BatchReportExporter reports,
    IBulkCreatePlanner? bulkCreate = null,
    IValueAssignmentPlanner? valueAssignment = null,
    ISheetPlanner? sheet = null)
{
    public IChangePlanner Planner { get; } = planner ?? throw new ArgumentNullException(nameof(planner));

    public ICsvImportPlanner CsvPlanner { get; } = csvPlanner ?? throw new ArgumentNullException(nameof(csvPlanner));

    public IRollbackPlanner Rollback { get; } = rollback ?? throw new ArgumentNullException(nameof(rollback));

    public IPowerShellExporter PowerShell { get; } = powerShell ?? throw new ArgumentNullException(nameof(powerShell));

    public ICsvCodec Csv { get; } = csv ?? throw new ArgumentNullException(nameof(csv));

    public ITemplateEngine Templates { get; } = templates ?? throw new ArgumentNullException(nameof(templates));

    public BatchReportExporter Reports { get; } = reports ?? throw new ArgumentNullException(nameof(reports));

    /// <summary>The planner of the bulk creation wizard (docs/dev/phase3-bulk-create.md 2.5).</summary>
    public IBulkCreatePlanner BulkCreate { get; } = bulkCreate ?? new BulkCreatePlanner(new PasswordGenerator(), TimeProvider.System);

    /// <summary>The "one value per object" planner of the card walk (docs/dev/phase3-card-assignment.md D13).</summary>
    public IValueAssignmentPlanner ValueAssignment { get; } = valueAssignment ?? new ValueAssignmentPlanner(TimeProvider.System);

    /// <summary>The changed cells of the spreadsheet editor (docs/dev/p3-sheet-editor.md 7).</summary>
    public ISheetPlanner Sheet { get; } = sheet ?? new SheetPlanner(TimeProvider.System);
}
