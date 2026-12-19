using System.Text.Json;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;

namespace Vnti.Infra.Services.Applications;

/// <summary>O37: how an information request reads back: the question with the documents and the form it asks for.</summary>
public static class InformationRequests
{
    public static IReadOnlyList<RequestedDocument>? Documents(InformationRequest request) =>
        string.IsNullOrEmpty(request.DocumentsJson) ? null : JsonSerializer.Deserialize<List<RequestedDocument>>(request.DocumentsJson, ProductDefinition.JsonOptions);

    public static InformationForm? Form(InformationRequest request) =>
        string.IsNullOrEmpty(request.FormJson) ? null : JsonSerializer.Deserialize<InformationForm>(request.FormJson, ProductDefinition.JsonOptions);

    public static IReadOnlyDictionary<string, string>? Answers(InformationRequest request) =>
        string.IsNullOrEmpty(request.AnswersJson) ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(request.AnswersJson, ProductDefinition.JsonOptions);

    public static InformationRequestView View(InformationRequest request) =>
        new(request.Id, request.Question, request.RespondBy, Documents(request), Form(request));
}
