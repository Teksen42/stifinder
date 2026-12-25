using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Stifinder.App.Platform;

namespace Stifinder.App.Shell;

/// <summary>The program runs once. A second start sends its arguments to the first one and ends.</summary>
internal sealed partial class SingleInstance : IDisposable
{
    private const int MaxMessage = 64 * 1024;
    private readonly Mutex _mutex;
    private readonly string _pipe;
    private readonly CancellationTokenSource _stop = new();

    private SingleInstance(Mutex mutex, string pipe)
    {
        _mutex = mutex;
        _pipe = pipe;
    }

    /// <summary>Arguments from a second start. Raised on a background thread.</summary>
    public event EventHandler<IReadOnlyList<string>>? Received;

    /// <param name="name">The demo has a name of its own, so it can run next to the real one.</param>
    /// <returns>Null when the program is already running.</returns>
    public static SingleInstance? TryBecomeFirst(string name)
    {
        var mutex = new Mutex(initiallyOwned: true, $@"Local\{name}", out var isFirst);
        if (!isFirst)
        {
            mutex.Dispose();
            return null;
        }

        return new SingleInstance(mutex, PipeName(name));
    }

    public static bool HandOver(string name, IReadOnlyList<string> arguments)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName(name), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(10_000); // the first one may still be on its way up
            if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var processId))
            {
                ForegroundWindow.AllowFor(processId);
            }

            pipe.Write(JsonSerializer.SerializeToUtf8Bytes(arguments));
            pipe.Flush();
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The pipe is there when this returns, so a second start right after it finds it, however busy the computer is.</summary>
    public void Listen()
    {
        NamedPipeServerStream? first = null;
        try
        {
            first = OpenPipe();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Besked fra en ny start", e);
        }

        _ = Task.Run(() => ListenAsync(first));
    }

    private NamedPipeServerStream OpenPipe() =>
        new(_pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);

    public void Dispose()
    {
        _stop.Cancel();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
        _stop.Dispose();
    }

    private async Task ListenAsync(NamedPipeServerStream? first)
    {
        var token = _stop.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = first ?? OpenPipe();
                first = null;
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                var message = new byte[MaxMessage];
                var length = await pipe.ReadAtLeastAsync(message, MaxMessage, throwOnEndOfStream: false, limit.Token).ConfigureAwait(false);
                Received?.Invoke(this, Arguments(message.AsSpan(0, length)));
            }
            catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or UnauthorizedAccessException)
            {
                if (!token.IsCancellationRequested)
                {
                    Log.Error("Besked fra en ny start", e);
                    await Task.Delay(500, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>What a second start sent. Anything else than a list of texts is not from us and is read as no arguments.</summary>
    internal static IReadOnlyList<string> Arguments(ReadOnlySpan<byte> message) =>
        JsonSerializer.Deserialize<string?[]>(message) is { } arguments && Array.TrueForAll(arguments, argument => argument is not null)
            ? [.. arguments.OfType<string>()]
            : [];

    internal static string PipeName(string name) => $"{name}-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafeHandle pipe, out uint processId);
}
