using System.Text.Json;

namespace Vnti.Api.Workflow.Models;

public sealed record WorkflowEventInput(string Event);

public sealed record WorkflowValidateInput(JsonElement Definition);

public sealed record BlockSubmitInput(string ChangeNote);

public sealed record BlockReturnInput(string Reason);

/// <summary>OP item 26: a reason for removing a portal connection.</summary>
public sealed record WorkflowConnectionRemovalInput(string Reason);

/// <summary>OP item 26: a second administrator applies or rejects a connection change.</summary>
public sealed record WorkflowConnectionDecisionInput(bool Approve, string? Note);

/// <summary>OP item 28: the change note of a submission, or the reason a catalogue activity is returned.</summary>
public sealed record ActivityNoteInput(string Note);
