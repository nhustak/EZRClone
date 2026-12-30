using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EZRClone.Helpers;
using EZRClone.Models;
using EZRClone.Services;
using RCloneOperationProfile = HotCoreUtility.RClone.RCloneOperationProfile;
using AppRCloneCommandRequest = EZRClone.Models.RCloneCommandRequest;

namespace EZRClone.ViewModels;

public partial class RemoteUsageViewModel : ObservableObject
{
    private const int ScanTimeoutMs = 15 * 60 * 1000;

    private readonly IRCloneProcessService _processService;
    private readonly IRCloneConfigService _configService;
    private readonly IAppSettingsService _settingsService;
    private CancellationTokenSource? _scanCts;
    private bool _isInitialized;
    private bool _pendingAutoScan;

    [ObservableProperty]
    private ObservableCollection<string> _availableRemotes = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    private string? _selectedRemote;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TargetDisplay))]
    private string _scanPath = string.Empty;

    [ObservableProperty]
    private ObservableCollection<RemoteUsageNode> _rootNodes = new();

    [ObservableProperty]
    private RemoteUsageNode? _selectedNode;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isScanning;

    [ObservableProperty]
    private string _statusMessage = "Select a remote and click Scan.";

    public string TargetDisplay
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SelectedRemote))
                return "Select a remote, then Scan.";

            var path = ScanPath.Trim().Trim('/');
            return string.IsNullOrEmpty(path) ? $"{SelectedRemote}:" : $"{SelectedRemote}:{path}";
        }
    }

    public RemoteUsageViewModel(
        IRCloneProcessService processService,
        IRCloneConfigService configService,
        IAppSettingsService settingsService)
    {
        _processService = processService;
        _configService = configService;
        _settingsService = settingsService;
    }

    public async Task EnsureInitializedAsync()
    {
        if (_isInitialized)
            return;

        _isInitialized = true;
        await LoadRemotesAsync();
    }

    public async Task PrepareTargetAsync(string remoteName, string path)
    {
        await EnsureInitializedAsync();
        ScanPath = path?.Trim('/') ?? string.Empty;
        SelectedRemote = remoteName;
        _pendingAutoScan = true;
    }

    public bool ConsumePendingAutoScan()
    {
        var pending = _pendingAutoScan;
        _pendingAutoScan = false;
        return pending;
    }

    private async Task LoadRemotesAsync()
    {
        try
        {
            var settings = _settingsService.Load();
            var remotes = await _configService.ReadConfigAsync(settings.RCloneConfigPath);
            AvailableRemotes = new ObservableCollection<string>(remotes.Select(r => r.Name));
        }
        catch
        {
            AvailableRemotes = new ObservableCollection<string>();
        }
    }

    private bool CanScan() => !IsScanning && !string.IsNullOrWhiteSpace(SelectedRemote);

    private bool CanCancel() => IsScanning;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task Scan()
    {
        if (string.IsNullOrWhiteSpace(SelectedRemote))
            return;

        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();

        IsScanning = true;
        StatusMessage = $"Scanning {TargetDisplay}... this can take a while on large remotes.";
        RootNodes = new ObservableCollection<RemoteUsageNode>();
        SelectedNode = null;

        try
        {
            var path = ScanPath.Trim().Trim('/');
            var remotePath = string.IsNullOrEmpty(path) ? $"{SelectedRemote}:" : $"{SelectedRemote}:{path}";
            var result = await _processService.ExecuteDetailedAsync(new AppRCloneCommandRequest
            {
                Arguments =
                [
                    "lsf",
                    "--recursive",
                    "--files-only",
                    "--format",
                    "pst",
                    "--separator",
                    "\t",
                    remotePath
                ],
                Operation = "lsf",
                Category = "Usage",
                OperationProfile = RCloneOperationProfile.DirectoryInfo,
                TimeoutMilliseconds = ScanTimeoutMs
            }, _scanCts.Token);

            if (result.WasCancelled)
            {
                StatusMessage = "Scan cancelled.";
                return;
            }

            if (result.TimedOut)
            {
                StatusMessage = "Scan timed out after 15 minutes. Try a deeper folder instead of the remote root.";
                return;
            }

            if (!result.IsSuccess)
            {
                var error = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;
                StatusMessage = string.IsNullOrWhiteSpace(error)
                    ? "Scan failed."
                    : $"Scan failed: {error.Trim()}";
                return;
            }

            var root = RemoteUsageTreeBuilder.Build(TargetDisplay, result.Output);
            RootNodes = new ObservableCollection<RemoteUsageNode> { root };
            SelectedNode = root;
            StatusMessage = root.FileCount == 0
                ? $"No files found under {TargetDisplay}."
                : $"{root.DisplayFileCount} files, {root.DisplaySize} • oldest {root.DisplayOldest}";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Scan failed: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        _scanCts?.Cancel();
        StatusMessage = "Cancelling scan...";
    }
}
