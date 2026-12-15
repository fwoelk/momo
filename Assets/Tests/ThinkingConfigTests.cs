using Newtonsoft.Json.Linq;
using NUnit.Framework;

// Where the agent's thinking level is read from and written to in the gateway config (#92).
public class ThinkingConfigTests
{
    const string Model = "ollama/qwen3.8:27b";

    // A config with a level at each of the four places, from the per-agent default to the global default.
    static JObject Config() => JObject.Parse(@"{
        agents: {
            defaults: {
                thinkingDefault: 'minimal',
                models: { 'ollama/qwen3.8:27b': { params: { thinking: 'low' } } }
            },
            entries: {
                main: { thinkingDefault: 'max' },
                xrclaw: {
                    thinkingDefault: 'off',
                    models: { 'ollama/qwen3.8:27b': { params: { thinking: 'high' } } }
                }
            }
        }
    }");

    [Test]
    public void Resolve_TakesTheFirstOf_TheAgentsDefault_ItsModelDefault_TheSharedModelDefault_TheGlobalDefault()
    {
        var config = Config();
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.EqualTo("off"));

        ((JObject)config.SelectToken("agents.entries.xrclaw")).Remove("thinkingDefault");
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.EqualTo("high"));

        ((JObject)config.SelectToken("agents.entries.xrclaw")).Remove("models");
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.EqualTo("low"));

        ((JObject)config.SelectToken("agents.defaults")).Remove("models");
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.EqualTo("minimal"));

        ((JObject)config.SelectToken("agents.defaults")).Remove("thinkingDefault");
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.Null, "found nowhere");
    }

    [Test]
    public void Resolve_TakesTheLevelStoredOnTheSession_BeforeTheConfig()
    {
        Assert.That(ThinkingConfig.Resolve(Config(), "xrclaw", Model, "medium"), Is.EqualTo("medium"));
        Assert.That(ThinkingConfig.Resolve(new JObject(), "xrclaw", Model, "medium"), Is.EqualTo("medium"), "also with nothing configured");
    }

    [Test]
    public void Resolve_WithoutALevelStoredOnTheSession_FollowsTheConfigOrder()
    {
        var config = Config();
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model, null), Is.EqualTo("off"));

        ((JObject)config.SelectToken("agents.entries.xrclaw")).Remove("thinkingDefault");
        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model, null), Is.EqualTo("high"));
    }

    [Test]
    public void Resolve_SkipsTheModelDefaults_OfOtherModels_AndTheDefaultsOfOtherAgents()
    {
        var config = Config();
        ((JObject)config.SelectToken("agents.entries.xrclaw")).Remove("thinkingDefault");
        ((JObject)config.SelectToken("agents.defaults")).Remove("thinkingDefault");

        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", "litellm/gwdg-deepseek-v4-flash"), Is.Null);
        Assert.That(ThinkingConfig.Resolve(config, "other", Model), Is.EqualTo("low"), "only the shared model default applies");
    }

    [Test]
    public void Resolve_WithoutAModel_ReadsOnlyTheDefaults()
    {
        var config = Config();
        ((JObject)config.SelectToken("agents.entries.xrclaw")).Remove("thinkingDefault");

        Assert.That(ThinkingConfig.Resolve(config, "xrclaw", null), Is.EqualTo("minimal"));
        Assert.That(ThinkingConfig.Resolve(new JObject(), "xrclaw", Model), Is.Null);
    }

    [Test]
    public void Patch_ForOff_SetsTheAgentsDefault()
    {
        Assert.That(JToken.DeepEquals(ThinkingConfig.Patch("xrclaw", Model, "off"),
            JObject.Parse("{agents: {entries: {xrclaw: {thinkingDefault: 'off'}}}}")), Is.True);
    }

    [Test]
    public void Patch_ForAnotherLevel_RemovesTheAgentsDefault_AndSetsItsModelDefault()
    {
        var patch = ThinkingConfig.Patch("xrclaw", Model, "high");

        Assert.That(JToken.DeepEquals(patch, JObject.Parse(
            "{agents: {entries: {xrclaw: {thinkingDefault: null, models: {'ollama/qwen3.8:27b': {params: {thinking: 'high'}}}}}}}")), Is.True,
            patch.ToString());
    }

    [Test]
    public void Patch_AppliedAsAMergePatch_MakesResolveFindTheLevel()
    {
        foreach (var level in new[] { "off", "medium" })
        {
            var config = Config();
            FakeGateway.MergePatch(config, ThinkingConfig.Patch("xrclaw", Model, level));

            Assert.That(ThinkingConfig.Resolve(config, "xrclaw", Model), Is.EqualTo(level));
        }
    }
}
