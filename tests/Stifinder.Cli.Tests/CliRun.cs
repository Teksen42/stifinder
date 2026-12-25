using ModelContextProtocol.Protocol;
using Stifinder.Cli.Commands;

namespace Stifinder.Cli.Tests;

/// <summary>Runs one command in the test process and keeps what it wrote.</summary>
internal sealed class CliRun
{
    /// <summary>25 December 2026 at 12 in Denmark.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 25, 11, 0, 0, TimeSpan.Zero);

    private CliRun(int code, string output, string error) => (Code, Out, Error) = (code, output, error);

    public int Code { get; }

    public string Out { get; }

    public string Error { get; }

    public static Task<CliRun> Of(ICliServices services, params string[] arguments) => new Setup(services).Run(arguments);

    internal sealed class Setup(ICliServices services)
    {
        public string Typed { get; init; } = "";

        public bool InputIsTyped { get; init; } = true;

        public string? DataFolder { get; init; }

        public Func<ITransport> Transport { get; init; } = () => throw new InvalidOperationException("The test has no transport.");

        /// <summary>The data folders the command asked for, in order.</summary>
        public List<string?> Opened { get; } = [];

        public Func<string?, ICliServices>? Open { get; init; }

        public CancellationToken Stop { get; init; } = TestContext.Current.CancellationToken;

        public async Task<CliRun> Run(params string[] arguments)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            var environment = new CliEnvironment(
                new CliIo(new StringReader(Typed), output, error, InputIsTyped, ErrorIsScreen: false),
                folder =>
                {
                    Opened.Add(folder);
                    return Open?.Invoke(folder) ?? services;
                },
                TimeProvider.System,
                Transport,
                DataFolder);
            var code = await CliApp.RunAsync(arguments, environment, Stop);
            return new(code, output.ToString(), error.ToString());
        }
    }
}
