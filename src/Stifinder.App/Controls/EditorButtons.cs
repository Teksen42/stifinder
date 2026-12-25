using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Controls;

/// <summary>One small button for each installed editor. The buttons are made the first time they are seen, so hidden rows cost nothing.</summary>
internal sealed class EditorButtons : StackPanel
{
    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions), typeof(ItemActions), typeof(EditorButtons), new PropertyMetadata(null, (d, _) => ((EditorButtons)d).Build()));

    public static readonly DependencyProperty PathProperty = DependencyProperty.Register(
        nameof(Path), typeof(string), typeof(EditorButtons), new PropertyMetadata(null, (d, _) => ((EditorButtons)d).NameButtons()));

    public EditorButtons()
    {
        Orientation = Orientation.Horizontal;
        IsVisibleChanged += (_, _) => Build();
    }

    public ItemActions? Actions
    {
        get => (ItemActions?)GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    public string? Path
    {
        get => (string?)GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    /// <summary>With Claude Code too, which only takes folders.</summary>
    public bool ForFolders { get; set; }

    /// <summary>With the name of the editor next to its icon. Claude Code only has its icon, or a card would be too narrow.</summary>
    public bool ShowNames { get; set; }

    public bool AreTabStops { get; set; } = true;

    private void Build()
    {
        if (!IsVisible || Actions is null || Children.Count > 0)
        {
            return;
        }

        foreach (var editor in Actions.Editors.Where(editor => ForFolders || !editor.WantsFolder))
        {
            var showName = ShowNames && !editor.WantsFolder;
            var name = ItemMenu.ShortName(editor);
            var icon = new FileIcon { Path = editor.ExecutablePath, IsProgram = true, Width = 16, Height = 16 };
            object content = icon;
            if (showName)
            {
                var label = new TextBlock { Text = name, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, label } };
            }

            var button = new Button { Content = content, Tag = editor.Id, IsTabStop = AreTabStops, ToolTip = $"Åbn i {name}" };
            System.Windows.Automation.AutomationProperties.SetName(button, $"Åbn i {name}");
            button.SetResourceReference(StyleProperty, showName ? "GlassButton" : "IconButton");
            if (showName)
            {
                button.Padding = new Thickness(11, 0, 12, 0);
                button.Margin = new Thickness(0, 0, 8, 0);
            }
            else
            {
                button.Width = button.Height = 30;
                button.MinHeight = 30;
            }

            button.Click += (_, e) =>
            {
                e.Handled = true;
                if (Path is { } path)
                {
                    _ = Actions?.OpenInEditorAsync((string)button.Tag, path);
                }
            };
            Children.Add(button);
        }

        NameButtons();
    }

    private void NameButtons()
    {
        foreach (Button button in Children)
        {
            AutomationProperties.SetName(button, $"{button.ToolTip}: {System.IO.Path.GetFileName(Path)}");
        }
    }
}
