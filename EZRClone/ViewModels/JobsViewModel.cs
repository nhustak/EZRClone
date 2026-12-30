using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EZRClone.Models;
using EZRClone.Services;
using EZRClone.Helpers;
using EZRClone.Views;
using RCloneOperationOptions = HotCoreUtility.RClone.RCloneOperationOptions;
using AppRCloneCommandRequest = EZRClone.Models.RCloneCommandRequest;

namespace EZRClone.ViewModels;

public partial class JobsViewModel : ObservableObject
{
    private readonly IJobStorageService _jobStorageService;
    private readonly IRCloneConfigService _configService;
    private readonly IRCloneProcessService _processService;
    private readonly IAppSettingsService _settingsService;
    private readonly IBatchImportService _batchImportService;
    private readonly IAppLogService _appLogService;
    private bool _isInitialized;

    [ObservableProperty]
    private ObservableCollection<RCloneJob> _jobs = new();

    [ObservableProperty]
    private RCloneJob? _selectedJob;

    public bool HasJobs => Jobs.Count > 0;

    [ObservableProperty]
    private bool _isEditing;

    [ObservableProperty]
    private RCloneJob? _editingJob;

    [ObservableProperty]
    private ObservableCollection<string> _availableRemotes = new();

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private string? _statusMessage;

    public Action<string?>? OpenJobHistoryRequested { get; set; }

    public JobsViewModel(
        IJobStorageService jobStorageService,
        IRCloneConfigService configService,
        IRCloneProcessService processService,
        IAppSettingsService settingsService,
        IBatchImportService batchImportService,
        IAppLogService appLogService)
    {
        _jobStorageService = jobStorageService;
        _configService = configService;
        _processService = processService;
        _settingsService = settingsService;
        _batchImportService = batchImportService;
        _appLogService = appLogService;
    }

    public async Task EnsureInitializedAsync()
    {
        if (_isInitialized)
            return;

        _isInitialized = true;
        await LoadJobsAsync();
        await LoadRemotesAsync();
    }

    private async Task LoadJobsAsync()
    {
        var jobs = await _jobStorageService.LoadJobsAsync();
        Jobs = new ObservableCollection<RCloneJob>(jobs.OrderBy(j => j.Name, StringComparer.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HasJobs));
    }

