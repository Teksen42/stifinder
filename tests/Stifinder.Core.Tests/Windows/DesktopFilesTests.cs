using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Names, moves and the rules around the Recycle Bin. The bin itself is never used here.</summary>
public sealed class DesktopFilesTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeEngine _engine = new();
    private readonly Dictionary<string, string> _unsafe = new(StringComparer.OrdinalIgnoreCase);
    private readonly DesktopFiles _files;

    public DesktopFilesTests() => _files = new DesktopFiles(_engine, paths => paths.Select(path => _unsafe.GetValueOrDefault(path)).FirstOrDefault(reason => reason is not null));

    public void Dispose() => _temp.Dispose();

    // Rename

    [Fact]
    public void Rename_gives_the_new_path_and_keeps_the_content()
    {
        var file = _temp.Write("gammel.txt", "indhold");

        var renamed = _files.Rename(file, "Ny æøå.txt");

        Assert.Equal(_temp.Combine("Ny æøå.txt"), renamed);
        Assert.Equal("indhold", File.ReadAllText(renamed));
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Rename_works_for_folders()
    {
        _temp.Write(@"gammel\a.txt");

        var renamed = _files.Rename(_temp.Combine("gammel") + @"\", "ny");

        Assert.Equal(_temp.Combine("ny"), renamed);
        Assert.True(File.Exists(Path.Combine(renamed, "a.txt")));
    }

    [Fact]
    public void Rename_can_change_only_upper_and_lower_case()
    {
        var file = _temp.Write("rapport.TXT");
        _temp.Write(@"mappe\a.txt");

        Assert.Equal("Rapport.txt", Path.GetFileName(_files.Rename(file, "Rapport.txt")));
        _files.Rename(_temp.Combine("mappe"), "MAPPE");

        Assert.Equal(["MAPPE", "Rapport.txt"], Names(_temp.Path));
    }

    [Fact]
    public void Rename_to_the_same_name_does_nothing()
    {
        var file = _temp.Write("a.txt");

        Assert.Equal(file, _files.Rename(file, "a.txt"));
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData("optaget.txt")]
    [InlineData("OPTAGET.txt")]
    [InlineData("mappe")]
    public void Rename_never_takes_a_name_in_use(string name)
    {
        var file = _temp.Write("a.txt", "min");
        _temp.Write("optaget.txt", "en andens");
        _temp.Write(@"mappe\b.txt");

        var error = Assert.Throws<IOException>(() => _files.Rename(file, name));

        Assert.Equal($"Der findes allerede noget med navnet \"{name}\" i mappen.", error.Message);
        Assert.Equal("min", File.ReadAllText(file));
        Assert.Equal("en andens", File.ReadAllText(_temp.Combine("optaget.txt")));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData(@"..\a")]
    [InlineData("hvad?")]
    [InlineData("a:b")]
    [InlineData("a\tb")]
    [InlineData("a\0b")]
    public void Rename_refuses_characters_windows_does_not_allow(string name)
    {
        var file = _temp.Write("a.txt");

        var error = Assert.Throws<IOException>(() => _files.Rename(file, name));

        Assert.Equal("Et navn må ikke indeholde \\ / : * ? \" < > | eller usynlige tegn.", error.Message);
        Assert.Equal(["a.txt"], Names(_temp.Path));
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("nul.txt")]
    [InlineData("Com1")]
    [InlineData("LPT9.tar.gz")]
    [InlineData("COM².log")]
    [InlineData("aux .txt")]
    public void Rename_refuses_names_windows_uses_itself(string name)
    {
        var file = _temp.Write("a.txt");

        var error = Assert.Throws<IOException>(() => _files.Rename(file, name));

        Assert.EndsWith("er et navn, Windows bruger selv. Vælg et andet.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Console.txt")]
    [InlineData("COM10")]
    [InlineData(".gitignore")]
    [InlineData("a.b.c")]
    public void Rename_allows_names_that_only_look_forbidden(string name)
    {
        Assert.Equal(name, Path.GetFileName(_files.Rename(_temp.Write("a.txt"), name)));
    }

    /// <summary>Windows drops dots and spaces at the end, and Explorer does the same with spaces in front.</summary>
    [Fact]
    public void Rename_trims_what_windows_would_drop()
    {
        var file = _temp.Write("a.txt");

        var renamed = _files.Rename(file, "  navn uden hale . . ");

        Assert.Equal(_temp.Combine("navn uden hale"), renamed);
        Assert.Equal(["navn uden hale"], Names(_temp.Path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    [InlineData("..")]
    public void Rename_needs_a_name(string name)
    {
        Assert.Equal("Skriv et navn.", Assert.Throws<IOException>(() => _files.Rename(_temp.Write("a.txt"), name)).Message);
    }

    [Fact]
    public void Rename_refuses_a_name_that_is_too_long()
    {
        var file = _temp.Write("a.txt");

        Assert.Equal(new string('a', 255), Path.GetFileName(_files.Rename(file, new string('a', 255))));
        var error = Assert.Throws<IOException>(() => _files.Rename(_temp.Combine(new string('a', 255)), new string('b', 256)));
        Assert.Equal("Navnet er for langt. Det må højst fylde 255 tegn.", error.Message);
    }

    [Fact]
    public void Rename_explains_a_file_that_is_gone_or_open()
    {
        var gone = Assert.ThrowsAny<IOException>(() => _files.Rename(_temp.Combine("væk.txt"), "b.txt"));
        Assert.Equal("\"væk.txt\" findes ikke længere.", gone.Message);

        var file = _temp.Write("åben.txt");
        using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        var locked = Assert.Throws<IOException>(() => _files.Rename(file, "b.txt"));
        Assert.Equal("\"åben.txt\" er åben i et andet program. Luk den, og prøv igen.", locked.Message);
    }

    /// <summary>The tidying reads the number to say why a file was left, so it must be Windows' own and not a general one.</summary>
    [Fact]
    public void An_error_keeps_the_number_windows_gave()
    {
        var file = _temp.Write("a.txt");
        _temp.Write("optaget.txt");
        Directory.CreateDirectory(_temp.Combine("mål"));

        Assert.Equal(unchecked((int)0x800700B7), Assert.ThrowsAny<IOException>(() => _files.Move(file, _temp.Combine("optaget.txt"))).HResult);
        Assert.Equal(unchecked((int)0x80070002), Assert.ThrowsAny<IOException>(() => _files.Move(_temp.Combine("væk.txt"), _temp.Combine("b.txt"))).HResult);
        using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(unchecked((int)0x80070020), Assert.ThrowsAny<IOException>(() => _files.Move(file, _temp.Combine(@"mål\a.txt"))).HResult);
        Assert.Equal(unchecked((int)0x80070020), Assert.ThrowsAny<IOException>(() => _files.Rename(file, "b.txt")).HResult);
    }

    [Theory]
    [InlineData(0x80270027, "\"a.txt\" er åben i et andet program. Luk den, og prøv igen.")]
    [InlineData(0x80270022, "Windows giver ikke lov til at ændre \"a.txt\". Den er beskyttet, eller noget i den er åbent i et andet program.")]
    [InlineData(0x80270032, "Der er ikke plads på drevet.")]
    [InlineData(0x8027001E, "Stien til \"a.txt\" er for lang for Windows.")]
    [InlineData(0x80270020, "Windows meldte en fejl ved \"a.txt\". Se, om alt ligger, som det skal, og prøv igen.")] // Ends in 32 like "open", and is about something else.
    public void The_numbers_of_windows_own_copying_are_understood(uint code, string expected)
    {
        var error = new IOException("noget andet", unchecked((int)code));

        Assert.Equal(expected, FileErrors.Explain(error, @"C:\findes ikke\a.txt").Message);
    }

    // Create folder

    [Fact]
    public void A_new_folder_gets_the_first_free_name()
    {
        Assert.Equal(_temp.Combine("Ny mappe"), _files.CreateFolder(_temp.Path));
        Assert.Equal(_temp.Combine("Ny mappe (2)"), _files.CreateFolder(_temp.Path));
        _temp.Write("Ny mappe (3)");
        Assert.Equal(_temp.Combine("Ny mappe (4)"), _files.CreateFolder(_temp.Path));
        Assert.Equal(_temp.Combine("Skole"), _files.CreateFolder(_temp.Path, " Skole. "));
        Assert.True(Directory.Exists(_temp.Combine("Skole")));
    }

    [Fact]
    public void A_new_folder_follows_the_same_rules_for_names()
    {
        Assert.Throws<IOException>(() => _files.CreateFolder(_temp.Path, "a?"));
        Assert.Throws<IOException>(() => _files.CreateFolder(_temp.Path, "nul"));
        Assert.ThrowsAny<IOException>(() => _files.CreateFolder(_temp.Combine("findes ikke")));
        Assert.Empty(Names(_temp.Path));
    }

    // Move

    [Fact]
    public void Move_moves_files_and_folders()
    {
        var file = _temp.Write("a.txt", "a");
        _temp.Write(@"mappe\dyb\b.txt", "b");
        Directory.CreateDirectory(_temp.Combine("mål"));

        _files.Move(file, _temp.Combine(@"mål\a.txt"));
        _files.Move(_temp.Combine("mappe"), _temp.Combine(@"mål\mappe"));

        Assert.Equal("a", File.ReadAllText(_temp.Combine(@"mål\a.txt")));
        Assert.Equal("b", File.ReadAllText(_temp.Combine(@"mål\mappe\dyb\b.txt")));
        Assert.Equal(["mål"], Names(_temp.Path));
    }

    [Fact]
    public void Move_never_overwrites()
    {
        var file = _temp.Write("a.txt", "ny");
        var taken = _temp.Write(@"mål\a.txt", "gammel");
        _temp.Write(@"mappe\b.txt");
        Directory.CreateDirectory(_temp.Combine(@"mål\mappe"));

        Assert.Throws<IOException>(() => _files.Move(file, taken));
        Assert.Throws<IOException>(() => _files.Move(_temp.Combine("mappe"), _temp.Combine(@"mål\mappe")));
        Assert.Throws<IOException>(() => _files.Move(file, _temp.Combine(@"mål\mappe")));

        Assert.Equal("ny", File.ReadAllText(file));
        Assert.Equal("gammel", File.ReadAllText(taken));
        Assert.True(File.Exists(_temp.Combine(@"mappe\b.txt")));
    }

    [Fact]
    public void Move_explains_what_went_wrong_in_danish()
    {
        _temp.Write(@"mappe\b.txt");
        var file = _temp.Write("a.txt");

        Assert.Equal("\"væk.txt\" findes ikke længere.", Message(() => _files.Move(_temp.Combine("væk.txt"), _temp.Combine("b.txt"))));
        Assert.Equal("Mappen \"findes ikke\" findes ikke længere.", Message(() => _files.Move(file, _temp.Combine(@"findes ikke\a.txt"))));
        Assert.Equal("Mappen \"mappe\" kan ikke flyttes ind i sig selv.", Message(() => _files.Move(_temp.Combine("mappe"), _temp.Combine(@"mappe\under"))));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Long_paths_work()
    {
        var deep = _temp.Path;
        while (deep.Length < 320)
        {
            deep = Path.Combine(deep, new string('m', 60));
        }

        Directory.CreateDirectory(deep);
        var file = _temp.Write("a.txt", "langt nede");

        _files.Move(file, Path.Combine(deep, "a.txt"));
        var renamed = _files.Rename(Path.Combine(deep, "a.txt"), "b.txt");
        var folder = _files.CreateFolder(deep);

        Assert.Equal("langt nede", File.ReadAllText(renamed));
        Assert.True(Directory.Exists(folder));
    }

    // Recycle

    [Fact]
    public void Recycle_hands_one_silent_job_to_windows()
    {
        var file = _temp.Write("a.txt");

        _files.Recycle(file);

        var request = Assert.Single(_engine.Requests);
        Assert.Equal(FileOperation.Recycle, request.Operation);
        Assert.Equal([file], request.Paths);
        Assert.True(request.Silent);
    }

    [Fact]
    public void Recycle_does_not_even_ask_windows_when_the_file_would_be_deleted_for_good()
    {
        var file = _temp.Write("a.txt");
        _unsafe[file] = "\"a.txt\" ligger på et netværksdrev, og der er ingen papirkurv.";

        Assert.Equal("\"a.txt\" ligger på et netværksdrev, og der er ingen papirkurv.", Message(() => _files.Recycle(file)));

        Assert.Empty(_engine.Requests);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Recycle_throws_when_windows_stopped_and_left_the_file()
    {
        var file = _temp.Write("a.txt");
        _engine.Leaves = true;

        Assert.Equal("\"a.txt\" kunne ikke lægges i papirkurven, så den er ikke rørt.", Message(() => _files.Recycle(file)));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Recycle_gives_windows_reason_when_there_is_one()
    {
        var file = _temp.Write("a.txt");
        _engine.Leaves = true;
        _engine.Reason = FileErrors.Explain(new IOException("", unchecked((int)0x80070020)), file);

        Assert.Equal("\"a.txt\" er åben i et andet program. Luk den, og prøv igen.", Message(() => _files.Recycle(file)));
        Assert.Equal("\"a.txt\" er åben i et andet program. Luk den, og prøv igen.", Message(() => _files.RecycleAll([file], 0)));
    }

    /// <summary>Should never happen. If it does, the user must hear it and not be told that all is well.</summary>
    [Fact]
    public void Recycle_says_so_when_the_file_is_gone_but_not_known_to_be_in_the_bin()
    {
        var file = _temp.Write("a.txt");
        _engine.Unconfirmed = true;

        Assert.Equal("\"a.txt\" er væk, men Windows bekræftede ikke, at den ligger i papirkurven. Kig efter den der.", Message(() => _files.Recycle(file)));
    }

    [Fact]
    public void Recycle_explains_a_file_that_is_gone()
    {
        Assert.Equal("\"væk.txt\" findes ikke længere.", Message(() => _files.Recycle(_temp.Combine("væk.txt"))));
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public void Recycling_by_hand_lets_windows_show_its_window()
    {
        var first = _temp.Write("a.txt");
        var second = _temp.Write("b.txt");

        _files.RecycleAll([first, second, first], 42);

        var request = Assert.Single(_engine.Requests);
        Assert.Equal([first, second], request.Paths);
        Assert.Equal(42, request.Owner);
        Assert.False(request.Silent);
    }

    [Fact]
    public void Recycling_by_hand_is_all_or_nothing_when_something_would_be_deleted_for_good()
    {
        var first = _temp.Write("a.txt");
        var second = _temp.Write("b.txt");
        _unsafe[second] = "\"b.txt\" er for stor til papirkurven.";

        Assert.Equal("\"b.txt\" er for stor til papirkurven.", Message(() => _files.RecycleAll([first, second], 0)));

        Assert.Empty(_engine.Requests);
        Assert.True(File.Exists(first));
    }

    [Fact]
    public void Recycling_by_hand_is_quiet_when_the_user_cancels()
    {
        var file = _temp.Write("a.txt");
        _engine.Leaves = true;
        _engine.Cancelled = true;

        _files.RecycleAll([file], 0);

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Recycling_nothing_does_nothing()
    {
        _files.RecycleAll([], 0);

        Assert.Empty(_engine.Requests);
    }

    // Copy and move by hand

    [Fact]
    public void Copy_and_move_by_hand_are_windows_own()
    {
        var file = _temp.Write("a.txt");
        Directory.CreateDirectory(_temp.Combine("mål"));

        _files.CopyInto([file], _temp.Combine("mål"), 7);
        _files.MoveInto([file], _temp.Combine("mål"), 7);

        Assert.Equal([FileOperation.Copy, FileOperation.Move], _engine.Requests.Select(request => request.Operation));
        Assert.All(_engine.Requests, request =>
        {
            Assert.Equal(_temp.Combine("mål"), request.TargetFolder);
            Assert.Equal(7, request.Owner);
            Assert.False(request.Silent);
            Assert.False(request.KeepBoth);
        });
    }

    /// <summary>Copy and paste in the same folder makes "a - Kopi.txt" instead of asking about replacing it with itself.</summary>
    [Fact]
    public void Copying_into_the_same_folder_makes_a_copy_with_a_name_of_its_own()
    {
        var here = _temp.Write("a.txt");
        var elsewhere = _temp.Write(@"under\b.txt");

        _files.CopyInto([here, elsewhere], _temp.Path, 0);

        Assert.Equal(2, _engine.Requests.Count);
        Assert.Equal([here], _engine.Requests.Single(request => request.KeepBoth).Paths);
        Assert.Equal([elsewhere], _engine.Requests.Single(request => !request.KeepBoth).Paths);
    }

    [Fact]
    public void Moving_into_the_same_folder_does_nothing()
    {
        _files.MoveInto([_temp.Write("a.txt")], _temp.Path + @"\", 0);

        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public void A_folder_cannot_be_put_into_itself()
    {
        _temp.Write(@"mappe\under\a.txt");
        _temp.Write(@"mappe2\a.txt");
        var folder = _temp.Combine("mappe");

        Assert.Equal("Mappen \"mappe\" kan ikke flyttes ind i sig selv.", Message(() => _files.MoveInto([folder], _temp.Combine(@"mappe\under"), 0)));
        Assert.Equal("Mappen \"mappe\" kan ikke kopieres ind i sig selv.", Message(() => _files.CopyInto([folder], folder, 0)));
        Assert.Empty(_engine.Requests);

        _files.MoveInto([folder], _temp.Combine("mappe2"), 0);
        Assert.Single(_engine.Requests);
    }

    [Fact]
    public void A_target_or_source_that_is_gone_is_explained()
    {
        var file = _temp.Write("a.txt");

        Assert.Equal("Mappen \"væk\" findes ikke længere.", Message(() => _files.CopyInto([file], _temp.Combine("væk"), 0)));
        Assert.Equal("\"væk.txt\" findes ikke længere.", Message(() => _files.CopyInto([_temp.Combine("væk.txt")], _temp.Path, 0)));
        Assert.Empty(_engine.Requests);
    }

    /// <summary>
    /// Windows drops a dot or a space at the end of a name without a word, so "brev.pdf." is read as "brev.pdf". Such a
    /// file can come from a zip file, a Mac or Linux. What the user chose must never turn into the file beside it.
    /// </summary>
    [Theory]
    [InlineData("brev.pdf.")]
    [InlineData("brev.pdf ")]
    [InlineData("brev.pdf. .")]
    public void A_name_windows_reads_as_the_file_beside_it_is_never_touched(string odd)
    {
        var real = _temp.Write("brev.pdf", "det rigtige");
        var chosen = _temp.Combine(odd);
        File.WriteAllText(@"\\?\" + chosen, "det med det sære navn");
        Directory.CreateDirectory(_temp.Combine("mål"));

        Assert.Contains("punktum eller et mellemrum", Message(() => _files.Recycle(chosen)), StringComparison.Ordinal);
        Assert.ThrowsAny<IOException>(() => _files.RecycleAll([_temp.Write("andet.txt"), chosen], 0));
        Assert.ThrowsAny<IOException>(() => _files.Rename(chosen, "nyt navn.pdf"));
        Assert.ThrowsAny<IOException>(() => _files.Move(chosen, _temp.Combine(@"mål\brev.pdf")));
        Assert.ThrowsAny<IOException>(() => _files.MoveInto([chosen], _temp.Combine("mål"), 0));
        Assert.ThrowsAny<IOException>(() => _files.CopyInto([chosen], _temp.Combine("mål"), 0));

        Assert.Empty(_engine.Requests);
        Assert.Equal("det rigtige", File.ReadAllText(real));
        Assert.Equal("det med det sære navn", File.ReadAllText(@"\\?\" + chosen));
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Combine("mål")));
        File.Delete(@"\\?\" + chosen);
    }

    [Fact]
    public void A_folder_on_the_way_with_such_a_name_is_not_followed_either()
    {
        var real = _temp.Write(@"mappe\a.txt", "den rigtige");
        Directory.CreateDirectory(@"\\?\" + _temp.Combine("mappe."));
        File.WriteAllText(@"\\?\" + _temp.Combine(@"mappe.\a.txt"), "den anden");

        Assert.ThrowsAny<IOException>(() => _files.Recycle(_temp.Combine(@"mappe.\a.txt")));
        Assert.ThrowsAny<IOException>(() => _files.Rename(_temp.Combine(@"mappe.\a.txt"), "b.txt"));

        Assert.Empty(_engine.Requests);
        Assert.Equal("den rigtige", File.ReadAllText(real));
        Directory.Delete(@"\\?\" + _temp.Combine("mappe."), recursive: true);
    }

    [Fact]
    public void Dots_that_only_say_where_to_go_are_still_fine()
    {
        var file = _temp.Write(@"mappe\a.txt", "a");

        var renamed = _files.Rename(_temp.Combine(@"mappe\.\..\mappe\a.txt"), "b.txt");

        Assert.Equal(_temp.Combine(@"mappe\b.txt"), renamed);
        Assert.False(File.Exists(file));
    }

    private static string Message(Action action) => Assert.ThrowsAny<IOException>(action).Message;

    private static string[] Names(string folder) =>
        [.. Directory.GetFileSystemEntries(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private sealed class FakeEngine : IFileOperationEngine
    {
        public List<FileOperationRequest> Requests { get; } = [];

        public bool Leaves { get; set; }

        public bool Unconfirmed { get; set; }

        public bool Cancelled { get; set; }

        public IOException? Reason { get; set; }

        public FileOperationResult Run(FileOperationRequest request)
        {
            Requests.Add(request);
            if (request.Operation == FileOperation.Recycle && !Leaves)
            {
                foreach (var path in request.Paths)
                {
                    File.Delete(path);
                }
            }

            return new(Cancelled, Leaves || Unconfirmed ? [] : request.Paths, Reason);
        }
    }
}
