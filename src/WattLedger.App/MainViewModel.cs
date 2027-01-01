using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using WattLedger.Core.Engine;
using WattLedger.Core.Models;
using WattLedger.Core.Reporting;
using WattLedger.Desktop;
using static WattLedger.Desktop.AppText;

namespace WattLedger.App;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private static Brush GreenBrush => ThemeBrush("GreenBrush");
    private static Brush OrangeBrush => ThemeBrush("OrangeBrush");
    private static Brush BlueBrush => ThemeBrush("BlueBrush");
    private static Brush MutedBrush => ThemeBrush("MutedBrush");
    private static Brush RedBrush => ThemeBrush("RedBrush");

    private readonly WattLedgerService _service;
    private readonly DashboardDataLoader _dataLoader;
    private string _powerText = "—";
    private string _powerDetailText = Get("Waiting for the first sample");
    private string _batteryText = "—";
    private string _batteryDetailText = "—";
    private string _timeLeftText = "—";
    private string _stateDetail = "";
    private string _todayEnergyText = "—";
    private string _todayDetailText = "—";
    private string _historyHeading = "";
    private string _sleepLabel = "";
    private double _scale;
    private HistoryRow? _selectedDay;
    public HistoryRow? SelectedDay { get => _selectedDay; set => Set(ref _selectedDay, value); }
    public string SleepLabel { get => _sleepLabel; private set => Set(ref _sleepLabel, value); }
    public double HistoryPeak { get => _scale; private set => Set(ref _scale, value); }
    private double _mid;
    public double HistoryMid { get => _mid; private set => Set(ref _mid, value); }
    private string _historyDetails = "";
    private string _historyInsight = "";
    private bool _isStandbyElevated;
    public string HistoryInsight { get => _historyInsight; private set => Set(ref _historyInsight, value); }
    public bool IsStandbyElevated { get => _isStandbyElevated; private set => Set(ref _isStandbyElevated, value); }
    private string _stateText = Get("STARTING");
    private string _statusText = Get("Collecting the first sample…");
    private Brush _powerBrush = GreenBrush;
    private Brush _stateBrush = BlueBrush;
    private IReadOnlyList<PowerPoint> _chartSamples = Array.Empty<PowerPoint>();
    private string? _startupError;
    private DashboardSnapshot? _lastSnapshot;
    private bool _groupByCategory;
    internal AppBrowser Browser { get; } = new();
    private bool _hasApps;
    public bool HasApps { get => _hasApps; private set => Set(ref _hasApps, value); }
    internal AppTags Tags { get; } = new();
    internal string[] TagApplications => _lastSnapshot?.Apps.Select(app => app.Name)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];

    internal string? SaveTag(IEnumerable<string> names, string? value)
    {
        var error = Tags.SaveMany(names, value);
        if (error is null) Browser.Selected.Clear();
        if (error is null) RefreshApps();
        return error;
    }

    public bool GroupByCategory
    {
        get => _groupByCategory;
        set
        {
            Set(ref _groupByCategory, value);
            RefreshApps();
        }
    }

    public MainViewModel(WattLedgerService service)
    {
        _service = service;
        _dataLoader = new DashboardDataLoader(service);
        _service.Error += (_, message) =>
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.CheckAccess())
            {
                StatusText = Format("Sampling error: {0}", message);
            }
            else
            {
                dispatcher.BeginInvoke(() => StatusText = Format("Sampling error: {0}", message));
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? ChartUpdated;
    internal event Action<int?, bool>? BatteryUpdated;

    public ObservableCollection<LedgerEntry> Sessions { get; } = new();

    private string _energyNote = "";
    private string _energyTotal = "";
    public string EnergyNote { get => _energyNote; private set => Set(ref _energyNote, value); }
    public string EnergyTotal { get => _energyTotal; private set => Set(ref _energyTotal, value); }
    public ObservableCollection<AppEnergySlice> EnergySlices { get; } = new();

    private bool _cpuOnly;
    private string _appsHeader = "";
    public bool CpuOnly { get => _cpuOnly; private set => Set(ref _cpuOnly, value); }
    public string AppsHeader { get => _appsHeader; private set => Set(ref _appsHeader, value); }
    public ObservableCollection<AppRow> Apps { get; } = new();

    public ObservableCollection<HistoryRow> HistoryDays { get; } = new();

    public string HistoryHeading
    {
        get => _historyHeading;
        private set => Set(ref _historyHeading, value);
    }

    public string HistoryDetails
    {
        get => _historyDetails;
        private set => Set(ref _historyDetails, value);
    }

    public string PowerText
    {
        get => _powerText;
        private set => Set(ref _powerText, value);
    }

    public string PowerDetailText
    {
        get => _powerDetailText;
        private set => Set(ref _powerDetailText, value);
    }

    public string BatteryText
    {
        get => _batteryText;
        private set => Set(ref _batteryText, value);
    }

    public string BatteryDetailText
    {
        get => _batteryDetailText;
        private set => Set(ref _batteryDetailText, value);
    }

    public string TimeLeftText
    {
        get => _timeLeftText;
        private set => Set(ref _timeLeftText, value);
    }

    public string StateDetail
    {
        get => _stateDetail;
        private set => Set(ref _stateDetail, value);
    }

    public string TodayEnergyText
    {
        get => _todayEnergyText;
        private set => Set(ref _todayEnergyText, value);
    }

    public string TodayDetailText
    {
        get => _todayDetailText;
        private set => Set(ref _todayDetailText, value);
    }

    public string StateText
    {
        get => _stateText;
        private set => Set(ref _stateText, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public Brush PowerBrush
    {
        get => _powerBrush;
        private set => Set(ref _powerBrush, value);
    }

    public Brush StateBrush
    {
        get => _stateBrush;
        private set => Set(ref _stateBrush, value);
    }

    internal IReadOnlyList<PowerPoint> ChartSamples
    {
        get => _chartSamples;
        private set => Set(ref _chartSamples, value);
    }

    public void RefreshLive()
    {
        if (_startupError is not null) return;
        try
        {
            if (_service.Latest is { } status) ApplyStatus(status);
        }
        catch (Exception ex)
        {
            StatusText = Format("Sampling error: {0}", ex.Message);
        }
    }

    public void SetStartupFailure(string message)
    {
        _startupError = message;
        StateText = Get("NOT RECORDING");
        StateBrush = RedBrush;
        PowerDetailText = Get("Sampler could not start");
        StatusText = Format("Not recording: {0}", message);
    }

    public async Task RefreshReportAsync()
    {
        try
        {
            var snapshot = await _dataLoader.LoadAsync(DateTimeOffset.Now);
            ApplyReport(snapshot);

            ChartSamples = snapshot.Samples;

            if (_startupError is null)
            {
                if (_service.Latest is { } latest) ApplyStatus(latest);
                else StatusText = Get("Waiting for the first sample…");
            }
            ChartUpdated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusText = Format("Report error: {0}", ex.Message);
        }
    }

    private void ApplyReport(DashboardSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        var report = snapshot.Report;
        TodayEnergyText = $"{report.DischargeWh:0.0} Wh" + (report.StandbyEnergyIncomplete ? "*" : "");
        TodayDetailText = HistoryView.Today(report);

        var history = HistoryView.Create(snapshot.History, snapshot.Assessment);
        HistoryHeading = history.Heading;
        HistoryDetails = history.Details;
        HistoryInsight = StandbyText.Describe(snapshot.Assessment, snapshot.WakeHint);
        IsStandbyElevated = snapshot.Assessment?.IsAnomaly == true;
        SleepLabel = history.SleepLabel;
        HistoryPeak = history.Scale;
        HistoryMid = history.Scale / 2;
        var day = SelectedDay == HistoryDays.LastOrDefault() ? null : SelectedDay?.Date;
        for (var i = 0; i < history.Days.Count; i++)
        {
            if (i >= HistoryDays.Count) HistoryDays.Add(history.Days[i]);
            else if (HistoryDays[i] != history.Days[i]) HistoryDays[i] = history.Days[i];
        }
        while (HistoryDays.Count > history.Days.Count) HistoryDays.RemoveAt(HistoryDays.Count - 1);
        SelectedDay = HistoryDays.FirstOrDefault(d => d.Recorded && d.Date == day) ?? HistoryDays.LastOrDefault();

        var entries = report.Sessions.Where(session => session.DurationSeconds > 0)
            .OrderByDescending(session => session.Start).Take(60).Select(LedgerEntry.From).ToArray();
        if (!Sessions.SequenceEqual(entries))
        {
            Sessions.Clear();
            foreach (var entry in entries) Sessions.Add(entry);
        }

        RefreshApps();
    }

    internal void RefreshApps()
    {
        if (_lastSnapshot is null) return;
        var rows = GroupByCategory ? _lastSnapshot.CategoryRows(Tags) : _lastSnapshot.Apps;
        var breakdown = AppEnergyChart.Build(rows, Tags);
        EnergyNote = _lastSnapshot.EnergyNote;
        EnergyTotal = breakdown.Total;
        AppsHeader = Get(GroupByCategory ? "Category" : "Application");
        CpuOnly = breakdown.CpuOnly;
        if (!EnergySlices.SequenceEqual(breakdown.Slices))
        {
            EnergySlices.Clear();
            foreach (var slice in breakdown.Slices) EnergySlices.Add(slice);
        }
        HasApps = rows.Count > 0;
        var visible = Browser.Rows(_lastSnapshot, breakdown, Tags, GroupByCategory);
        if (!Apps.SequenceEqual(visible))
        {
            Apps.Clear();
            foreach (var app in visible) Apps.Add(app);
        }
        AppsChanged?.Invoke();
    }

    internal event Action? AppsChanged;

    public void RefreshLanguage()
    {
        if (_lastSnapshot is { } snapshot) ApplyReport(snapshot);
        if (_startupError is not null) SetStartupFailure(_startupError);
        else if (_service.Latest is { } status) ApplyStatus(status);
        else
        {
            PowerDetailText = Get("Waiting for the first sample");
            StateText = Get("STARTING");
            StatusText = Get("Collecting the first sample…");
        }
    }

    public void InvalidateReport() => _dataLoader.Invalidate();

    private void ApplyStatus(LedgerStatus status)
    {
        var battery = status.Battery;
        var readings = OverviewReadings.From(status);
        PowerText = readings.Power;
        PowerDetailText = readings.PowerDetail;
        PowerBrush = battery.IsCharging ? BlueBrush : battery.IsDischarging ? GreenBrush : MutedBrush;
        BatteryText = readings.Battery;
        BatteryUpdated?.Invoke(battery.Percent, battery.IsCharging);
        BatteryDetailText = readings.BatteryDetail;
        TimeLeftText = readings.Estimate;
        StateText = readings.State;
        StateDetail = readings.StateDetail;
        StateBrush = battery.IsCharging || battery.IsAcOnline ? BlueBrush
            : battery.IsDischarging ? GreenBrush : MutedBrush;
        StatusText = readings.Notice;
    }

    private static Brush ThemeBrush(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;

    public void RefreshTheme()
    {
        if (_startupError is not null) SetStartupFailure(_startupError);
        else if (_service.Latest is { } status) ApplyStatus(status);
        else
        {
            PowerBrush = GreenBrush;
            StateBrush = BlueBrush;
        }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
