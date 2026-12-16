using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

public enum FinancialDocumentStatus
{
    /// <summary>The provider could not process the file; the traveller may retry or upload another.</summary>
    Failed,
    Analysed,
    Deleted,
}
