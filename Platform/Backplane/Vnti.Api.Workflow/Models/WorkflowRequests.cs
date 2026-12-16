using System.Text.Json;

namespace Vnti.Api.Workflow.Models;

public sealed record WorkflowEventInput(string Event);

public sealed record WorkflowValidateInput(JsonElement Definition);

public sealed record BlockSubmitInput(string ChangeNote);

public sealed record BlockReturnInput(string Reason);
