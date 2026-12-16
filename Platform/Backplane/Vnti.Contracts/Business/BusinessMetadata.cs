namespace Vnti.Contracts.Business;

/// <summary>Metadata and trailer names of the Business contract (Vnti.Contracts/Protos/business.proto).</summary>
public static class BusinessMetadata
{
    public const string Deployment = "vnti-deployment";
    public const string Key = "vnti-business-key";
    public const string ProviderHealth = "vnti-provider-health";
    public const string Failure = "vnti-failure";
    public const string FailureDetail = "vnti-failure-detail";
    public const string ProblemKind = "vnti-problem-kind";
    public const string ProblemCode = "vnti-problem-code";

    /// <summary>Values of <see cref="Failure"/>.</summary>
    public static class Failures
    {
        public const string ProviderUnavailable = "provider-unavailable";
        public const string Problem = "problem";
        public const string Http = "http";
        public const string Timeout = "timeout";
        public const string BadResponse = "bad-response";
        public const string Error = "error";
    }
}
