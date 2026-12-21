using System.Text;
using Noru.Infrastructure.Logging;
using Noru.Infrastructure.Security;
using Serilog.Events;
using Serilog.Parsing;
using Shouldly;

namespace Noru.UnitTests;

public class DpapiSecretProtectorTests
{
    [Fact]
    public void Protect_then_unprotect_roundtrips_and_hides_plaintext()
    {
        var protector = new DpapiSecretProtector();
        const string secret = "sgdb-api-key-1234567890";

        var blob = protector.Protect(secret);

        Encoding.UTF8.GetString(blob).ShouldNotContain(secret);
        protector.Unprotect(blob).ShouldBe(secret);
    }
}

public class SensitiveDataEnricherTests
{
    [Theory]
    [InlineData("ApiKey", true)]
    [InlineData("SteamGridDbApiKey", true)]
    [InlineData("Password", true)]
    [InlineData("AccessToken", true)]
    [InlineData("SunshineCredentials", true)]
    [InlineData("Pin", true)]
    [InlineData("GameTitle", false)]
    [InlineData("DatabasePath", false)]
    [InlineData("SecretName", true)]
    public void Detects_sensitive_property_names(string name, bool expected) =>
        SensitiveDataEnricher.IsSensitiveName(name).ShouldBe(expected);

    [Fact]
    public void Masks_sensitive_values_and_keeps_others()
    {
        var evt = new LogEvent(DateTimeOffset.Now, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse("x {ApiKey} {GameTitle}"),
            [new LogEventProperty("ApiKey", new ScalarValue("abc123")), new LogEventProperty("GameTitle", new ScalarValue("Hades"))]);

        new SensitiveDataEnricher().Enrich(evt, null!);

        evt.Properties["ApiKey"].ToString().ShouldContain(SensitiveDataEnricher.Mask);
        evt.Properties["ApiKey"].ToString().ShouldNotContain("abc123");
        evt.Properties["GameTitle"].ToString().ShouldContain("Hades");
    }
}
