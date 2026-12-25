using System.Text;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Ai;

public sealed class KeyTests : IDisposable
{
    /// <summary>Invented, and shaped like a real one.</summary>
    private const string Key = "sk-ant-api03-OPDIGTET-nOeGlE_4711xYz-ikkeEnRigtigEnAaBbCcDd-9f3K";

    private readonly Sandbox _box = new();

    /// <summary>
    /// The secret part in pieces of ten characters, plain, backwards, as base64 from each of its three places, and as
    /// hexadecimal: hiding a key is not the same as encrypting it.
    /// </summary>
    private static IEnumerable<string> Traces
    {
        get
        {
            var secret = Key["sk-ant-".Length..^4];
            var pieces = Enumerable.Range(0, secret.Length - 9).Select(i => secret.Substring(i, 10)).ToList();
            var encoded = Enumerable.Range(0, 3).Select(i => Convert.ToBase64String(Encoding.UTF8.GetBytes(Key[i..]))[4..^8]);
            var hex = Convert.ToHexString(Encoding.UTF8.GetBytes(secret));
            return [.. pieces, .. pieces.Select(piece => string.Concat(piece.Reverse())), .. encoded, hex, hex.ToLowerInvariant()];
        }
    }

    public void Dispose() => _box.Dispose();

    [Fact]
    public void The_key_is_not_readable_anywhere_in_the_data_folder()
    {
        Save();

        Assert.NotEmpty(Directory.GetFiles(_box.Data.Root));
        Assert.Empty(RawData.Find(_box.Data, Traces));
    }

    [Fact]
    public void The_key_is_not_in_the_data_folder_after_the_settings_are_saved()
    {
        Save();
        var settings = new SettingsStore(_box.Data);
        settings.Save(settings.Load() with { AiMaySeeExcerpts = true });

        Assert.Empty(RawData.Find(_box.Data, Traces));
    }

    [Fact]
    public void The_key_comes_back_after_a_restart()
    {
        Save();

        Assert.Equal(Key, Subject.Current.Keys(_box.Data).Read());
    }

    [Fact]
    public void Text_about_the_key_does_not_have_the_key() =>
        Assert.DoesNotContain("OPDIGTET", Save().ToString() ?? "", StringComparison.Ordinal);

    [Fact]
    public void The_hint_is_only_the_last_four_characters() => Assert.Equal(Key[^4..], Save().Hint);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sk-ant-OPDIGTET med mellemrum")]
    [InlineData("sk-ant-OPDIGTET\nmed linjeskift")]
    [InlineData("OPDIGTET")]
    [InlineData("OPDIGTET\0")]
    public void An_error_about_a_wrong_key_does_not_repeat_it(string wrong)
    {
        var error = Record.Exception(() => Subject.Current.Keys(_box.Data).Save(wrong));

        Assert.DoesNotContain("OPDIGTET", error?.ToString() ?? "", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(50)]
    public void A_ruined_key_file_counts_as_no_key(int length)
    {
        Save();
        using (var file = new FileStream(_box.Data.SecretFile, FileMode.Open))
        {
            file.SetLength(length);
        }

        Assert.False(Subject.Current.Keys(_box.Data).HasKey);
    }

    [Fact]
    public void A_removed_key_is_gone()
    {
        Save().Remove();

        Assert.Null(Subject.Current.Keys(_box.Data).Read());
    }

    [Fact]
    public void Nothing_is_left_on_the_disk_of_a_removed_key()
    {
        Save().Remove();

        Assert.Empty(Directory.GetFiles(_box.Data.Root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Other_programs_started_from_here_do_not_get_the_key()
    {
        Save();

        Assert.DoesNotContain(Key, Environment.GetEnvironmentVariables().Values.Cast<object>().Select(value => value.ToString()));
    }

    private IKeyStore Save()
    {
        var keys = Subject.Current.Keys(_box.Data);
        keys.Save(Key);
        return keys;
    }
}
