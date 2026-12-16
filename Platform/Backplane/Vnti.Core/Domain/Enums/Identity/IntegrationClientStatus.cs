namespace Vnti.Core.Domain.Enums;

public enum IntegrationClientStatus
{
    /// <summary>Created by one administrator; cannot obtain a token until a second one approves it.</summary>
    Pending,
    Active,
    Suspended,
}
