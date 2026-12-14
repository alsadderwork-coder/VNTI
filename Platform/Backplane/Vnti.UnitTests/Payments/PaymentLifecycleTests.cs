using Vnti.Core.Domain.Payments;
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
    [InlineData(PaymentStatus.Refunded, PaymentEvents.CheckoutCompleted)]
    [InlineData(PaymentStatus.ChargedBack, PaymentEvents.CheckoutCancelled)]
    public void Settled_orders_ignore_checkout_events(PaymentStatus from, string type) =>
        Assert.Null(PaymentLifecycle.AfterCheckout(from, type));

    [Fact]
    public void Refunds_stay_within_the_amount_paid()
    {
        Assert.Equal(40m, PaymentLifecycle.Refundable(100m, 60m));
        Assert.Equal(0m, PaymentLifecycle.Refundable(100m, 120m));
        Assert.Equal(PaymentStatus.PartiallyRefunded, PaymentLifecycle.AfterRefund(100m, 10m));
        Assert.Equal(PaymentStatus.Refunded, PaymentLifecycle.AfterRefund(100m, 100m));
        Assert.False(PaymentLifecycle.CanRefund(PaymentStatus.Disputed));
        Assert.False(PaymentLifecycle.CanRefund(PaymentStatus.Pending));
    }

    [Fact]
    public void Disputes_open_on_settled_payments_and_end_won_or_lost()
    {
        Assert.Equal(PaymentStatus.Disputed, PaymentLifecycle.AfterDispute(PaymentStatus.PartiallyRefunded, PaymentEvents.DisputeOpened, 100m, 10m));
        Assert.Equal(PaymentStatus.PartiallyRefunded, PaymentLifecycle.AfterDispute(PaymentStatus.Disputed, PaymentEvents.DisputeWon, 100m, 10m));
        Assert.Equal(PaymentStatus.Paid, PaymentLifecycle.AfterDispute(PaymentStatus.Disputed, PaymentEvents.DisputeWon, 100m, 0m));
        Assert.Equal(PaymentStatus.ChargedBack, PaymentLifecycle.AfterDispute(PaymentStatus.Disputed, PaymentEvents.DisputeLost, 100m, 0m));
        Assert.Null(PaymentLifecycle.AfterDispute(PaymentStatus.Pending, PaymentEvents.DisputeOpened, 100m, 0m));
        Assert.Null(PaymentLifecycle.AfterDispute(PaymentStatus.Paid, PaymentEvents.DisputeLost, 100m, 0m));
    }
}
