using System.Text.RegularExpressions;

namespace Stifinder.Core.Tests.Windows;

/// <summary>
/// The installer only removes what it put there itself. The folder can hold anything else, also things that look like
/// ours. Everything here happens in a temporary folder.
/// </summary>
public sealed class InstallerFilesTests : IClassFixture<InstallerFunctions>, IDisposable
{
    private const string List = "stifinder-filer.txt";

    // The two versions share one file, and each has one the other does not have.
    private static readonly Dictionary<string, string> Version1 = new()
    {
        ["Stifinder.exe"] = "program 1",
        ["Stifinder.dll"] = "kode 1",
        ["ens.dll"] = "ens",
        ["kun-gammel.dll"] = "1",
        [@"da\tekst.dll"] = "tekst 1",
        [@"kun-gammel\x.dll"] = "x",
    };

    private static readonly Dictionary<string, string> Version2 = new()
    {
        ["Stifinder.exe"] = "program 2",
        ["Stifinder.dll"] = "kode 2",
        ["ens.dll"] = "ens",
        [@"da\tekst.dll"] = "tekst 2",
        [@"runtimes\win\ny.dll"] = "ny",
    };

    private readonly TempFolder _temp = new();
    private readonly string _target;
    private readonly InstallerFunctions _functions;

    public InstallerFilesTests(InstallerFunctions functions)
    {
        _functions = functions;
        _target = _temp.Combine("Værktøj [1] & Co");
    }

    public void Dispose() => _temp.Dispose();

    /// <summary>The case that was found: a thesis beside the program was gone after an update.</summary>
    [Fact]
    public async Task An_update_keeps_everything_the_user_has_put_in_the_folder()
    {
        await Install(Version1);
        Put("mit speciale.docx", "to års arbejde");
        Put(@"noter\a.txt", "mine");
        Put(@"da\min.txt", "også min");
        Directory.CreateDirectory(Path.Combine(_target, "tom mappe"));

        var output = await Install(Version2);

        AssertVersion(Version2, ("mit speciale.docx", "to års arbejde"), (@"noter\a.txt", "mine"), (@"da\min.txt", "også min"));
        Assert.True(Directory.Exists(Path.Combine(_target, "tom mappe")));
        Assert.False(Directory.Exists(Path.Combine(_target, "kun-gammel")));
        Assert.Contains("mit speciale.docx", output, StringComparison.Ordinal);
        Assert.Contains(@"noter\a.txt", output, StringComparison.Ordinal);
        Assert.Equal([_target], Directory.GetDirectories(_temp.Path));
    }

