using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Payments;

namespace Vnti.UnitTests.Payments;

public sealed class PaymentLifecycleTests
{
    [Theory]
    [InlineData(PaymentStatus.Pending, PaymentEvents.CheckoutCompleted, PaymentStatus.Paid)]
    [InlineData(PaymentStatus.Failed, PaymentEvents.CheckoutCompleted, PaymentStatus.Paid)]
    [InlineData(PaymentStatus.Cancelled, PaymentEvents.CheckoutCompleted, PaymentStatus.Paid)]
    [InlineData(PaymentStatus.Pending, PaymentEvents.CheckoutFailed, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Pending, PaymentEvents.CheckoutCancelled, PaymentStatus.Cancelled)]
    public void Checkout_events_move_an_unsettled_order(PaymentStatus from, string type, PaymentStatus to) =>
        Assert.Equal(to, PaymentLifecycle.AfterCheckout(from, type));

    [Theory]
    [InlineData(PaymentStatus.Paid, PaymentEvents.CheckoutFailed)]
    [InlineData(PaymentStatus.Disputed, PaymentEvents.CheckoutCompleted)]
    [InlineData(PaymentStatus.ChargedBack, PaymentEvents.CheckoutCancelled)]
    public void Settled_orders_ignore_checkout_events(PaymentStatus from, string type) =>
        Assert.Null(PaymentLifecycle.AfterCheckout(from, type));

    [Fact]
    public void Disputes_open_on_paid_orders_and_end_won_or_lost()
    {
        Assert.Equal(PaymentStatus.Disputed, PaymentLifecycle.AfterDispute(PaymentStatus.Paid, PaymentEvents.DisputeOpened));
        Assert.Equal(PaymentStatus.Paid, PaymentLifecycle.AfterDispute(PaymentStatus.Disputed, PaymentEvents.DisputeWon));
        Assert.Equal(PaymentStatus.ChargedBack, PaymentLifecycle.AfterDispute(PaymentStatus.Disputed, PaymentEvents.DisputeLost));
        Assert.Null(PaymentLifecycle.AfterDispute(PaymentStatus.Pending, PaymentEvents.DisputeOpened));
        Assert.Null(PaymentLifecycle.AfterDispute(PaymentStatus.Paid, PaymentEvents.DisputeLost));
    }
}
