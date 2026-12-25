using System.Xml.Linq;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>Reads the scripts and runs them with -Proev, which only tells what would happen.</summary>
public sealed class InstallerScriptTests : IDisposable
{
    private static readonly string Root = InstallerScript.Root;
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_scripts_have_the_mark_that_makes_powershell_read_danish_letters()
    {
        var scripts = Directory.GetFiles(Path.Combine(Root, "installer"), "*.ps1", SearchOption.AllDirectories);

        Assert.Equal(6, scripts.Length);
        Assert.All(scripts, script => Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(script).Take(3)));
    }

    /// <summary>cmd.exe reads the files in an old code page, so they must stick to plain letters.</summary>
    [Fact]
    public void The_files_to_double_click_are_plain_ascii()
    {
        string[] files = [.. Directory.GetFiles(Root, "*.cmd"), .. Directory.GetFiles(Path.Combine(Root, "installer"), "*.cmd", SearchOption.AllDirectories)];

        Assert.Equal(4, files.Length);
        Assert.All(files, file => Assert.All(File.ReadAllBytes(file), letter => Assert.InRange(letter, 0, 127)));
    }

    /// <summary>The optional package names the class by number, and reads the program's own menu entries.</summary>
    [Fact]
    public void The_package_for_the_first_menu_fits_the_program()
    {
        var folder = Path.Combine(Root, "installer", "foerste-menu");
        var code = File.ReadAllText(Path.Combine(folder, "menu", "OpenInIntelliJ.cs"));
        var manifest = XDocument.Load(Path.Combine(folder, "pakke", "AppxManifest.xml"));
        var id = code.Split("ClassId = \"")[1].Split('"')[0];

        Assert.All(manifest.Descendants().Attributes("Clsid"), attribute => Assert.Equal(id, attribute.Value));
        Assert.Equal(id, Assert.Single(manifest.Descendants(), element => element.Name.LocalName == "Class").Attribute("Id")!.Value);
        foreach (var end in (string[])[".IntelliJ", ".Vis"])
        {
            Assert.Contains($"\"{ShellMenu.Verbs.Single(verb => verb.EndsWith(end, StringComparison.Ordinal))}\"", code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_dry_run_of_the_first_menu_does_nothing()
    {
        var (code, output) = await InstallerScript.Run(Path.Combine("foerste-menu", "foerste-menu.ps1"), "-Proev", "-Maalmappe", _temp.Combine("menu"));

        Assert.Equal(0, code);
        Assert.Contains("Intet er ændret.", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    /// <summary>The uninstaller cleans up by itself when the program is gone, and then needs the same names.</summary>
    [Fact]
    public void The_uninstaller_knows_the_names_the_program_uses()
    {
        var script = File.ReadAllText(Path.Combine(Root, "installer", "faelles.ps1"));

        Assert.Contains("$MenuSteder = " + Quoted(ShellMenu.Places), script, StringComparison.Ordinal);
        Assert.Contains("$MenuNavne = " + Quoted(ShellMenu.Verbs), script, StringComparison.Ordinal);

        static string Quoted(string[] names) => string.Join(", ", names.Select(name => $"'{name}'"));
    }

    [Fact]
    public async Task A_dry_run_of_the_installer_tells_every_step_and_does_nothing()
    {
        var target = _temp.Combine("Åse & Co");

        var (code, output) = await InstallerScript.Run("installer.ps1", "-Proev", "-Maalmappe", target);

        Assert.Equal(0, code);
        Assert.Contains($"[prøve] Ville nu: lægge programmet i {target}", output, StringComparison.Ordinal);
        Assert.Contains("genvej i Start-menuen", output, StringComparison.Ordinal);
        Assert.Contains("højreklikmenuen", output, StringComparison.Ordinal);
        Assert.Contains("Intet er ændret.", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public async Task A_dry_run_of_the_uninstaller_does_nothing()
    {
        var program = _temp.Write(@"Stifinder\Stifinder.exe");
        _temp.Write(@"Stifinder\stifinder-filer.txt", "# Stifinder filliste 1\r\n");

        var (code, output) = await InstallerScript.Run("afinstaller.ps1", "-Proev", "-Maalmappe", _temp.Combine("Stifinder"));

        Assert.Equal(0, code);
        Assert.Contains($"[prøve] Ville nu: fjerne programmet i {_temp.Combine("Stifinder")}", output, StringComparison.Ordinal);
        Assert.True(File.Exists(program));
    }

    [Fact]
    public async Task A_folder_with_something_else_in_it_is_never_used()
    {
        _temp.Write(@"billeder\ferie.jpg");

        var (code, output) = await InstallerScript.Run("installer.ps1", "-Proev", "-Maalmappe", _temp.Combine("billeder"));

        Assert.Equal(1, code);
        Assert.Contains("ikke Stifinders filliste", output, StringComparison.Ordinal);
    }
}
