using System;
using System.IO;
using NUnit.Framework;

public class TokenTests
{
    string dir;

    [SetUp]
    public void SetUp() => Directory.CreateDirectory(dir = Path.Combine(Path.GetTempPath(), "xrclaw-token-" + Guid.NewGuid()));

    [TearDown]
    public void TearDown() => Directory.Delete(dir, true);

    string File(string name, string content)
    {
        var path = Path.Combine(dir, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    [Test]
    public void EnvironmentVariable_BeatsTheFiles()
    {
        var token = OpenClawClient.LoadToken("from-env", File("a.txt", "from-a"));

        Assert.That(token, Is.EqualTo("from-env"));
    }

    [Test]
    public void FirstExistingFile_Wins_AndIsTrimmed()
    {
        var missing = Path.Combine(dir, "missing.txt");

        var token = OpenClawClient.LoadToken(null, missing, File("a.txt", "from-a\n"), File("b.txt", "from-b"));

        Assert.That(token, Is.EqualTo("from-a"));
    }

    [Test]
    public void TheDataFolderOfTheApp_IsTheLastSource()
    {
        // On the headset neither the variable nor UserSettings/ exists: the file the deploy script pushed is the source.
        var token = OpenClawClient.LoadToken("", Path.Combine(dir, "missing.txt"), File("data.txt", "from-data"));

        Assert.That(token, Is.EqualTo("from-data"));
    }

    [Test]
    public void WithoutAnySource_Throws()
    {
        Assert.Throws<Exception>(() => OpenClawClient.LoadToken(null, Path.Combine(dir, "missing.txt")));
    }

    [Test]
    public void TryLoadToken_WithoutAnySource_IsNull()
    {
        Assert.That(OpenClawClient.TryLoadToken(null, Path.Combine(dir, "missing.txt")), Is.Null);
    }

    [Test]
    public void TheDefaultSources_EndWithTheFileInPersistentDataPath()
    {
        Assert.That(OpenClawClient.TokenFiles[^1],
            Is.EqualTo(Path.Combine(UnityEngine.Application.persistentDataPath, "OpenClawToken.txt")));
    }
}
