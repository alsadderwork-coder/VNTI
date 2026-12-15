namespace Vnti.Core.Services.Messaging;

/// <summary>
/// The thin member directory (ADR-031): which deployments currently take part, as listed in the signed trust
/// bundle. It holds no traveller data. Used to address broadcasts such as catalogue publications.
/// </summary>
public interface IMemberDirectory
{
    /// <summary>Every country's traveller home service with a current entry (home:CC).</summary>
    IReadOnlyList<string> HomeServices();

    /// <summary>Every National Node with a current entry (node:CC).</summary>
    IReadOnlyList<string> Nodes();
}
