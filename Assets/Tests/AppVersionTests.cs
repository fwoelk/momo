using NUnit.Framework;

public class AppVersionTests
{
    [Test]
    public void Json_GivesItsVersion()
    {
        Assert.That(AppVersion.Parse("{ \"version\": \"v0.2.0-3-gabc1234\" }", "v0.1.0"), Is.EqualTo("v0.2.0-3-gabc1234"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not json")]
    [TestCase("{ }")]
    public void NoUsableJson_GivesTheFallback(string json)
    {
        Assert.That(AppVersion.Parse(json, "v0.1.0"), Is.EqualTo("v0.1.0"));
    }

    [TestCase("{ \"version\": \"v0.4.0\", \"environment\": \"demo\" }", AppEnvironment.Demo)]
    [TestCase("{ \"version\": \"v0.4.0-3-gabc1234\", \"environment\": \"dev\" }", AppEnvironment.Dev)]
    public void Json_GivesTheEnvironmentOfTheBuild(string json, AppEnvironment expected)
    {
        Assert.That(AppVersion.ParseEnvironment(json), Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("not json")]
    [TestCase("{ \"version\": \"v0.4.0\" }")]
    [TestCase("{ \"environment\": \"staging\" }")]
    public void JsonWithoutAnEnvironment_GivesNone(string json)
    {
        Assert.That(AppVersion.ParseEnvironment(json), Is.Null);
    }

    [Test]
    public void Title_IsTheAppNameAndTheVersion()
    {
        Assert.That(AppVersion.TitleOf("v0.2.0"), Is.EqualTo("XR Claw v0.2.0"));
    }
}
