using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

public enum CardPrintStatus
{
    Requested,
    Submitted,
    Printed,
    Dispatched,
    Delivered,
    Failed,
}
