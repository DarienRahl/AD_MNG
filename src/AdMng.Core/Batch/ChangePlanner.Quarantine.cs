using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;

namespace AdMng.Core.Batch;

// The quarantine note of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 5, 6).
public sealed partial class ChangePlanner
{
    private sealed partial class RequestAnalysis
    {
        private void PrepareQuarantineMark(int index, MarkQuarantineOperation operation)
        {
            AddAttributes(Attr.Description);
            if (!QuarantineNote.IsValidText(operation.Text))
            {
                OperationErrors[index] ??= PlanValidation.Error(QuarantineIssueCodes.QuarantineNoteTextInvalid,
                    $"The note must be one line of at most {QuarantineNote.MaxTextLength} characters without the marker.",
                    Attr.Description);
            }
        }
    }

    private sealed partial class ObjectOperationPlanner
    {
        /// <summary>
        /// Appends the note to the description read now; the text there is never removed or shortened. Nothing is written
        /// when the description holds the marker of that date already. More than one value, or a result longer than the
        /// attribute allows, is an error (the whole object is skipped).
        /// </summary>
        private void ApplyMarkQuarantine(MarkQuarantineOperation operation)
        {
            if (!RequireKind(k => k is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Computer, "Quarantine note"))
            {
                return;
            }

            var values = _draft.CurrentValues(Attr.Description);
            if (values.Count > 1)
            {
                _draft.AttributeIssues.Add(PlanValidation.Error(QuarantineIssueCodes.QuarantineDescriptionMultiValued,
                    "The description has more than one value; it is not changed.", Attr.Description));
                return;
            }

            if (QuarantineNote.HasDate(values, operation.Date))
            {
                _draft.Issues.Add(PlanValidation.Info(QuarantineIssueCodes.QuarantineAlreadyNoted,
                    "The description already holds the quarantine marker of this date.", Attr.Description));
                return;
            }

            var origin = operation.RecordOrigin
                ? QuarantineNote.OriginOf(_current.DistinguishedName, _context.Session.Info.DefaultNamingContext)
                : null;
            var text = QuarantineNote.Compose(values.Count > 0 ? values[0] : null, operation.Text, operation.Date, origin);
            var maximum = (_context.HasSchema ? _context.Schema.FindAttribute(Attr.Description)?.RangeUpper : null)
                ?? QuarantineNote.MaxDescriptionLength;
            if (text.Length > maximum)
            {
                _draft.AttributeIssues.Add(PlanValidation.Error(QuarantineIssueCodes.QuarantineNoteTooLong,
                    $"The description with the note would be {text.Length} characters long; the maximum is {maximum}.",
                    Attr.Description) with { Arguments = [$"{text.Length}", $"{maximum}"] });
                return;
            }

            Edit(Attr.Description).Replace([text]);
        }
    }
}