    [Fact]
    public async Task Uninstalling_removes_our_files_and_nothing_else()
    {
        await Install(Version1);
        Put("mit speciale.docx", "to års arbejde");
        Put(@"da\min.txt", "min");
        Put("Stifinder.dll", "rettet af brugeren");

        var output = await Uninstall();

        Assert.Equal(["Stifinder.dll", @"da\min.txt", "mit speciale.docx"], Files().Keys.Order(StringComparer.Ordinal));
        Assert.Contains("mit speciale.docx", output, StringComparison.Ordinal);
        Assert.Contains("Stifinder.dll", output, StringComparison.Ordinal);
        Assert.Contains(_target, output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uninstalling_leaves_no_folder_when_there_was_only_the_program()
    {
        await Install(Version1);

        await Uninstall();

        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Theory]
    [InlineData("installer.ps1")]
    [InlineData("afinstaller.ps1")]
    public async Task The_program_alone_does_not_prove_that_the_folder_is_ours(string script)
    {
        Put("Stifinder.exe", "noget");
        Put("mit speciale.docx", "to års arbejde");

        var (code, output) = await InstallerScript.Run(script, "-Proev", "-Maalmappe", _target);

        Assert.Equal(1, code);
        Assert.Contains("ikke Stifinders filliste", output, StringComparison.Ordinal);
        Assert.Contains("ikke rørt", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removing_the_program_refuses_a_folder_that_is_not_ours()
    {
        Put("Stifinder.exe", "noget");
        Put("mit speciale.docx", "to års arbejde");

        var (code, output) = await _functions.Run($"Remove-Program {Target}");

        Assert.Equal(1, code);
        Assert.Contains("ikke Stifinders filliste", output, StringComparison.Ordinal);
        Assert.Equal(["Stifinder.exe", "mit speciale.docx"], Files().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_update_itself_refuses_a_folder_that_is_not_ours()
    {
        Put("Stifinder.exe", "noget");
        Put("mit speciale.docx", "to års arbejde");
        Write(_target + ".ny", Version2);

        var (code, _) = await Switch();

        Assert.Equal(1, code);
        Assert.Equal(["Stifinder.exe", "mit speciale.docx"], Files().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Foreign_folders_with_the_names_we_would_use_are_left_alone()
    {
        await Install(Version1);
        _temp.Write(Path.GetFileName(_target) + @".gammel\noter.txt", "mine");
        _temp.Write(Path.GetFileName(_target) + @".ny-2\noter.txt", "mine");

        var (code, output) = await _functions.Run($"Repair-Installation {Target}; New-EgenMappe ({Target} + '.gammel')");
        await Install(Version2);

        Assert.Equal(0, code);
        Assert.EndsWith(".gammel-2", output.Trim(), StringComparison.Ordinal);
        AssertVersion(Version2);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_target + ".gammel", "noter.txt")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_target + ".ny-2", "noter.txt")));
    }

    [Fact]
    public async Task A_junction_the_user_has_made_is_not_followed()
    {
        await Install(Version1);
        var picture = _temp.Write(@"billeder\ferie.jpg", "ferie");
        Junction.Create(Path.Combine(_target, "genvej"), _temp.Combine("billeder"));

        await Install(Version2);
        await Uninstall();

        Assert.Equal("ferie", File.ReadAllText(picture));
        Assert.True(Directory.Exists(Path.Combine(_target, "genvej")));
    }

    /// <summary>The same file on the other side of a junction has the right path and content, and still is not ours.</summary>
    [Fact]
    public async Task One_of_our_folders_replaced_by_a_junction_is_not_followed()
    {
        await Install(Version1);
        var outside = _temp.Write(@"andet sted\tekst.dll", "tekst 1");
        Directory.Delete(Path.Combine(_target, "da"), recursive: true);
        Junction.Create(Path.Combine(_target, "da"), _temp.Combine("andet sted"));

        Write(_target + ".ny", Version2);
        var (code, output) = await Switch();
        Assert.Equal(1, code);
        Assert.Contains(@"da\tekst.dll", output, StringComparison.Ordinal);
        Assert.Equal("program 1", Files()["Stifinder.exe"]);

        await Uninstall();
        Assert.Equal("tekst 1", File.ReadAllText(outside));
    }

    [Fact]
    public async Task A_file_of_ours_that_was_changed_is_kept_beside_the_new_one()
    {
        await Install(Version1);
        Put("Stifinder.dll", "rettet af brugeren");
        Put("kun-gammel.dll", "også rettet");

        var output = await Install(Version2);

        AssertVersion(Version2, ("Stifinder.dll.aendret", "rettet af brugeren"), ("kun-gammel.dll", "også rettet"));
        Assert.Contains("Stifinder.dll.aendret", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_of_the_users_where_the_new_version_needs_the_place_stops_the_update_before_it_starts()
    {
        await Install(Version1);
        Put(@"runtimes\win\ny.dll", "min egen");
        Write(_target + ".ny", Version2);

        var (code, output) = await Switch();

        Assert.Equal(1, code);
        Assert.Contains(@"runtimes\win\ny.dll", output, StringComparison.Ordinal);
        AssertVersion(Version1, (@"runtimes\win\ny.dll", "min egen"));
    }

    [Fact]
    public async Task Read_only_files_can_be_installed_updated_and_removed()
    {
        Write(_target + ".ny", Version1);
        File.SetAttributes(Path.Combine(_target + ".ny", "Stifinder.dll"), FileAttributes.ReadOnly);
        var (code, output) = await Switch();
        Assert.True(code == 0, output);

        await Install(Version2);
        await Uninstall();

        Assert.False(Directory.Exists(_target));
    }

    /// <summary>A virus scanner or another program can hold on to any of the files.</summary>
    [Theory]
    [InlineData("Stifinder.exe")]
    [InlineData(@"da\tekst.dll")]
    public async Task A_file_in_use_leaves_the_old_version_whole(string inUse)
    {
        await Install(Version1);
        Put("mit speciale.docx", "to års arbejde");
        Write(_target + ".ny", Version2);

        using (new FileStream(Path.Combine(_target, inUse), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var (code, output) = await Switch();
            Assert.Equal(1, code);
            Assert.Contains("stadig den gamle version, der ligger der. " + Path.GetFileName(inUse), output, StringComparison.Ordinal);
        }

        AssertVersion(Version1, ("mit speciale.docx", "to års arbejde"));
        await Install(Version2);
        AssertVersion(Version2, ("mit speciale.docx", "to års arbejde"));
    }

    /// <summary>
    /// The power goes at every single step in turn. The next run must find either the whole old version or the whole new
    /// one, and must be able to finish.
    /// </summary>
    [Fact]
    public async Task A_power_cut_at_any_step_can_be_repaired_by_the_next_run()
    {
        Write(_temp.Combine("v1"), Version1);
        Write(_temp.Combine("v2"), Version2);

        var (code, output) = await _functions.Run($$"""
            $global:Trin = 0; $global:Slut = [int]::MaxValue
            foreach ($navn in 'Move-Fil', 'Remove-Fil', 'Write-Filliste') {
                $rigtig = (Get-Item "function:$navn").ScriptBlock
                Set-Item "function:$navn" { if ((++$global:Trin) -ge $global:Slut) { throw 'strømmen gik' }; & $rigtig @args }.GetNewClosure()
            }
            function Vis([string]$Mappe) { (Get-ChildItem -LiteralPath $Mappe -Recurse -File | Where-Object Name -ne '{{List}}' | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($Mappe.Length) + '=' + [IO.File]::ReadAllText($_.FullName) }) -join ';' }
            $maal = {{Target}}
            function Ryd { Get-ChildItem -LiteralPath {{Quote("")}} -Directory | Where-Object Name -notin 'v1', 'v2' | Remove-Item -Recurse -Force }
            function Klar {
                Ryd
                Copy-Item -LiteralPath {{Quote("v1")}} -Destination "$maal.ny" -Recurse
                Switch-Mappe "$maal.ny" $maal *> $null
                [IO.File]::WriteAllText("$maal\Stifinder.dll", 'rettet'); [IO.File]::WriteAllText("$maal\speciale.docx", 'min')
                Copy-Item -LiteralPath {{Quote("v2")}} -Destination "$maal.ny" -Recurse
            }
            Klar; $gammel = Vis $maal
            Switch-Mappe "$maal.ny" $maal *> $null; $ny = Vis $maal
            $udfald = @{}
            for ($n = 1; $n -lt 100; $n++) {
                Klar
                $global:Trin = 0; $global:Slut = $n
                try { Switch-Mappe "$maal.ny" $maal *> $null } catch { }
                $naaede = $global:Trin -ge $n
                $global:Slut = [int]::MaxValue

                Repair-Installation $maal *> $null
                $nu = Vis $maal
                $hel = if ($nu -eq $gammel) { 'gammel' } elseif ($nu -eq $ny) { 'ny' } else { "TRIN $n er halvt: $nu" }
                $udfald[$hel] = 1 + $udfald[$hel]

                # What can be left is an empty folder, or the new version from before it got its list. Neither can be known as ours.
                $rester = @(Get-ChildItem -LiteralPath {{Quote("")}} -Directory | Where-Object { $_.Name -notin 'v1', 'v2', (Split-Path $maal -Leaf) -and $_.GetFileSystemInfos().Count -gt 0 })
                if ($rester.Count -gt 0 -and $n -gt 1) { $udfald["TRIN $n efterlod $($rester.Name)"] = 1 }
                if (-not $naaede) { break }
            }
            "gennemgået: $($n - 1)"
            $udfald.Keys | Sort-Object | ForEach-Object { "$_ : $($udfald[$_])" }
            """);

        Assert.True(code == 0, output);
        Assert.DoesNotContain("TRIN", output, StringComparison.Ordinal);
        Assert.Contains("gammel :", output, StringComparison.Ordinal);
        Assert.Contains("ny :", output, StringComparison.Ordinal);
    }

    /// <summary>Ctrl+C runs no catch block, so the old version must also be put back without one.</summary>
    [Fact]
    public async Task Ctrl_c_in_the_middle_puts_the_old_version_back()
    {
        await Install(Version1);
        Write(_target + ".ny", Version2);

        var (code, output) = await _functions.Run($$"""
            $skal = [PowerShell]::Create()
            [void]$skal.AddScript(@'
                . {{InstallerScript.Quote(Path.Combine(InstallerScript.Root, "installer", "faelles.ps1"))}}
                $global:Rigtig = ${function:Move-Fil}; $global:Trin = 0
                function Move-Fil { if ((++$global:Trin) -eq 6) { [IO.File]::WriteAllText({{Quote("midtvejs")}}, ''); Start-Sleep -Seconds 20 }; & $global:Rigtig @args }
                Switch-Mappe {{InstallerScript.Quote(_target + ".ny")}} {{Target}}
            '@)
            [void]$skal.BeginInvoke()
            $frist = (Get-Date).AddSeconds(15)
            while (-not [IO.File]::Exists({{Quote("midtvejs")}}) -and (Get-Date) -lt $frist) { Start-Sleep -Milliseconds 50 }
            "midtvejs: $([IO.File]::Exists({{Quote("midtvejs")}})), exe væk: $(-not (Test-Path -LiteralPath (Join-Path {{Target}} 'Stifinder.exe')))"
            $skal.Stop()
            """);

        Assert.True(code == 0, output);
        Assert.Contains("midtvejs: True, exe væk: True", output, StringComparison.Ordinal);
        AssertVersion(Version1);
    }

    [Fact]
    public async Task A_changed_file_that_has_no_place_to_go_back_to_stays_where_it_is()
    {
        await Install(Version1);
        Junction.Create(Path.Combine(_target, "link"), Directory.CreateDirectory(_temp.Combine("andet sted")).FullName);
        var waiting = _temp.Write(Path.GetFileName(_target) + @".gammel\link\min.dll", "rettet");
        _temp.Write(Path.GetFileName(_target) + @".gammel\" + List, $"# Stifinder filliste 1\r\naendret|{Fingerprint("rettet")}|link\\min.dll\r\n");

        var (code, output) = await _functions.Run($"Repair-Installation {Target}");

        Assert.True(code == 0, output);
        Assert.Equal("rettet", File.ReadAllText(waiting));
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Combine("andet sted")));
    }

    [Theory]
    [InlineData(@"..\udenfor.txt")]
    [InlineData(@"da\..\..\udenfor.txt")]
    [InlineData(@"C:\udenfor.txt")]
    [InlineData(@"\udenfor.txt")]
    [InlineData(@"\\server\del\udenfor.txt")]
    [InlineData(@"Stifinder.exe:skjult")]
    [InlineData(@"D:udenfor.txt")]
    [InlineData(@".. \udenfor.txt")] // Windows drops a dot or a space at the end of a name, so these are other names than they look like.
    [InlineData(@"da.\udenfor.txt")]
    [InlineData(@"Stifinder.exe.")]
    [InlineData(@"Stifinder.exe ")]
    [InlineData(@"...")]
    public async Task A_list_that_points_out_of_the_folder_is_not_ours(string path)
    {
        await Install(Version1);
        var outside = _temp.Write("udenfor.txt", "min");
        File.AppendAllText(Path.Combine(_target, List), $"fil|{Fingerprint("min")}|{path}\r\n");

        var (code, _) = await _functions.Run($"Remove-VoresFiler {Target}");

        Assert.Equal(1, code);
        Assert.True(File.Exists(outside));
        Assert.Equal(Version1.Count, Files().Count);
    }

    [Fact]
    public async Task Only_the_files_the_program_makes_are_removed_from_the_data_folder()
    {
        string[] ours = ["indeks.db", "indeks.db-wal", "indstillinger.json", "noegle.bin", "vindue.json", "log.txt.gammel", @"oprydninger\2026-12-25.jsonl"];
        string[] others = ["speciale.docx", @"oprydninger\noter.txt", @"mappe\indeks.db"];
        foreach (var file in ours.Concat(others))
        {
            Put(file, "x");
        }

        var (code, output) = await _functions.Run($"Remove-Data {Target}");

        Assert.True(code == 0, output);
        Assert.Equal(others.Order(StringComparer.Ordinal), Files().Keys.Order(StringComparer.Ordinal));
        Assert.Contains("speciale.docx", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_in_the_data_folder_is_not_followed()
    {
        Put("indstillinger.json", "{}");
        var outside = _temp.Write(@"andet sted\dagbog.jsonl", "min");
        Junction.Create(Path.Combine(_target, "oprydninger"), _temp.Combine("andet sted"));

        var (code, output) = await _functions.Run($"Remove-Data {Target}");

        Assert.True(code == 0, output);
        Assert.Equal("min", File.ReadAllText(outside));
        Assert.Empty(Files());
    }

    [Fact]
    public async Task A_target_that_is_a_link_is_refused()
    {
        Directory.CreateDirectory(_temp.Combine("andet sted"));
        Junction.Create(_target, _temp.Combine("andet sted"));

        var (code, output) = await InstallerScript.Run("installer.ps1", "-Proev", "-Maalmappe", _target);

        Assert.Equal(1, code);
        Assert.Contains("en genvej til et andet sted", output, StringComparison.Ordinal);
    }

    /// <summary>With -Proev the scripts take the answer Enter would give, so this is what happens to somebody in a hurry.</summary>
    [Fact]
    public async Task The_index_and_the_settings_are_kept_unless_the_user_says_yes()
    {
        await Install(Version1);
        var settings = _temp.Write(@"data\indstillinger.json", "{}");

        var (code, output) = await InstallerScript.RunWithData(_temp.Combine("data"), "afinstaller.ps1", "-Proev", "-Maalmappe", _target);

        Assert.True(code == 0, output);
        Assert.Contains("Ville spørge: Skal det også slettes?", output, StringComparison.Ordinal);
        Assert.Contains("Det bliver liggende", output, StringComparison.Ordinal);
        Assert.DoesNotContain("slette Stifinders egne filer", output, StringComparison.Ordinal);
        Assert.True(File.Exists(settings));
    }

    [Theory]
    [InlineData("", false, "False")]
    [InlineData("", true, "True")]
    [InlineData(" JA ", false, "True")]
    [InlineData("n", true, "False")]
    public async Task Only_a_clear_yes_is_a_yes(string answer, bool standard, string expected)
    {
        var (code, output) = await _functions.Run($$"""
            function Read-Host { '{{answer}}' }
            Read-JaNej 'Skal det slettes?' ${{(standard ? "true" : "false")}}
            """);

        Assert.True(code == 0, output);
        Assert.Equal(expected, output.Trim());
    }

    /// <summary>STIFINDER_DATA can point at any folder, and a log.txt can be anybody's.</summary>
    [Fact]
    public async Task A_data_folder_that_does_not_look_like_ours_is_left_alone()
    {
        Put("log.txt", "min egen log");

        var (code, _) = await _functions.Run($"Remove-Data {Target}");

        Assert.Equal(1, code);
        Assert.Equal(["log.txt"], Files().Keys);
    }

    /// <summary>OneDrive marks its folders the way Windows marks links, and it may take the files off the computer.</summary>
    [Fact]
    public async Task The_program_is_not_put_in_onedrive()
    {
        var (code, output) = await _functions.Run($$"""
            $foer = $env:OneDriveConsumer; $env:OneDriveConsumer = {{Quote("")}}
            try { Get-Maalmappe {{Target}} 'C:\x' } finally { $env:OneDriveConsumer = $foer }
            """);

        Assert.Equal(1, code);
        Assert.Contains("OneDrive", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData("C:/")]
    public async Task A_whole_drive_is_not_a_folder_for_the_program(string folder)
    {
        Assert.Equal(1, (await _functions.Run($"Get-Maalmappe '{folder}' 'C:\\x'")).Code);
    }

    [Fact]
    public async Task A_shortcut_to_something_else_with_our_name_is_not_overwritten()
    {
        var (code, output) = await _functions.Run($$"""
            $skal = New-Object -ComObject WScript.Shell
            $min = $skal.CreateShortcut((Join-Path {{Quote("")}} 'Stifinder.lnk')); $min.TargetPath = "$env:SystemRoot\explorer.exe"; $min.Save()
            New-Genvej {{Quote("")}} 'C:\et sted\Stifinder.exe'
            "peger på: " + $skal.CreateShortcut((Join-Path {{Quote("")}} 'Stifinder.lnk')).TargetPath
            """);

        Assert.True(code == 0, output);
        Assert.Contains("explorer.exe", output.Split("peger på: ")[1], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A whole folder is never deleted in one go. Everything goes through the list, one file at a time.</summary>
    [Fact]
    public void No_script_deletes_a_folder_with_everything_in_it()
    {
        var scripts = Directory.GetFiles(Path.Combine(InstallerScript.Root, "installer"), "*.*", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(InstallerScript.Root, "*.cmd"))
            .Where(file => Path.GetExtension(file) is ".ps1" or ".cmd");
        var forbidden = new Regex(@"(Remove-Item|\b(ri|rm|rd|rmdir|del|erase)\b).*(-r|/s)|Directory\]::Delete\((?!.*\$false\))|DeleteDirectory", RegexOptions.IgnoreCase);

        var found = scripts.SelectMany(file => File.ReadLines(file).Where(line => forbidden.IsMatch(line)).Select(line => $"{Path.GetFileName(file)}: {line.Trim()}"));

        Assert.Empty(found);
    }

    private string Target => InstallerScript.Quote(_target);

    private string Quote(string relative) => InstallerScript.Quote(relative.Length == 0 ? _temp.Path : _temp.Combine(relative));

    private static string Fingerprint(string content) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content)));

    private void Put(string relative, string content) => _temp.Write(Path.Combine(Path.GetFileName(_target), relative), content);

    private static void Write(string folder, Dictionary<string, string> version)
    {
        foreach (var (path, content) in version)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    }

    private Task<(int Code, string Output)> Switch() => _functions.Run($"Switch-Mappe ({Target} + '.ny') {Target}");

    private async Task<string> Install(Dictionary<string, string> version)
    {
        if (Directory.Exists(_target + ".ny"))
        {
            Directory.Delete(_target + ".ny", recursive: true);
        }

        Write(_target + ".ny", version);
        var (code, output) = await Switch();
        Assert.True(code == 0, output);
        return output;
    }

    private async Task<string> Uninstall()
    {
        var (code, output) = await _functions.Run($"Remove-Program {Target}");
        Assert.True(code == 0, output);
        return output;
    }

    private Dictionary<string, string> Files() =>
        Directory.GetFiles(_target, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(file => (Path: Path.GetRelativePath(_target, file), Content: File.ReadAllText(file)))
            .Where(file => file.Path != List)
            .ToDictionary(file => file.Path, file => file.Content);

    private void AssertVersion(Dictionary<string, string> version, params (string Path, string Content)[] more)
    {
        var expected = version.Select(file => (file.Key, file.Value)).Concat(more).OrderBy(file => file.Item1, StringComparer.Ordinal);
        Assert.Equal(expected, Files().Select(file => (file.Key, file.Value)).OrderBy(file => file.Key, StringComparer.Ordinal));
    }
}
