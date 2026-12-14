using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using NanoInstaller.Compiler;
using NanoInstaller.Core;

namespace NanoInstaller.Studio.Tests;

/// <summary>Checks external translation coverage, command icons and lossless display of project values.</summary>
public sealed class LocalizationTests
{
    /// <summary>Every shipped pack covers all schema fields and controls with matching format arguments.</summary>
    [Fact]
    public void PublishedLanguagesAreComplete()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "i18n");
        var languages = new[] { "en-US", "zh-CN", "ja-JP" };
        var packs = languages.Select(id => LanguagePackReader.Read(Path.Combine(folder, id + ".json"))).ToArray();
        Assert.Equal(languages, packs.Select(pack => pack.Info.LanguageID));
        foreach (var pack in packs)
        {
            Assert.Equal(packs[0].Strings.Keys.Order(), pack.Strings.Keys.Order());
            foreach (var (key, value) in pack.Strings)
            {
                Assert.False(string.IsNullOrWhiteSpace(value), key);
                Assert.Equal(CompositeFormat.Parse(packs[0].Strings[key]).MinimumArgumentCount,
                    CompositeFormat.Parse(value).MinimumArgumentCount);
            }
            foreach (var type in LayoutVocabulary.Controls)
            {
                Assert.Contains("Controls." + type, pack.Strings.Keys);
            }
            foreach (var name in ExpressionVocabulary.BuiltIns)
            {
                Assert.Contains("Binding." + name, pack.Strings.Keys);
            }
            foreach (var field in ProjectOutline.Groups.SelectMany(ProjectCompiler.Fields).Distinct())
            {
                Assert.Contains("Fields." + field, pack.Strings.Keys);
            }
        }
    }

    /// <summary>A custom locale can extend English without replacing the defaults or masking a damaged file.</summary>
    [Fact]
    public void AdditionalPacksUseEnglishFallbackAndRejectDuplicates()
    {
        var root = Directory.CreateTempSubdirectory("nano-i18n-");
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "i18n", "en-US.json"), Path.Combine(root.FullName, "en-US.json"));
            var french = Path.Combine(root.FullName, "fr-FR.json");
            File.WriteAllText(french, """{"LanguageName":"Français","LanguageID":"fr-FR","Strings":{"Studio.FileMenu":"Fichier"}}""");
            var invalid = Path.Combine(root.FullName, "broken.json");
            File.WriteAllText(invalid, """{"LanguageName":"Deutsch","LanguageID":"de-DE","Strings":{"A":"a","A":"b"}}""");
            var catalog = LocalizationCatalog.Load(root.FullName);
            Assert.Single(catalog.Diagnostics);
            Assert.Equal("fr-FR", catalog.Resolve("System", CultureInfo.GetCultureInfo("fr-CA")));
            var labels = new StudioLabels("fr-FR", catalog);
            Assert.Equal("Fichier", labels.FileMenu);
            Assert.Equal("Edit", labels.EditMenu);
            File.Copy(french, Path.Combine(root.FullName, "copy.json"));
            var duplicate = LocalizationCatalog.Load(root.FullName);
            Assert.Single(duplicate.Languages);
            Assert.Equal(3, duplicate.Diagnostics.Count);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Partial English overrides keep built-in defaults for every other locale and new diagnostic.</summary>
    [Fact]
    public void PartialEnglishRetainsEmbeddedDefaults()
    {
        var root = Directory.CreateTempSubdirectory("nano-i18n-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "en-US.json"),
                """{"LanguageName":"English","LanguageID":"en-US","Strings":{"Studio.FileMenu":"Project files"}}""");
            var catalog = LocalizationCatalog.Load(root.FullName);
            Assert.Empty(catalog.Diagnostics);
            var english = new StudioLabels("en-US", catalog);
            Assert.Equal("Project files", english.FileMenu);
            Assert.Equal("Edit", english.EditMenu);
            Assert.Equal("Edit", catalog.Get("fr-FR", "Studio.EditMenu"));
            Assert.Equal("Missing Id", english.Describe(new DiagnosticMessage("Diagnostic.Added", "Missing {0}", "Id")));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Names in Variables are user data, even when they match a schema field.</summary>
    [Fact]
    public void VariablesAreNeverLocalizedOrConstrained()
    {
        using var model = new StudioViewModel();
        model.Language = "zh-CN";
        model.Source = "[Variables]\nChecked=Custom\nComponent=Other";
        model.Select("Variables");
        Assert.All(model.Fields, field =>
        {
            Assert.Equal(field.Key, field.DisplayName);
            Assert.False(field.HasChoices);
        });
    }

    /// <summary>Switching display language preserves raw references, field values, selection and undo history.</summary>
    [Fact]
    public void LocalizedFieldsKeepRawValues()
    {
        using var model = new StudioViewModel();
        model.Language = "en-US";
        model.Source = "[Layout]\nVersion=2\n[Pages.Center]\nType=Welcome\n[Controls.Test]\nType=StackPanel\nPage=Center\nHorizontalAlignment=Center";
        model.Select("Controls.Test");
        var source = model.Source;
        model.Language = "zh-CN";
        var field = model.Fields.Single(item => item.Key == "HorizontalAlignment");
        Assert.Equal("水平对齐", field.DisplayName);
        Assert.Equal("居中", field.SelectedChoice!.Label);
        Assert.Equal("堆叠面板", model.Labels.ControlName("StackPanel"));
        Assert.Equal("Center", model.Fields.Single(item => item.Key == "Page").SelectedChoice!.Label);
        Assert.Equal(source, model.Source);
        field.SelectedChoice = field.Options.Single(choice => choice.Value == "Left");
        Assert.Equal("Left", model.Script!.Get("Controls.Test", field.Key));
        model.Language = "ja-JP";
        Assert.Equal("Controls.Test", model.Section);
        model.UndoCommand.Execute(null);
        Assert.Equal(source, model.Source);
    }

    /// <summary>Diagnostics update in place without losing the original source coordinates.</summary>
    [Fact]
    public void ErrorsTrackTheSelectedLanguage()
    {
        using var model = new StudioViewModel();
        model.Language = "en-US";
        model.Source = "[Setup]\nName=First\nName=Second";
        Assert.Contains("Duplicate key", model.DiagnosticText);
        var original = model.Source;
        model.Language = "zh-CN";
        Assert.Contains("3:1 [NS103]", model.DiagnosticText);
        Assert.Contains("[Setup] 中的键“Name”重复", model.DiagnosticText);
        var location = (0, 0);
        model.Navigate += (line, column) => location = (line, column);
        model.LocateErrorCommand.Execute(null);
        Assert.Equal((3, 1), location);
        Assert.Equal(original, model.Source);
        model.Language = "ja-JP";
        Assert.Contains("重複", model.DiagnosticText);
        Assert.Contains("[NS103]", model.DiagnosticText);
    }

    /// <summary>Translated controls and field choices refresh without altering the project or the toolbox payload.</summary>
    [AvaloniaFact]
    public void LanguageSwitchUpdatesExistingControls()
    {
        using var model = new StudioViewModel();
        model.Language = "en-US";
        var toolbox = new ToolboxPane();
        var fields = new FieldEditor();
        var window = new Window
        {
            DataContext = model,
            Content = new StackPanel { Children = { toolbox, fields } },
            Width = 700, Height = 750
        };
        try
        {
            window.Show();
            window.UpdateLayout();
            var button = toolbox.GetVisualDescendants().OfType<Button>().Single(item => item.DataContext as string == "StackPanel");
            var label = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>());
            Assert.Equal("Stack panel", label.Text);
            var original = model.Source;
            model.Language = "zh-CN";
            window.UpdateLayout();
            Assert.Equal("堆叠面板", label.Text);
            Assert.Equal("StackPanel", button.DataContext);
            var scope = fields.GetVisualDescendants().OfType<ComboBox>().Single(item => item.DataContext is StudioField { Key: "Scope" });
            Assert.Equal(original, model.Source);
            scope.SelectedItem = scope.Items.OfType<StudioChoice>().Single(choice => choice.Label == "所有用户");
            Assert.Equal("AllUsers", model.Script!.Get("Setup", "Scope"));
            model.Language = "ja-JP";
            Assert.Equal("スタックパネル", label.Text);
            model.UndoCommand.Execute(null);
            Assert.Equal(original, model.Source);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Only visible preview rows need translation, and each keeps its Windows path when the language changes.</summary>
    [AvaloniaFact]
    public async Task SimulatedOutputUsesCurrentLanguage()
    {
        using var model = new StudioViewModel();
        model.Language = "en-US";
        model.BottomTab = 1;
        var request = model.CreatePreview()!;
        await request.Simulate!(request.Defaults, TestContext.Current.CancellationToken);
        var pane = new OutputPane();
        var window = new Window { Content = pane, DataContext = model, Width = 1000, Height = 750 };
        try
        {
            window.Show();
            window.UpdateLayout();
            var file = pane.GetVisualDescendants().OfType<TextBlock>()
                .First(item => item.Text?.StartsWith("[File]") == true);
            var original = file.Text!;
            model.Language = "zh-CN";
            window.UpdateLayout();
            Assert.Equal(original.Replace("[File]", "[文件]"), file.Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Damaged installations and invalid argument indexes cannot break the diagnostic surface.</summary>
    [Fact]
    public void MissingEnglishAndInvalidPlaceholdersRecover()
    {
        var root = Directory.CreateTempSubdirectory("nano-fallback-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "zh-CN.json"),
                """{"LanguageName":"简体中文","LanguageID":"zh-CN","Strings":{"Diagnostic.DuplicateKey":"{2}"}}""");
            var catalog = LocalizationCatalog.Load(root.FullName);
            Assert.NotEmpty(catalog.Diagnostics);
            var service = new LocalizationService(catalog, CultureInfo.GetCultureInfo("zh-CN"));
            using var model = new StudioViewModel(localization: service);
            model.Source = "[Setup]\nName=A\nName=B";
            Assert.Contains("Duplicate key", model.DiagnosticText);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>The title uses icons for every menu level without a separate product image.</summary>
    [AvaloniaFact]
    public void MenuIconsCoverAllCommands()
    {
        using var model = new StudioViewModel();
        var title = new StudioTitleBar { DataContext = model };
        var window = new Window { Content = title, Width = 960 };
        try
        {
            window.Show();
            window.UpdateLayout();
            Assert.Empty(title.GetVisualDescendants().OfType<Image>());
            var menu = title.FindControl<Menu>("MainMenu")!;
            Assert.Equal(5, menu.Items.Count);
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                var icon = Assert.Single(item.GetVisualDescendants().OfType<Material.Icons.Avalonia.MaterialIcon>());
                Assert.Equal(16, icon.Bounds.Width);
                Assert.Equal(16, icon.Bounds.Height);
                CheckCommands(item);
            }
        }
        finally
        {
            window.Close();
        }

        static void CheckCommands(MenuItem parent)
        {
            foreach (var item in parent.Items.OfType<MenuItem>())
            {
                if (item.ToggleType == MenuItemToggleType.Radio)
                {
                    Assert.IsType<StackPanel>(item.Header);
                }
                else
                {
                    Assert.NotNull(item.Icon);
                }
                CheckCommands(item);
            }
        }
    }
}
