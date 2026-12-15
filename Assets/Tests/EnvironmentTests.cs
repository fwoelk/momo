using NUnit.Framework;

public class EnvironmentTests
{
    [TestCase(AppEnvironment.Demo, AppEnvironment.Dev, AppEnvironment.Dev, AppEnvironment.Demo)]
    [TestCase(AppEnvironment.Dev, AppEnvironment.Demo, AppEnvironment.Demo, AppEnvironment.Dev)]
    public void TheBuild_DecidesBeforeTheSettingsFileAndTheInspector(AppEnvironment built, AppEnvironment config, AppEnvironment inspector, AppEnvironment expected)
    {
        Assert.That(AppEnvironments.Resolve(built, config, inspector), Is.EqualTo(expected));
    }

    [Test]
    public void WithoutABuildFile_TheSettingsFileDecidesBeforeTheInspector()
    {
        Assert.That(AppEnvironments.Resolve(null, AppEnvironment.Demo, AppEnvironment.Dev), Is.EqualTo(AppEnvironment.Demo));
    }

    [Test]
    public void WithoutBuildFileAndSetting_TheInspectorDecides()
    {
        Assert.That(AppEnvironments.Resolve(null, null, AppEnvironment.Dev), Is.EqualTo(AppEnvironment.Dev));
        Assert.That(AppEnvironments.Resolve(null, null, AppEnvironment.Demo), Is.EqualTo(AppEnvironment.Demo));
    }

    [Test]
    public void AReleaseBuild_IsTheDemoVersion_ADevBuildOrPatchTheDevelopmentVersion()
    {
        Assert.That(AppEnvironments.NameOf(AppEnvironments.OfBuild(release: true)), Is.EqualTo("demo"));
        Assert.That(AppEnvironments.NameOf(AppEnvironments.OfBuild(release: false)), Is.EqualTo("dev"));
    }

    [TestCase(AppEnvironment.Dev, "openclaw/xrclaw-dev", "agent:xrclaw-dev:openai-user:xrclaw")]
    [TestCase(AppEnvironment.Demo, "openclaw/xrclaw", "agent:xrclaw:openai-user:xrclaw")]
    public void EachEnvironment_HasItsAgentAndSessionKey(AppEnvironment environment, string agent, string key)
    {
        Assert.That(AppEnvironments.AgentOf(environment), Is.EqualTo(agent));
        Assert.That(AppEnvironments.SessionKeyOf(environment, "xrclaw"), Is.EqualTo(key));
    }
}
