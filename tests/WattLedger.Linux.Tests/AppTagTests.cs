using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using WattLedger.Core.Engine;
using WattLedger.Core.Processes;
using WattLedger.Desktop;

namespace WattLedger.Linux.Tests;

public sealed class AppTagTests
{
    [Fact]
    public void Tags_preserve_preferences_and_literal_labels_and_can_be_removed()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-tags-");
        try
        {
            var file = Path.Combine(root.FullName, "preferences.json");
            var recording = new RecordingPreference(file);
            recording.Save(true);
            var tags = new AppTags(file);
            Assert.Equal("Browsers", tags.Category("firefox"));
            Assert.Null(tags.Save("firefox", "  Project A  "));
            Assert.Equal("Project A", new AppTags(file).Tag("FIREFOX"));
            Assert.NotNull(tags.Save("FIREFOX", "   "));
            Assert.Equal("Project A", tags.Tag("firefox"));
            Assert.Null(tags.Save("Firefox", AppTags.Label("Development")));
            Assert.Equal("Development", new AppTags(file).Category("firefox"));
            Assert.Null(tags.Save("Firefox", null));
            Assert.Equal("Browsers", new AppTags(file).Category("firefox"));
            Assert.True(recording.Load());
            var names = Enumerable.Range(1, 521).Select(i => $"worker-{i}").ToArray();
            Assert.Null(tags.SaveMany(names, "Tools"));
            var loaded = new AppTags(file);
            Assert.All(names, name => Assert.Equal("Tools", loaded.Tag(name)));
            Assert.Null(loaded.SaveMany(names, null));
            Assert.Equal("Other", new AppTags(file).Category(names[^1]));
        }
        finally { root.Delete(true); }
    }

    [AvaloniaFact]
    public async Task App_and_group_views_can_edit_tags_and_partial_totals_stay_on_separate_lines()
    {
        var root = Directory.CreateTempSubdirectory("wattledger-tags-ui-");
        var settings = new RecordingPreference(Path.Combine(root.FullName, "preferences.json"));
        var original = AppText.CurrentLanguage;
        AppText.Initialize(new LanguagePreference(settings.FilePath));
        AppText.SetLanguage(AppLanguage.SimplifiedChinese);
        using var service = new WattLedgerService(Path.Combine(root.FullName, "ledger.sqlite"));
        var db = service.Database;
        db.Initialize();
        var start = new DateTimeOffset(DateTime.Today);
        db.InsertSample(new WattLedger.Core.Models.SampleRecord { Timestamp = start, FullChargeMwh = 63920 });
        var apps = new[] { "worker", "systemd", "firefox", "slack" };
        double[] amounts = [24.24, 6.22, 1.74, .49];
        db.InsertAppCpuSamples(apps.Select(app => new AppCpuSample(start, app, 10, 1, 2)).ToArray());
        db.InsertAppEnergySamples(apps.Select((app, i) => new AppEnergySample(start, app, amounts[i], 10,
            "core", AppEnergyAttribution.ModelVersion, 1)).ToArray());
        var window = new MainWindow(service, false, () => { }, monitorTrayHost: false, recordingPreference: settings)
        {
            Width = 780,
            Height = 580
        };
        try
        {
            window.Show();
            await window.ReportRefreshTask;
            T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
            void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("ApplicationsButton");
            window.UpdateLayout();
            var rows = Find<StackPanel>("AppRows");
            var group = Find<CheckBox>("GroupApps");
            var total = Find<TextBlock>("EnergyTotal").Text;
            Assert.Equal($"{32.69:0.00} Wh", total);
            var tag = Assert.Single(rows.Children[0].GetVisualDescendants().OfType<Button>(), b => b is not CheckBox);
            tag.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var editor = Find<Border>("TagEditor");
            var field = Find<TextBox>("TagName");
            Assert.True(editor.IsEffectivelyVisible);
            Assert.Equal("其他", field.Text);
            field.Text = "构建任务";
            Click("SaveTag");
            Assert.False(editor.IsVisible);
            Assert.Equal("构建任务", new AppTags(settings.FilePath).Category("worker"));
            group.IsChecked = true;
            window.UpdateLayout();
            var labels = rows.GetVisualDescendants().OfType<TextBlock>().ToArray();
            Assert.Contains(labels, t => t.Text == "构建任务（1）");
            Assert.Contains(labels, t => t.Text == $"{24.24:0.00} Wh");
            Assert.Equal(4, labels.Count(t => t.Text == "数据不完整" && t.TextWrapping == TextWrapping.NoWrap));
            SettingsPageTests.Capture(window, "tag-groups");
            Click("EditTags");
            Find<ComboBox>("TagApp").SelectedItem = "worker";
            Assert.Equal("构建任务", field.Text);
            SettingsPageTests.Capture(window, "tag-editor");
            Click("ChooseTag");
            var menu = Find<Button>("ChooseTag").ContextMenu!;
            Assert.True(menu.IsOpen);
            Assert.Contains(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, "构建任务"));
            menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "浏览器"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            Assert.Equal("浏览器", field.Text);
            Click("SaveTag");
            Assert.Equal(3, rows.Children.Count);
            window.UpdateLayout();
            Assert.Contains(rows.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == $"{25.98:0.00} Wh");
            Assert.Equal(total, Find<TextBlock>("EnergyTotal").Text);
            Click("EditTags");
            Find<ComboBox>("TagApp").SelectedItem = "worker";
            Click("ResetTag");
            Assert.Equal(4, rows.Children.Count);
            Assert.Equal("Other", new AppTags(settings.FilePath).Category("worker"));
            window.UpdateLayout();
            Assert.Single(rows.Children[0].GetVisualDescendants().OfType<Button>())
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            Assert.Equal(5, rows.Children.Count);
            Assert.Single(rows.Children[1].GetVisualDescendants().OfType<CheckBox>()).IsChecked = true;
            var search = Find<TextBox>("AppSearch");
            search.Text = "FIRE";
            window.UpdateLayout();
            Assert.Equal(2, rows.Children.Count);
            Click("SelectVisible");
            search.Text = "";
            Click("BatchTags");
            field.Text = "工作";
            SettingsPageTests.Capture(window, "batch-tags");
            Click("SaveTag");
            var saved = new AppTags(settings.FilePath);
            Assert.Equal("工作", saved.Tag("worker"));
            Assert.Equal("工作", saved.Tag("firefox"));
            Assert.Equal("System", saved.Category("systemd"));
            Assert.Equal(total, Find<TextBlock>("EnergyTotal").Text);
        }
        finally
        {
            await window.DisposeAsync();
            window.Hide();
            AppText.SetLanguage(original);
            AppText.Initialize();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            root.Delete(true);
        }
    }
}
