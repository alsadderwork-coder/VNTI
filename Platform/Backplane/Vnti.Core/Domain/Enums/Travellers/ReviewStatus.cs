using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

public enum ReviewStatus
{
    Open,
    PendingConfirmation,
    ClearedDistinct,
    ConfirmedDuplicate,
}
