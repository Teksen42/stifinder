using System.Globalization;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Stifinder.Core.Indexing;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Ai;

/// <summary>What the answers so far have cost. A request that failed is not in here.</summary>
public sealed record ClaudeUsage(int Requests, long InputTokens, long OutputTokens);

/// <summary>
/// Claude through the official SDK. Every failure becomes an <see cref="AssistantException"/> with a short
/// message, so the caller can go on without Claude. Nothing that is sent or received is logged or put in an exception.
/// </summary>
public sealed class ClaudeAssistant : IAssistant, IDisposable
{
    private const int MaxCandidates = 60;
    private static readonly TimeSpan PauseBeforeRetry = TimeSpan.FromMilliseconds(400);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IKeyStore _keys;
    private readonly Func<AppSettings> _settings;
    private readonly Func<string?> _environmentKey;
    private readonly TimeSpan? _timeLimit;
    private readonly bool _keyFromEnvironmentToo;
    private readonly HttpClient _http;
    private readonly Lock _counting = new();
    private ClaudeUsage _usage = new(0, 0, 0);

    /// <param name="keyFromEnvironmentToo">
    /// Use ANTHROPIC_API_KEY when no key is saved. Only for a command where the user asks for Claude each time: a
    /// variable that was set for another program is not a yes to sending file names from this one.
    /// </param>
    public ClaudeAssistant(IKeyStore keys, Func<AppSettings> settings, bool keyFromEnvironmentToo = false)
        : this(
            keys,
            settings,
            new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) },
            () => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"),
            keyFromEnvironmentToo: keyFromEnvironmentToo)
    {
    }

    /// <summary>For tests: another end of the wire, and a stand-in for the environment.</summary>
    internal ClaudeAssistant(
        IKeyStore keys, Func<AppSettings> settings, HttpMessageHandler handler, Func<string?> environmentKey, TimeSpan? timeLimit = null, bool keyFromEnvironmentToo = false)
    {
        _keys = keys;
        _settings = settings;
        _environmentKey = environmentKey;
        _keyFromEnvironmentToo = keyFromEnvironmentToo;
        _timeLimit = timeLimit;
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }; // Each call has its own limit instead.
    }

    public bool IsReady => _settings().AiEnabled && Key() is not null;

    /// <summary>Counted from when this object was made.</summary>
    public ClaudeUsage Usage
    {
        get
        {
            lock (_counting)
            {
                return _usage;
            }
        }
    }

    public async Task<Interpretation> InterpretAsync(string question, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        var answer = await AskAsync<InterpretationAnswer>(
            Prompts.Interpret, Prompts.InterpretInput(question, today), Prompts.InterpretSchema, 2000, TimeSpan.FromSeconds(15), inAHurry: true, cancellationToken).ConfigureAwait(false);

        var groups = (answer.Groups ?? [])
            .Select(group => (IReadOnlyList<string>)[.. Words(group, 60).Take(10)])
            .Where(group => group.Count > 0)
            .Take(6)
            .ToList();
        var kinds = (answer.Kinds ?? [])
            .Select(kind => Enum.TryParse<FileKind>(kind, ignoreCase: true, out var known) && Enum.IsDefined(known) ? known : FileKind.Other)
            .Where(kind => kind != FileKind.Other)
            .Distinct()
            .ToList();
        var extensions = Words(answer.Extensions, 12)
            .Select(extension => extension.TrimStart('.').ToLowerInvariant())
            .Where(extension => extension.Length is > 0 and <= 10 && extension.All(char.IsLetterOrDigit))
            .Distinct()
            .ToList();
        var (from, to) = (Date(answer.From), Date(answer.To));
        if (from > to)
        {
            (from, to) = (to, from);
        }

        var folder = Prompts.Line(answer.Folder, 100);
        var sort = answer.Sort switch
        {
            "newest" => SortOrder.Newest,
            "oldest" => SortOrder.Oldest,
            "largest" => SortOrder.Largest,
            _ => SortOrder.Relevance,
        };
        return new Interpretation(groups, kinds, extensions, from, to, folder.Length == 0 ? null : folder, sort);
    }

    /// <summary>
    /// Every candidate comes back in <see cref="RankedAnswer.OrderedIds"/>: Claude's order first, then the rest as they were.
    /// Excerpts are left out here too when the setting is off, whatever the caller filled in.
    /// </summary>
    public async Task<RankedAnswer> RankAsync(string question, IReadOnlyList<RankCandidate> candidates, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            return new RankedAnswer([], null, "");
        }

        IReadOnlyList<RankCandidate> shown = [.. candidates.Take(MaxCandidates)];
        var answer = await AskAsync<RankAnswer>(
            Prompts.Rank, Prompts.RankInput(question, shown, _settings().AiMaySeeExcerpts), Prompts.RankSchema, 2000, TimeSpan.FromSeconds(20), inAHurry: true, cancellationToken).ConfigureAwait(false);

        var best = answer.Best is { } number && number >= 1 && number <= shown.Count ? shown[number - 1].Id : (long?)null;
        var order = (answer.Order ?? []).Where(position => position >= 1 && position <= shown.Count).Select(position => shown[position - 1].Id);
        if (best is { } first)
        {
            order = order.Prepend(first);
        }

        return new RankedAnswer([.. order.Concat(candidates.Select(candidate => candidate.Id)).Distinct()], best, Prompts.Line(answer.Explanation, 240));
    }

    /// <summary>Folder names come back as Claude wrote them. The caller checks them before they are used.</summary>
    public async Task<TidySuggestion> SuggestTidyAsync(string folderName, IReadOnlyList<TidyFile> files, IReadOnlyList<string> existingFolders, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folderName);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(existingFolders);
        IReadOnlyList<TidyFile> shown = [.. files.Where(file => !CprMasker.IsIn(file.Name))];
        if (shown.Count == 0)
        {
            return new TidySuggestion([], "");
        }

        // The answer holds a number per file, so it grows slowly. The rest is room for thinking.
        var maxTokens = Math.Min(16_000, 4_000 + (shown.Count * 10));
        var input = Prompts.TidyInput(folderName, shown, [.. existingFolders.Where(name => !CprMasker.IsIn(name))]);
        var answer = await AskAsync<TidyAnswer>(Prompts.Tidy, input, Prompts.TidySchema, maxTokens, TimeSpan.FromSeconds(90), inAHurry: false, cancellationToken).ConfigureAwait(false);

        var moves = new List<TidySuggestedMove>();
        var used = new HashSet<int>();
        foreach (var folder in answer.Folders ?? [])
        {
            if (string.IsNullOrWhiteSpace(folder?.Name))
            {
                continue;
            }

            var reason = Prompts.Line(folder.Reason, 120);
            foreach (var number in folder.Files ?? [])
            {
                if (number >= 1 && number <= shown.Count && used.Add(number))
                {
                    moves.Add(new TidySuggestedMove(shown[number - 1].Name, folder.Name, reason));
                }
            }
        }

        return new TidySuggestion(moves, Prompts.Line(answer.Summary, 240));
    }

    /// <summary>Works while AI is switched off, so the key can be tried before the switch is turned on.</summary>
    public async Task TestAsync(CancellationToken cancellationToken = default)
    {
        // Any answer shows that the key works, also one that was cut off.
        await SendAsync(
            new MessageCreateParams
            {
                Model = Model(),
                MaxTokens = 200,
                OutputConfig = new OutputConfig { Effort = Effort.Low },
                Messages = [new UserMessageParam { Content = "Svar kun: ok" }],
            },
            TimeSpan.FromSeconds(20),
            cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _http.Dispose();

    /// <param name="inAHurry">The user sits and waits, so the answer is wanted without thinking it over first.</param>
    private async Task<T> AskAsync<T>(
        string system, string input, IReadOnlyDictionary<string, JsonElement> schema, int maxTokens, TimeSpan limit, bool inAHurry, CancellationToken cancellationToken)
        where T : class
    {
        if (!_settings().AiEnabled)
        {
            throw new AssistantException(AssistantError.Other, Say("Claude er slået fra i indstillingerne.", "Claude is switched off in Settings."));
        }

        // Only what all three models accept: no sampling settings, no forced tool and no prefill. Effort is what holds
        // the thinking, and with it the price and the wait, down. Haiku is the only one that can be told not to think.
        var request = new MessageCreateParams
        {
            Model = Model(),
            MaxTokens = maxTokens,
            System = system,
            OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = schema } },
            Messages = [new UserMessageParam { Content = input }],
        };
        if (inAHurry && Model() == AiModels.Haiku)
        {
            request = request with { Thinking = new ThinkingConfigDisabled() };
        }

        var message = await SendAsync(request, limit, cancellationToken).ConfigureAwait(false);
        if (StopReasonOf(message) == "schema_enforcement_failed")
        {
            message = await SendAsync(request, limit, cancellationToken).ConfigureAwait(false); // Asking again can succeed.
        }

        return StopReasonOf(message) switch
        {
            "end_turn" => Read<T>(message),
            "refusal" => throw new AssistantException(AssistantError.Refused, Say("Claude ville ikke svare på det her.", "Claude would not answer this.")),
            "max_tokens" => throw new AssistantException(AssistantError.BadAnswer, Say(
                "Claudes svar blev for langt og nåede ikke at blive færdigt.",
                "Claude's answer was too long and did not finish.")),
            _ => throw BadAnswer(),
        };
    }

    /// <summary>One call with one more try when the service is busy. The time limit covers both.</summary>
    private async Task<Message> SendAsync(MessageCreateParams request, TimeSpan limit, CancellationToken cancellationToken)
    {
        var key = Key() ?? throw new AssistantException(AssistantError.NoKey, Say(
            "Der er ingen nøgle til Claude. Sæt en ind under Indstillinger.",
            "There is no key for Claude. Put one in under Settings."));
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(_timeLimit ?? limit);

        // The address is fixed, so a variable in the environment cannot send file names somewhere else. The SDK's own
        // retries are off because they wait as long as the service asks, while the user sits and looks. Its traces are
        // off because they can hold what was asked.
        var client = new AnthropicClient { ApiKey = key, BaseUrl = "https://api.anthropic.com", HttpClient = _http, MaxRetries = 0, OpenTelemetry = false };
        try
        {
            try
            {
                return Count(await client.Messages.Create(request, timer.Token).ConfigureAwait(false));
            }
            catch (Anthropic5xxException)
            {
                await Task.Delay(PauseBeforeRetry, timer.Token).ConfigureAwait(false);
                return Count(await client.Messages.Create(request, timer.Token).ConfigureAwait(false));
            }
        }
        catch (Exception e)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw Translate(e);
        }
    }

    private Message Count(Message message)
    {
        var (input, output) = (0L, 0L);
        try
        {
            (input, output) = (message.Usage.InputTokens, message.Usage.OutputTokens);
        }
        catch (AnthropicException)
        {
            // The answer is still good when it does not say what it cost.
        }

        lock (_counting)
        {
            _usage = new(_usage.Requests + 1, _usage.InputTokens + input, _usage.OutputTokens + output);
        }

        return message;
    }

    private static AssistantException Translate(Exception exception) => exception switch
    {
        AssistantException known => known,
        AnthropicApiException e when IsAboutMoney(e) =>
            new AssistantException(AssistantError.NoCredit, Say(
                "Der er ikke flere penge på din konto hos Anthropic, eller grænsen for forbrug er nået. Se din konto på console.anthropic.com.",
                "There is no more money in your Anthropic account, or its spending limit has been reached. See your account at console.anthropic.com.")),
        AnthropicUnauthorizedException => new AssistantException(AssistantError.InvalidKey, Say(
            "Nøglen til Claude virker ikke. Sæt en ny ind under Indstillinger.",
            "The key for Claude does not work. Put in a new one under Settings.")),
        AnthropicForbiddenException => new AssistantException(AssistantError.InvalidKey, Say(
            "Nøglen til Claude har ikke lov til det her. Lav en ny, og sæt den ind under Indstillinger.",
            "The key for Claude is not allowed to do this. Make a new one and put it in under Settings.")),
        AnthropicRateLimitException => new AssistantException(AssistantError.RateLimited, Say(
            "Du har spurgt Claude for mange gange på kort tid. Vent et minut, og prøv igen.",
            "You have asked Claude too many times in a short while. Wait a minute and try again.")),
        AnthropicNotFoundException => new AssistantException(AssistantError.Other, Say(
            "Den udgave af Claude findes ikke længere. Vælg en anden under Indstillinger.",
            "That version of Claude is no longer there. Choose another one under Settings.")),
        Anthropic5xxException => new AssistantException(AssistantError.Other, Say("Claude har travlt lige nu. Prøv igen om lidt.", "Claude is busy right now. Try again in a moment.")),
        AnthropicApiException e => new AssistantException(AssistantError.Other, Say(
            $"Claude kunne ikke svare (fejl {(int)e.StatusCode}). Prøv igen om lidt.",
            $"Claude could not answer (error {(int)e.StatusCode}). Try again in a moment.")),
        OperationCanceledException => new AssistantException(AssistantError.Offline, Say(
            "Claude svarede ikke i tide. Prøv igen om lidt.",
            "Claude did not answer in time. Try again in a moment.")),
        AnthropicIOException or HttpRequestException or IOException => new AssistantException(AssistantError.Offline, Say(
            "Der er ingen forbindelse til Claude. Se, om der er internet, og prøv igen.",
            "There is no connection to Claude. Check the internet and try again.")),
        AnthropicException or JsonException => BadAnswer(),
        _ => new AssistantException(AssistantError.Other, Say("Claude kunne ikke svare. Prøv igen om lidt.", "Claude could not answer. Try again in a moment.")),
    };

    /// <summary>
    /// An empty account has been seen both as a 402 and as a 400 that only the text tells apart, so the text is looked
    /// at last. A spending limit comes as a 429 with a code of its own and does not go away by waiting a minute.
    /// </summary>
    private static bool IsAboutMoney(AnthropicApiException e) =>
        (int)e.StatusCode == 402 ||
        e.ErrorCode is "enforced_spend_limit_reached" or "contract_spend_limit_reached" ||
        (e is AnthropicBadRequestException && e.ApiMessage?.Contains("credit balance", StringComparison.OrdinalIgnoreCase) == true);

    private static T Read<T>(Message message)
        where T : class
    {
        try
        {
            // The last text block: thinking can come before it.
            var text = message.Content.Select(block => block.Value).OfType<TextBlock>().LastOrDefault()?.Text;
            return (text is null ? null : JsonSerializer.Deserialize<T>(text, Json)) ?? throw BadAnswer();
        }
        catch (Exception e) when (e is JsonException or AnthropicException)
        {
            throw BadAnswer();
        }
    }

    private static string? StopReasonOf(Message message)
    {
        try
        {
            return message.StopReason?.Raw();
        }
        catch (AnthropicException)
        {
            return null;
        }
    }

    private static AssistantException BadAnswer() => new(AssistantError.BadAnswer, Say(
        "Claudes svar kunne ikke læses. Prøv igen om lidt.",
        "Claude's answer could not be read. Try again in a moment."));

    /// <summary>The saved key first.</summary>
    private string? Key()
    {
        if (_keys.Read() is { Length: > 0 } saved)
        {
            return saved;
        }

        var fromEnvironment = _keyFromEnvironmentToo ? _environmentKey()?.Trim() : null;
        return string.IsNullOrEmpty(fromEnvironment) ? null : fromEnvironment;
    }

    /// <summary>The settings file can be old or edited by hand, so only the models the program knows are used.</summary>
    private string Model()
    {
        var chosen = _settings().AiModel;
        return AiModels.All.Any(model => model.Id == chosen) ? chosen : AiModels.Default;
    }

    private static List<string> Words(IEnumerable<string?>? words, int maxLength) =>
        [.. (words ?? []).Select(word => Prompts.Line(word, maxLength)).Where(word => word.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private sealed record InterpretationAnswer(
        List<List<string?>?>? Groups, List<string?>? Kinds, List<string?>? Extensions, string? From, string? To, string? Folder, string? Sort);

    private sealed record RankAnswer(List<int>? Order, int? Best, string? Explanation);

    private sealed record TidyAnswer(List<TidyAnswerFolder?>? Folders, string? Summary);

    private sealed record TidyAnswerFolder(string? Name, string? Reason, List<int>? Files);
}
