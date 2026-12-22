using Vnti.Core.Domain.Constants;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Applications;
using Vnti.Core.Services;

namespace Vnti.UnitTests.Applications;

/// <summary>Ahmad 22 December 2026: the employment status decides which employer details are kept.</summary>
public sealed class EmploymentStatusTests
{
    [Fact]
    public void An_older_record_without_a_status_is_an_employee_and_needs_a_role()
    {
        var kept = SvcSubmissions.NormaliseEmployer(new EmployerV1(" Acme Ltd ", "2", "jam", null));
        Assert.Equal(new EmployerV1("Acme Ltd", "2", "JAM", null, EmploymentStatuses.Employed), kept);
        Assert.Throws<ServiceProblemException>(() => SvcSubmissions.NormaliseEmployer(new EmployerV1("Acme Ltd", "", "JAM", null)));
    }

    [Fact]
    public void A_business_owner_or_investor_names_the_company_without_a_role()
    {
        var kept = SvcSubmissions.NormaliseEmployer(new EmployerV1("Harbour Holdings", "", "JOR", null, EmploymentStatuses.Investor));
        Assert.Equal("Harbour Holdings", kept.Organisation);
        Assert.Equal(EmploymentStatuses.Investor, kept.Status);
        Assert.Throws<ServiceProblemException>(() => SvcSubmissions.NormaliseEmployer(new EmployerV1("", "", "JOR", null, EmploymentStatuses.Investor)));
    }

    [Theory]
    [InlineData(EmploymentStatuses.Unemployed)]
    [InlineData(EmploymentStatuses.Retired)]
    [InlineData(EmploymentStatuses.Student)]
    public void Someone_without_a_company_keeps_only_the_status(string status)
    {
        var kept = SvcSubmissions.NormaliseEmployer(new EmployerV1("ignored", "1", "JAM", "123", status));
        Assert.Equal(new EmployerV1(string.Empty, string.Empty, string.Empty, null, status), kept);
    }

    [Fact]
    public void An_unknown_status_is_refused() =>
        Assert.Throws<ServiceProblemException>(() => SvcSubmissions.NormaliseEmployer(new EmployerV1("Acme", "2", "JAM", null, "freelancer")));
}