    [RelayCommand]
    private async Task LoadJobsCommandAsync()
    {
        await LoadJobsAsync();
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

    [RelayCommand]
    private void AddJob()
    {
        var jobNumber = Jobs.Count + 1;
        var jobName = $"Job {jobNumber}";

        while (Jobs.Any(j => j.Name == jobName))
        {
            jobNumber++;
            jobName = $"Job {jobNumber}";
        }

        EditingJob = new RCloneJob
        {
            Name = jobName,
            Operation = RCloneOperation.Copy,
            Transfers = 4,
            Verbosity = RCloneVerbosity.Normal,
            CreateLogFile = true,
            LogFilePath = BuildLogFilePath(jobName),
            DryRun = false
        };
        IsEditing = true;
    }

    private bool CanMutateSelectedJob() => SelectedJob is not null && !IsEditing;

    [RelayCommand(CanExecute = nameof(CanMutateSelectedJob))]
    private async Task Clone()
    {
        if (SelectedJob is null)
            return;

        var clone = CopyJob(SelectedJob);
        clone.Id = Guid.NewGuid().ToString();
        clone.Name = BuildUniqueJobName($"{SelectedJob.Name} Clone");
        clone.LastRun = null;
        clone.LastStatus = RCloneJobStatus.NotRun;
        clone.LastError = null;
        clone.LastWasDryRun = false;
        clone.LastResultSummary = null;
        clone.LastCommandText = null;
        clone.LastOutput = null;
        clone.LastDeletedCount = null;
        if (clone.CreateLogFile)
            clone.LogFilePath = BuildLogFilePath(clone.Name);

        Jobs.Add(clone);
        SortJobs();
        await _jobStorageService.SaveJobsAsync(Jobs.ToList());
        OnPropertyChanged(nameof(HasJobs));
        SelectedJob = Jobs.FirstOrDefault(job => job.Id == clone.Id);
        StatusMessage = $"Cloned job '{clone.Name}'.";
    }

    partial void OnSelectedJobChanged(RCloneJob? value) => NotifySelectedJobCommands();

    partial void OnIsEditingChanged(bool value) => NotifySelectedJobCommands();

    private void NotifySelectedJobCommands()
    {
        CloneCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanMutateSelectedJob))]
    private async Task Rename()
    {
        if (SelectedJob is null)
            return;

        var window = new RenameJobWindow(SelectedJob.Name)
        {
            Owner = Application.Current?.MainWindow
        };
        if (window.ShowDialog() != true)
            return;

        var newName = window.JobName.Trim();
        var validationError = ValidateRename(Jobs, SelectedJob, newName);
        if (validationError is not null)
        {
            StatusMessage = validationError;
            MessageBox.Show(
                validationError,
                "Rename Job",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        ApplyRename(SelectedJob, newName);
        SortJobs();
        await _jobStorageService.SaveJobsAsync(Jobs.ToList());
        SelectedJob = Jobs.FirstOrDefault(job => job.Id == SelectedJob.Id);
        StatusMessage = $"Renamed job to '{newName}'.";
    }

    [RelayCommand]
    private void EditJob()
    {
        if (SelectedJob == null) return;

        EditingJob = CopyJob(SelectedJob);
        IsEditing = true;
    }

    [RelayCommand]
    private async Task SaveJobAsync()
    {
        if (EditingJob == null) return;

        var validationError = ValidateJob(EditingJob, isRunValidation: false);
        if (validationError is not null)
        {
            StatusMessage = validationError;
            return;
        }

        var existingJob = Jobs.FirstOrDefault(j => j.Id == EditingJob.Id);
        if (existingJob != null)
            Jobs.Remove(existingJob);

        Jobs.Add(EditingJob);
        SortJobs();
        await _jobStorageService.SaveJobsAsync(Jobs.ToList());

        SelectedJob = Jobs.FirstOrDefault(j => j.Id == EditingJob.Id);
        IsEditing = false;
        OnPropertyChanged(nameof(HasJobs));
        StatusMessage = $"Saved job '{EditingJob.Name}'.";
        EditingJob = null;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        EditingJob = null;
    }

    [RelayCommand]
    private async Task DeleteJobAsync()
    {
        if (SelectedJob == null) return;

        var result = MessageBox.Show(
            $"Delete job '{SelectedJob.Name}'?",
            "Confirm Job Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
            return;

        Jobs.Remove(SelectedJob);
        OnPropertyChanged(nameof(HasJobs));
        await _jobStorageService.SaveJobsAsync(Jobs.ToList());
        StatusMessage = "Job deleted.";
        SelectedJob = null;
    }

    [RelayCommand]
    private async Task RunJobAsync()
    {
        var job = SelectedJob;
        if (job is null || IsRunning) return;

        var validationError = ValidateJob(job, isRunValidation: true);
        if (validationError is not null)
        {
            StatusMessage = validationError;
            return;
        }

        var effectiveDryRun = job.DryRun;

        if (job.Operation == RCloneOperation.Delete)
        {
            var target = ComposePath(job.SourceIsRemote, job.SourceRemoteName, job.SourcePath);
            var minAge = string.IsNullOrWhiteSpace(job.MinAge) ? "none" : job.MinAge;
            var label = effectiveDryRun
                ? $"Run delete job in DRY-RUN mode?\n\nJob: {job.Name}\nTarget: {target}\nMin-age: {minAge}\n\nNothing will be deleted."
                : $"Permanently delete files?\n\nJob: {job.Name}\nTarget: {target}\nMin-age: {minAge}\n\nThis is NOT a dry-run.";
            var result = MessageBox.Show(
                label,
                effectiveDryRun ? "Confirm Delete Dry-Run" : "Confirm Delete Job",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;
        }

        IsRunning = true;
        job.LastStatus = RCloneJobStatus.Running;
        job.LastResultSummary = effectiveDryRun
            ? $"Dry-running '{job.Name}'..."
            : $"Running '{job.Name}'...";
        StatusMessage = job.LastResultSummary;

        try
        {
            var args = BuildRCloneArgs(job, effectiveDryRun);
            var request = new AppRCloneCommandRequest
            {
                Arguments = args,
                Operation = job.Operation.ToString(),
                Category = "Job",
                OperationProfile = RCloneOperationProfileHelper.GetJobProfile(job.Operation),
                ExecutionOptions = new RCloneOperationOptions
                {
                    Transfers = job.Operation == RCloneOperation.Delete ? null : job.Transfers
                },
                JobId = job.Id,
                JobName = job.Name,
                OnOutput = output =>
                {
                    try
                    {
                        _appLogService.AddSessionEntry(new AppLogEntry
                        {
                            Timestamp = output.Timestamp,
                            Severity = output.IsError ? AppLogSeverity.Warning : AppLogSeverity.Info,
                            Category = "Job Output",
                            Operation = job.Operation.ToString(),
                            JobId = job.Id,
                            JobName = job.Name,
                            Message = output.Text
                        });
                    }
                    catch
                    {
                        // Never let UI logging kill a running rclone job.
                    }
                }
            };

            _appLogService.AddSessionEntry(new AppLogEntry
            {
                Category = "Job",
                Operation = job.Operation.ToString(),
                JobId = job.Id,
                JobName = job.Name,
                Message = effectiveDryRun
                    ? $"Started dry-run of '{job.Name}'."
                    : $"Started job '{job.Name}'.",
                CommandText = string.Join(" ", args)
            });

            var result = await _processService.ExecuteDetailedAsync(request);
            var combinedOutput = RCloneJobRunStats.CombineOutput(result.Output, result.Error);
            var stats = RCloneJobRunStats.Parse(result.Output, result.Error, effectiveDryRun);
            var summary = stats.FormatSummary(job.Name, result.IsSuccess);

            job.LastStatus = result.IsSuccess ? RCloneJobStatus.Success : RCloneJobStatus.Failed;
            job.LastError = result.IsSuccess
                ? null
                : FirstNonEmpty(result.Error, result.Output, "rclone returned a non-zero exit code.");
            job.LastRun = DateTime.Now;
            job.LastWasDryRun = stats.DryRun;
            job.LastResultSummary = summary;
            job.LastCommandText = result.CommandText;
            job.LastOutput = RCloneJobRunStats.TakeTail(combinedOutput);
            job.LastDeletedCount = stats.DeletedFiles;

            await _jobStorageService.SaveJobsAsync(Jobs.ToList());

            var historyEntry = new AppLogEntry
            {
                Timestamp = result.FinishedAt,
                Severity = result.IsSuccess ? AppLogSeverity.Info : AppLogSeverity.Error,
                Category = "Job Run",
                Operation = job.Operation.ToString(),
                Message = summary,
                CommandText = result.CommandText,
                OutputSnippet = RCloneJobRunStats.TakeTail(result.Output),
                ErrorSnippet = RCloneJobRunStats.TakeTail(result.Error),
                ExitCode = result.ExitCode,
                JobId = job.Id,
                JobName = job.Name
            };

            await _appLogService.AddRunHistoryEntryAsync(historyEntry);
            _appLogService.AddSessionEntry(new AppLogEntry
            {
                Timestamp = historyEntry.Timestamp,
                Severity = historyEntry.Severity,
                Category = historyEntry.Category,
                Operation = historyEntry.Operation,
                Message = historyEntry.Message,
                CommandText = historyEntry.CommandText,
                OutputSnippet = historyEntry.OutputSnippet,
                ErrorSnippet = historyEntry.ErrorSnippet,
                ExitCode = historyEntry.ExitCode,
                JobId = historyEntry.JobId,
                JobName = historyEntry.JobName
            });

            StatusMessage = summary;
        }
        catch (Exception ex)
        {
            job.LastStatus = RCloneJobStatus.Failed;
            job.LastError = ex.Message;
            job.LastRun = DateTime.Now;
            job.LastResultSummary = $"Job '{job.Name}' failed before completion: {ex.Message}";
            job.LastOutput = ex.ToString();
            await _jobStorageService.SaveJobsAsync(Jobs.ToList());

            var failureEntry = new AppLogEntry
            {
                Severity = AppLogSeverity.Error,
                Category = "Job",
                Operation = job.Operation.ToString(),
                JobId = job.Id,
                JobName = job.Name,
                Message = job.LastResultSummary ?? ex.Message,
                ErrorSnippet = ex.Message
            };
            _appLogService.AddSessionEntry(failureEntry);
            await _appLogService.AddRunHistoryEntryAsync(failureEntry);
            StatusMessage = job.LastResultSummary;
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void OpenHistory()
    {
        OpenJobHistoryRequested?.Invoke(SelectedJob?.Id);
    }

    [RelayCommand]
    private async Task ImportFromBatchFileAsync(string filePath)
    {
        var result = _batchImportService.ImportFromFile(filePath);

        foreach (var job in result.Jobs)
        {
            if (Jobs.Any(existing => string.Equals(existing.Name, job.Name, StringComparison.OrdinalIgnoreCase)))
                job.Name = BuildUniqueJobName(job.Name);

            Jobs.Add(job);
        }

        if (result.Jobs.Count > 0)
        {
            SortJobs();
            await _jobStorageService.SaveJobsAsync(Jobs.ToList());
            OnPropertyChanged(nameof(HasJobs));
            SelectedJob = result.Jobs[0];
        }

        var parts = new List<string>();
        if (result.Jobs.Count > 0)
            parts.Add($"Imported {result.Jobs.Count} job{(result.Jobs.Count > 1 ? "s" : "")}");
        if (result.SkippedLines.Count > 0)
            parts.Add($"skipped {result.SkippedLines.Count} unsupported line{(result.SkippedLines.Count > 1 ? "s" : "")}");

        StatusMessage = parts.Count > 0 ? string.Join(", ", parts) : "No rclone commands found in file";
        _appLogService.AddSessionEntry(new AppLogEntry
        {
            Category = "Import",
            Operation = "Batch Import",
            Message = StatusMessage ?? "Batch import completed."
        });
    }

    private string? ValidateJob(RCloneJob job, bool isRunValidation)
    {
        if (string.IsNullOrWhiteSpace(job.Name))
            return "Job name is required.";

        if (Jobs.Any(existing =>
            existing.Id != job.Id &&
            string.Equals(existing.Name, job.Name, StringComparison.OrdinalIgnoreCase)))
            return $"A job named '{job.Name}' already exists.";

        if (string.IsNullOrWhiteSpace(job.SourcePath))
            return "A source path is required.";

        if (job.SourceIsRemote && string.IsNullOrWhiteSpace(job.SourceRemoteName))
            return "A source remote name is required when the source is remote.";

        if (job.Operation != RCloneOperation.Delete)
        {
            if (string.IsNullOrWhiteSpace(job.DestinationPath))
                return "A destination path is required.";
            if (job.DestinationIsRemote && string.IsNullOrWhiteSpace(job.DestinationRemoteName))
                return "A destination remote name is required when the destination is remote.";
        }

        if (job.Transfers <= 0)
            return "Transfers must be greater than zero.";

        if (job.CreateLogFile && string.IsNullOrWhiteSpace(job.LogFilePath))
            return "A log file path is required when log file creation is enabled.";

        if (isRunValidation && string.IsNullOrWhiteSpace(_settingsService.Load().RCloneExePath))
            return "Configure rclone in Settings before running jobs.";

        return null;
    }

    internal static List<string> BuildRCloneArgs(RCloneJob job, bool effectiveDryRun)
    {
        var args = new List<string> { job.Operation.ToString().ToLowerInvariant() };

        var source = ComposePath(job.SourceIsRemote, job.SourceRemoteName, job.SourcePath);
        args.Add(source);

        if (job.Operation != RCloneOperation.Delete)
            args.Add(ComposePath(job.DestinationIsRemote, job.DestinationRemoteName, job.DestinationPath));

        if (!string.IsNullOrEmpty(job.MinAge))
        {
            args.Add("--min-age");
            args.Add(job.MinAge);
        }

        if (effectiveDryRun &&
            !job.ExtraFlags.Any(flag => string.Equals(flag, "--dry-run", StringComparison.OrdinalIgnoreCase)))
        {
            args.Add("--dry-run");
        }

        foreach (var flag in job.ExtraFlags.Where(flag => !string.IsNullOrWhiteSpace(flag)))
            args.Add(flag);

        if (job.CreateLogFile && !string.IsNullOrEmpty(job.LogFilePath))
        {
            args.Add("--log-file");
            args.Add(job.LogFilePath);
        }

        switch (job.Verbosity)
        {
            case RCloneVerbosity.Quiet:
                args.Add("-q");
                break;
            case RCloneVerbosity.Verbose:
                args.Add("-v");
                break;
            case RCloneVerbosity.VeryVerbose:
                args.Add("-vv");
                break;
        }

        foreach (var pattern in job.IncludePatterns)
        {
            args.Add("--include");
            args.Add(pattern);
        }

        foreach (var pattern in job.ExcludePatterns)
        {
            args.Add("--exclude");
            args.Add(pattern);
        }

        return args;
    }

    private static string ComposePath(bool isRemote, string? remoteName, string path)
    {
        return isRemote && !string.IsNullOrWhiteSpace(remoteName)
            ? $"{remoteName}:{path}"
            : path;
    }

    internal static string? ValidateRename(IEnumerable<RCloneJob> jobs, RCloneJob job, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
            return "Job name is required.";

        if (jobs.Any(existing =>
            existing.Id != job.Id &&
            string.Equals(existing.Name, newName, StringComparison.OrdinalIgnoreCase)))
        {
            return $"A job named '{newName}' already exists.";
        }

        return null;
    }

    internal static void ApplyRename(RCloneJob job, string newName)
    {
        var oldName = job.Name;
        job.Name = newName.Trim();
        if (job.CreateLogFile &&
            string.Equals(job.LogFilePath, BuildLogFilePath(oldName), StringComparison.OrdinalIgnoreCase))
        {
            job.LogFilePath = BuildLogFilePath(job.Name);
        }
    }

    private static RCloneJob CopyJob(RCloneJob job)
    {
        return new RCloneJob
        {
            Id = job.Id,
            Name = job.Name,
            Operation = job.Operation,
            SourcePath = job.SourcePath,
            SourceIsRemote = job.SourceIsRemote,
            SourceRemoteName = job.SourceRemoteName,
            DestinationPath = job.DestinationPath,
            DestinationIsRemote = job.DestinationIsRemote,
            DestinationRemoteName = job.DestinationRemoteName,
            Transfers = job.Transfers,
            CreateLogFile = job.CreateLogFile,
            LogFilePath = job.LogFilePath,
            Verbosity = job.Verbosity,
            DryRun = job.DryRun,
            IncludePatterns = new List<string>(job.IncludePatterns),
            ExcludePatterns = new List<string>(job.ExcludePatterns),
            MinAge = job.MinAge,
            ExtraFlags = new List<string>(job.ExtraFlags),
            IsScheduled = job.IsScheduled,
            ScheduleCron = job.ScheduleCron,
            LastRun = job.LastRun,
            LastStatus = job.LastStatus,
            LastError = job.LastError,
            LastWasDryRun = job.LastWasDryRun,
            LastResultSummary = job.LastResultSummary,
            LastCommandText = job.LastCommandText,
            LastOutput = job.LastOutput,
            LastDeletedCount = job.LastDeletedCount
        };
    }

    internal static string BuildLogFilePath(string jobName)
    {
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "EZRClone", "Logs");
        var fileName = string.Join("_", jobName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "job";
        return Path.Combine(logDirectory, $"{fileName}.log");
    }

    private string BuildUniqueJobName(string seed)
    {
        var name = seed;
        var counter = 2;
        while (Jobs.Any(job => string.Equals(job.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            name = $"{seed} {counter}";
            counter++;
        }

        return name;
    }

    private void SortJobs()
    {
        Jobs = new ObservableCollection<RCloneJob>(Jobs.OrderBy(j => j.Name, StringComparer.OrdinalIgnoreCase));
    }

    private static string FirstNonEmpty(params string[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
    }
}
