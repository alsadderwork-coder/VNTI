using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Travellers;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-051: one application per traveller, when it is closed, when a country can be added, and contact details.</summary>
public sealed class OneApplicationRulesTests
{
    private static SubmissionPart Gate(DraftStatus status) => new(DraftRole.HomeApproval, status, Gate: true);

    private static SubmissionPart Destination(DraftStatus status) => new(DraftRole.Destination, status, Gate: false);

    [Fact]
    public void An_application_is_closed_only_when_the_first_approval_refused_or_every_country_ended_without_authorisation()
    {
        Assert.True(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.FirstApprovalRefused, [Gate(DraftStatus.Refused), Destination(DraftStatus.NotForwarded)]));
        Assert.True(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.Withdrawn, [Destination(DraftStatus.Withdrawn)]));
        Assert.True(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.Completed, [Gate(DraftStatus.Granted), Destination(DraftStatus.Refused), Destination(DraftStatus.NotAccepted)]));

        // One approval keeps the application open; so do lines still in progress and expired grants (renewed, not replaced).
        Assert.False(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.Completed, [Gate(DraftStatus.Granted), Destination(DraftStatus.Granted), Destination(DraftStatus.Refused)]));
        Assert.False(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.AwaitingDestinations, [Gate(DraftStatus.Granted), Destination(DraftStatus.InAssessment)]));
        Assert.False(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.Completed, [Destination(DraftStatus.Expired)]));
        // OP item 20: a suspended line is not closed and counts as completed, like a granted one.
        Assert.False(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.Completed, [Destination(DraftStatus.Suspended)]));
        Assert.Equal(SubmissionExternalStatus.Completed, SubmissionStatusRules.Compute([Destination(DraftStatus.Suspended)]).External);
        Assert.False(SubmissionStatusRules.IsClosed(SubmissionInternalStatus.AwaitingFirstApproval, [Gate(DraftStatus.InAssessment), Destination(DraftStatus.WaitingForApproval)]));
    }

    [Theory]
    [InlineData(DraftStatus.Granted, true)]
    [InlineData(DraftStatus.Suspended, true)]
    [InlineData(DraftStatus.InAssessment, true)]
    [InlineData(DraftStatus.WaitingForApproval, true)]
    [InlineData(DraftStatus.PaymentRequired, true)]
    [InlineData(DraftStatus.Refused, false)]
    [InlineData(DraftStatus.NotAccepted, false)]
    [InlineData(DraftStatus.NotForwarded, false)]
    [InlineData(DraftStatus.Withdrawn, false)]
    [InlineData(DraftStatus.Revoked, false)]
    [InlineData(DraftStatus.Expired, false)]
    public void A_country_can_be_added_again_only_when_its_line_has_ended(DraftStatus status, bool blocks) =>
        Assert.Equal(blocks, SubmissionStatusRules.BlocksAmendment(status));

    [Fact]
    public void Contact_details_are_trimmed_and_checked()
    {
        var contact = SvcProfile.ValidContact(new ContactDetailsV1("  12 Hope Road ", " ", "Kingston", null, "JMAKN05", "jam", "+1 876 555 0100"));
        Assert.Equal("12 Hope Road", contact.AddressLine1);
        Assert.Null(contact.AddressLine2);
        Assert.Equal("JAM", contact.Country);

        Assert.Throws<ServiceProblemException>(() => SvcProfile.ValidContact(contact with { Phone = "876 555 0100" }));
        Assert.Throws<ServiceProblemException>(() => SvcProfile.ValidContact(contact with { Country = "JM" }));
        Assert.Throws<ServiceProblemException>(() => SvcProfile.ValidContact(contact with { City = " " }));
        Assert.Throws<ServiceProblemException>(() => SvcProfile.ValidContact(contact with { AddressLine1 = "line\nbreak" }));
    }
}
