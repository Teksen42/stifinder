using System.Text;
using Stifinder.Core.Ai;

namespace Stifinder.Core.Tests.Ai;

public sealed class KeyStoreTests : IDisposable
{
    // Made up. It only has the shape of a real key.
    private const string Key = "sk-ant-api03-opdigtet-noegle-til-test-0000000000-WXYZ";

    private readonly TempFolder _temp = new();
    private readonly AppPaths _paths;
    private readonly KeyStore _store;

    public KeyStoreTests()
    {
        _paths = new AppPaths(_temp.Path);
        _store = new KeyStore(_paths);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Without_a_file_there_is_no_key()
    {
        Assert.False(_store.HasKey);
        Assert.Null(_store.Hint);
        Assert.Null(_store.Read());
    }

    [Fact]
    public void A_saved_key_comes_back_trimmed_also_after_a_restart()
    {
        _store.Save("  " + Key + "\r\n");

        var again = new KeyStore(_paths);
        Assert.True(again.HasKey);
        Assert.Equal(Key, again.Read());
        Assert.Equal("WXYZ", again.Hint);
    }

    [Fact]
    public void The_file_does_not_hold_the_key_as_text()
    {
        _store.Save(Key);

        var bytes = File.ReadAllBytes(_paths.SecretFile);
        Assert.DoesNotContain("opdigtet", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("opdigtet", Encoding.Unicode.GetString(bytes), StringComparison.Ordinal);
        Assert.Equal([_paths.SecretFile], Directory.GetFiles(_temp.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hemmeligt-kodeord-der-ikke-er-en-noegle")]
    [InlineData("sk-ant-kort")]
    [InlineData("sk-ant-api03-med mellemrum-hemmeligt-0000000000")]
    public void Something_that_is_not_a_key_is_refused_without_repeating_it(string wrong)
    {
        var error = Assert.Throws<FormatException>(() => _store.Save(wrong));

        Assert.False(_store.HasKey);
        Assert.Contains("sk-ant-", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hemmeligt", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_refused_key_leaves_the_old_one()
    {
        _store.Save(Key);

        Assert.Throws<FormatException>(() => _store.Save("forkert"));

        Assert.Equal(Key, _store.Read());
    }

    [Fact]
    public void A_removed_key_is_gone()
    {
        _store.Save(Key);
        _store.Remove();
        _store.Remove();

        Assert.False(_store.HasKey);
        Assert.False(File.Exists(_paths.SecretFile));
    }

    [Fact]
    public void A_damaged_file_counts_as_no_key()
    {
        File.WriteAllBytes(_paths.SecretFile, [1, 2, 3, 4]);

        Assert.False(_store.HasKey);
        Assert.Null(_store.Read());
        Assert.Null(_store.Hint);
    }

    [Fact]
    public void ToString_does_not_show_the_key()
    {
        _store.Save(Key);

        Assert.DoesNotContain("opdigtet", _store.ToString(), StringComparison.Ordinal);
    }
}
