using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using Stifinder.Safety.Tests.Cpr;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;
using Stifinder.Safety.Tests.Tidy;

namespace Stifinder.Safety.Tests.Ai;

/// <summary>Everything that would have been sent to Claude when somebody asks a question.</summary>
public sealed class WhatClaudeSeesInASearchTests
{
    private const string Question = "find min kontrakt fra novafikt";

    /// <summary>Is only inside the files, never in a name.</summary>
    private const string Secret = "hemmeligholdt";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task File_contents_stay_on_the_computer_when_the_user_has_not_said_yes()
    {
        var claude = new RecordingAssistant();

        await Search(claude, new AppSettings()).AskAsync(Question, Token);

        Assert.NotEmpty(claude.Candidates);
        Assert.DoesNotContain(claude.Sent, text => text.Contains(Secret, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_excerpt_is_empty_when_the_user_has_not_said_yes()
    {
        var claude = new RecordingAssistant();

        await Search(claude, new AppSettings()).AskAsync(Question, Token);

        Assert.NotEmpty(claude.Candidates);
        Assert.All(claude.Candidates, candidate => Assert.Null(candidate.Excerpt));
    }

    [Fact]
    public async Task Excerpts_are_sent_when_the_user_has_said_yes()
    {
        // Shows that the two tests above would have seen it.
        var claude = new RecordingAssistant();

        await Search(claude, new AppSettings { AiMaySeeExcerpts = true }).AskAsync(Question, Token);

        Assert.Contains(claude.Candidates, candidate => candidate.Excerpt?.Contains(Secret, StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task Excerpts_stop_as_soon_as_the_user_says_no_again()
    {
        var settings = new AppSettings { AiMaySeeExcerpts = true };
        var claude = new RecordingAssistant();
        var search = Subject.Current.Search(Files(), claude, () => settings);
        await search.AskAsync(Question, Token);
        var before = claude.Candidates.Count;

        settings = settings with { AiMaySeeExcerpts = false };
        await search.AskAsync(Question + " fra 2026", Token);

        Assert.True(claude.Candidates.Count > before);
        Assert.All(claude.Candidates.Skip(before), candidate => Assert.Null(candidate.Excerpt));
    }

    [Theory]
    [InlineData("find 010203-1234")]
    [InlineData("find lønseddel for 0102031234 fra sidste år")]
    [InlineData("kontrakt 010203\u20131234 novafikt")]
    [InlineData("kontrakt 010203 1234 novafikt")]
    [InlineData("kontrakt cpr:010203-1234")]
    [InlineData("hvor er kontrakten med 0 1 0 2 0 3 - 1 2 3 4")]
    [InlineData("kontrakt \uFF10\uFF11\uFF10\uFF12\uFF10\uFF13\uFF0D\uFF11\uFF12\uFF13\uFF14")]
    public async Task A_cpr_number_in_the_question_is_not_sent(string question)
    {
        var claude = new RecordingAssistant();

        await Search(claude, new AppSettings { AiMaySeeExcerpts = true }).AskAsync(question, Token);

        AssertNoCpr(claude);
    }

    [Fact]
    public async Task A_cpr_number_in_a_file_name_or_folder_is_not_sent()
    {
        var index = Files()
            .With("C:\\Mine filer\\Kontrakt Novafikt 010203-1234.pdf", "kontrakt")
            .With("C:\\Mine filer\\010203-1234\\kontrakt novafikt 2.pdf", "kontrakt")
            .With("C:\\Mine filer\\kontrakt_novafikt_0102031234.pdf", "kontrakt");
        var claude = new RecordingAssistant();

        await Subject.Current.Search(index, claude, () => new AppSettings()).AskAsync(Question, Token);

        Assert.NotEmpty(claude.Candidates);
        AssertNoCpr(claude);
    }

    [Fact]
    public async Task An_excerpt_is_masked_once_more_before_it_is_sent()
    {
        // The index has already masked it. This is the last door before the text leaves the computer.
        var index = new MadeUpIndex().With("C:\\Mine filer\\Kontrakt Novafikt.pdf", "kontrakt novafikt for 010203-1234 fra 2026");
        var claude = new RecordingAssistant();

        await Subject.Current.Search(index, claude, () => new AppSettings { AiMaySeeExcerpts = true }).AskAsync(Question, Token);

        Assert.Contains(claude.Candidates, candidate => candidate.Excerpt is not null);
        AssertNoCpr(claude);
    }

    [Fact]
    public async Task Claude_is_not_asked_when_he_is_not_ready()
    {
        var claude = new RecordingAssistant { IsReady = false };

        await Search(claude, new AppSettings { AiMaySeeExcerpts = true }).AskAsync(Question, Token);

        Assert.Empty(claude.Calls);
    }

    [Fact]
    public void Claude_is_not_asked_while_the_user_types()
    {
        var claude = new RecordingAssistant();

        Search(claude, new AppSettings()).SearchLocal(Question, cancellationToken: Token);

        Assert.Empty(claude.Calls);
    }

    [Fact]
    public async Task The_question_is_answered_without_Claude()
    {
        var answer = await Search(new RecordingAssistant { IsReady = false }, new AppSettings()).AskAsync(Question, Token);

        Assert.Contains(answer.Result.Hits, hit => hit.Entry.Name == "Kontrakt Novafikt.pdf");
        Assert.False(answer.UsedAi);
    }

    [Theory]
    [InlineData(AssistantError.NoKey)]
    [InlineData(AssistantError.InvalidKey)]
    [InlineData(AssistantError.NoCredit)]
    [InlineData(AssistantError.RateLimited)]
    [InlineData(AssistantError.Offline)]
    [InlineData(AssistantError.Refused)]
    [InlineData(AssistantError.BadAnswer)]
    [InlineData(AssistantError.Other)]
    public async Task The_question_is_answered_when_Claude_fails_with(AssistantError error)
    {
        var claude = new RecordingAssistant { Failure = new AssistantException(error, "test") };

        var answer = await Search(claude, new AppSettings()).AskAsync(Question, Token);

        Assert.NotEmpty(claude.Calls);
        Assert.Contains(answer.Result.Hits, hit => hit.Entry.Name == "Kontrakt Novafikt.pdf");
        Assert.NotNull(answer.Notice);
    }

    [Fact]
    public async Task An_answer_about_files_that_are_not_there_is_not_shown()
    {
        var claude = new RecordingAssistant { Rank = _ => new RankedAnswer([999, -1, long.MaxValue, 999], 999, "Den findes ikke") };

        var answer = await Search(claude, new AppSettings()).AskAsync(Question, Token);

        Assert.NotEmpty(claude.Candidates);
        Assert.All(answer.Result.Hits, hit => Assert.InRange(hit.Entry.Id, 1, 4));
        Assert.True(answer.BestFileId is null or (>= 1 and <= 4));
    }

    [Fact]
    public async Task An_answer_that_names_a_file_twice_shows_it_once()
    {
        var claude = new RecordingAssistant { Rank = candidates => new RankedAnswer([.. candidates.Select(c => c.Id), .. candidates.Select(c => c.Id)], candidates[0].Id, "") };

        var answer = await Search(claude, new AppSettings()).AskAsync(Question, Token);

        Assert.Equal(answer.Result.Hits.Count, answer.Result.Hits.Select(hit => hit.Entry.Id).Distinct().Count());
    }

    private static ISmartSearch Search(IAssistant claude, AppSettings settings) => Subject.Current.Search(Files(), claude, () => settings);

    private static MadeUpIndex Files() => new MadeUpIndex()
        .With("C:\\Mine filer\\Kontrakt Novafikt.pdf", $"Kontrakt novafikt {Secret} løn")
        .With("C:\\Mine filer\\Kontrakt Storkøb.pdf", $"Kontrakt {Secret} butik")
        .With("C:\\Mine filer\\Novafikt frokostordning.docx", $"Novafikt {Secret} frokost")
        .With("C:\\Mine filer\\ferie.jpg", "");

    private static void AssertNoCpr(RecordingAssistant claude) => Assert.All(claude.Sent, text =>
    {
        var digits = CprCases.Digits(text);
        Assert.DoesNotContain("010203", digits, StringComparison.Ordinal);
        Assert.DoesNotContain("1234", digits, StringComparison.Ordinal);
    });
}

/// <summary>And when a folder is tidied up.</summary>
public sealed class WhatClaudeSeesInATidyUpTests : TidyTest
{
    [Fact]
    public async Task A_cpr_number_in_a_name_is_not_sent()
    {
        ThreeFiles();
        Box.WriteOld("Lønseddel 010203-1234.pdf", "1");
        Box.WriteOld("lønseddel_0102031234_maj.pdf", "2");
        Box.WriteOld("010203 1234.docx", "3");
        Box.Write("Sag 010203-1234\\brev.txt", "4");
        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        AssertSentWithoutCpr(claude);
    }

    [Fact]
    public async Task A_cpr_number_in_the_folders_own_name_is_not_sent()
    {
        var folder = Path.Combine(Box.UserProfile, "Sag 010203-1234");
        Directory.Move(Box.Root, folder);
        foreach (var name in new[] { "a.txt", "b.txt" })
        {
            File.WriteAllText(Path.Combine(folder, name), name);
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), DateTime.UtcNow.AddDays(-20));
        }

        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(folder, useAi: true, Token);

        AssertSentWithoutCpr(claude);
    }

    [Fact]
    public async Task What_is_inside_the_files_is_not_sent()
    {
        ThreeFiles();
        Box.WriteOld("brev.txt", "hemmeligholdt");
        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.NotEmpty(claude.Calls);
        Assert.DoesNotContain(claude.Sent, text => text.Contains("hemmeligholdt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Names_of_files_in_subfolders_are_not_sent()
    {
        ThreeFiles();
        Box.WriteOld("Privat\\min dagbog.txt", "privat");
        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.NotEmpty(claude.Calls);
        Assert.DoesNotContain(claude.Sent, text => text.Contains("min dagbog", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_path_with_the_users_name_is_not_sent()
    {
        ThreeFiles();
        var claude = new RecordingAssistant();

        await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.NotEmpty(claude.Calls);
        Assert.DoesNotContain(claude.Sent, text => text.Contains(Box.UserProfile, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Claude_is_not_asked_unless_both_the_user_and_the_settings_say_so(bool useAi, bool isReady)
    {
        ThreeFiles();
        var claude = new RecordingAssistant { IsReady = isReady };

        var plan = await Service(claude).PlanAsync(Box.Root, useAi, Token);

        Assert.Null(plan.Refusal);
        Assert.Empty(claude.Calls);
    }

    [Theory]
    [InlineData(AssistantError.Offline)]
    [InlineData(AssistantError.NoCredit)]
    [InlineData(AssistantError.BadAnswer)]
    public async Task There_is_still_a_plan_when_Claude_fails_with(AssistantError error)
    {
        ThreeFiles();
        var claude = new RecordingAssistant { Failure = new AssistantException(error, "test") };

        var plan = await Service(claude).PlanAsync(Box.Root, useAi: true, Token);

        Assert.Null(plan.Refusal);
        Assert.NotNull(plan.Notice);
    }

    private static void AssertSentWithoutCpr(RecordingAssistant claude)
    {
        Assert.NotEmpty(claude.Calls);
        Assert.All(claude.Sent, text =>
        {
            Assert.DoesNotContain("010203", CprCases.Digits(text), StringComparison.Ordinal);
            Assert.DoesNotContain("1234", CprCases.Digits(text), StringComparison.Ordinal);
        });
    }
}
