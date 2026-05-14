using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Shell;
using System.Xml.Linq;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SolutionBrowser;

public partial class MainWindow : Window
{
    private const string LibSolutionRoot = @"C:\FUCHS_YK\FunctionalBlocks";
    private const string AppSolutionRoot = @"C:\FUCHS_YK\Projects";
    private const string CompileOrderWorkbook = @"C:\Users\Administrator\Desktop\编译顺序.xlsx";
    private const string MsBuildPath = @"C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe";
    private const string UnifiedBinPath = @"C:\Program Files\Siemens\SimaticIT\Unified\bin";
    private const string ReferenceManagerTargetsPath = @"C:\Program Files\Siemens\SimaticIT\Unified\bin\Siemens.SimaticIt.ReferenceManager.targets";
    private const string OAuthClientBasicToken = "czZCaGRSa3F0MzpnWDFmQmF0M2JW";
    private const string PublishPlantId = "WT";
    private const string PublishHostName = "EXPR2407";

    private static readonly HttpClient HttpClient = new();

    private readonly Dictionary<string, SolutionItem> _solutionsByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _nameAliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _libLevels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _dependencies = new(StringComparer.OrdinalIgnoreCase);

    private List<SolutionItem> _libSolutions = [];
    private List<SolutionItem> _appSolutions = [];
    private List<SolutionItem> _publishApps = [];
    private readonly List<PublishStageItem> _publishStages =
    [
        new("Reload App"),
        new("Build Solution"),
        new("Stop Host"),
        new("Deploy"),
        new("Update Database"),
        new("Start Host")
    ];

    public MainWindow()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PasswordBox.Password = "EXPR@2407";
        PublishStagesControl.ItemsSource = _publishStages;
        LoadSolutions();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        LoadSolutions();
    }

    private async void BuildButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedLibs = _libSolutions.Where(solution => solution.IsChecked).ToList();
        var selectedApps = _appSolutions.Where(solution => solution.IsChecked).ToList();

        if (selectedLibs.Count == 0 && selectedApps.Count == 0)
        {
            MessageBox.Show(this, "Please check at least one solution to build.", "Build", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var libsToBuild = selectedLibs
            .OrderBy(item => _libLevels.TryGetValue(item.Name, out var level) ? level : int.MaxValue)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var appsToBuild = selectedApps
            .OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var buildPlan = libsToBuild.Concat(appsToBuild).ToList();
        if (buildPlan.Count == 0)
        {
            MessageBox.Show(this, "No buildable solution was found for the current selection.", "Build", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        BuildButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        BuildLogTextBox.Clear();
        ResetBuildProgress();
        AppendLog($"Build started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        AppendLog($"Build order: {string.Join(" -> ", buildPlan.Select(item => item.Name))}");

        try
        {
            var totalSteps = buildPlan.Count * 2;
            var completedSteps = 0;
            foreach (var solution in buildPlan)
            {
                AppendLog("");
                AppendLog($"==== {solution.Name} ====");
                SetBuildProgress(completedSteps, totalSteps, $"Restoring {solution.Name}...");
                AppendLog($"Restore packages: {solution.Path}");
                var restoreCode = await RestoreReferenceManagerPackagesAsync(solution);

                if (restoreCode != 0)
                {
                    AppendLog($"Restore failed for {solution.Name}. Exit code: {restoreCode}");
                    StatusText.Text = $"Build failed during restore: {solution.Name}";
                    SetBuildFailedProgress();
                    return;
                }

                completedSteps++;
                SetBuildProgress(completedSteps, totalSteps, $"Building {solution.Name}...");
                AppendLog($"Rebuild: {solution.Path}");
                var buildCode = await RunProcessAsync(MsBuildPath, [
                    solution.Path,
                    "/t:Rebuild",
                    "/p:Configuration=Debug",
                    "/p:Platform=Any CPU",
                    "/v:minimal"
                ], Path.GetDirectoryName(solution.Path)!);

                if (buildCode != 0)
                {
                    AppendLog($"Rebuild failed for {solution.Name}. Exit code: {buildCode}");
                    StatusText.Text = $"Build failed: {solution.Name}";
                    SetBuildFailedProgress();
                    return;
                }

                completedSteps++;
                SetBuildProgress(completedSteps, totalSteps, $"Completed {solution.Name}");
            }

            AppendLog("");
            AppendLog($"Build completed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            StatusText.Text = $"Build completed. {buildPlan.Count} solution(s) built.";
            SetBuildCompletedProgress();
        }
        catch (Exception ex)
        {
            AppendLog(ex.ToString());
            StatusText.Text = "Build failed.";
            SetBuildFailedProgress();
            MessageBox.Show(this, ex.Message, "Build failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            BuildButton.IsEnabled = true;
            RefreshButton.IsEnabled = true;
        }
    }

    private async void PublishButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedApps = _publishApps.Where(solution => solution.IsPublishChecked).ToList();
        if (selectedApps.Count == 0)
        {
            MessageBox.Show(this, "Please check at least one App to publish.", "Publish", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        PublishButton.IsEnabled = false;
        RefreshButton.IsEnabled = false;
        PublishLogTextBox.Clear();
        ResetPublishStages();
        AppendPublishLog($"Publish started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        try
        {
            var token = await GetAccessTokenAsync();
            AppendPublishLog("Token acquired.");
            var initialStatus = await GetHostStatusAsync(token);
            SetHostStatus(initialStatus);

            StartStage("Reload App");
            for (var index = 0; index < selectedApps.Count; index++)
            {
                var app = selectedApps[index];
                if (string.IsNullOrWhiteSpace(app.AppName))
                {
                    AppendPublishLog($"Skipped {app.Name}: AppName could not be resolved from Project.config.");
                    continue;
                }

                PublishStatusText.Text = $"Publishing {app.Name} ({index + 1}/{selectedApps.Count})";
                AppendPublishLog("");
                AppendPublishLog($"==== {app.Name} ====");
                AppendPublishLog($"AppName: {app.AppName}");

                await ExecuteCommandAsync(token, "sit-svc/engineering/odata/ReloadSolutionAppCommand", new
                {
                    command = new
                    {
                        AppName = app.AppName
                    }
                });
            }
            CompleteStage("Reload App");

            StartStage("Build Solution");
            PublishStatusText.Text = "Building solution package...";
            await ExecuteCommandAsync(token, "sit-svc/engineering/odata/BuildSolutionPackageCommand", new
            {
                command = new
                {
                    ForceBuild = false,
                    MinificationEnabled = true,
                    PlantId = PublishPlantId
                }
            });
            CompleteStage("Build Solution");

            if (initialStatus.IsStarted)
            {
                StartStage("Stop Host");
                PublishStatusText.Text = "Stopping host...";
                await ExecuteCommandAsync(token, "sit-svc/administration/odata/StopCommand", new
                {
                    command = new
                    {
                        HostName = PublishHostName,
                        Reason = "reason not specified",
                        Restart = false,
                        PlantId = PublishPlantId
                    }
                });
                await PollHostStatusAsync(token, status => status.CanDeploy, "Waiting for host to stop");
                CompleteStage("Stop Host");
            }
            else if (initialStatus.IsStopping)
            {
                StartStage("Stop Host");
                AppendPublishLog($"Host is already stopping ({initialStatus.Summary}). Waiting for Stopped before deploy.");
                await PollHostStatusAsync(token, status => status.CanDeploy, "Waiting for host to stop");
                CompleteStage("Stop Host");
            }
            else if (!initialStatus.CanDeploy)
            {
                StartStage("Stop Host");
                AppendPublishLog($"Host is not in a deployable stopped state yet ({initialStatus.Summary}). Waiting for Stopped before deploy.");
                await PollHostStatusAsync(token, status => status.CanDeploy, "Waiting for host to stop");
                CompleteStage("Stop Host");
            }
            else
            {
                AppendPublishLog($"Host is already stopped ({initialStatus.Summary}). StopCommand skipped.");
                SkipStage("Stop Host");
            }

            StartStage("Deploy");
            PublishStatusText.Text = "Running deploy pre-checks...";
            await ExecuteCommandAsync(token, "sit-svc/administration/odata/PreChecksForDeployCommand", new
            {
                command = new
                {
                    HostName = PublishHostName,
                    PlantId = PublishPlantId
                }
            });

            PublishStatusText.Text = "Deploying...";
            await ExecuteCommandAsync(token, "sit-svc/administration/odata/DeployCommand", new
            {
                command = new
                {
                    HostName = PublishHostName,
                    PlantId = PublishPlantId
                }
            });
            await PollHostStatusAsync(token, status => !status.IsDeploying, "Deploying");
            CompleteStage("Deploy");

            StartStage("Update Database");
            PublishStatusText.Text = "Updating database...";
            var databaseUpdated = await TryExecuteCommandAsync(token, "sit-svc/administration/odata/ScaffoldDatabaseCommand", new
            {
                command = new
                {
                    HostName = PublishHostName,
                    PlantId = PublishPlantId
                }
            });
            if (databaseUpdated)
            {
                CompleteStage("Update Database");
            }
            else
            {
                AppendPublishLog("ScaffoldDatabaseCommand failed or was not required. Database update skipped.");
                SkipStage("Update Database");
            }

            StartStage("Start Host");
            PublishStatusText.Text = "Starting host...";
            await ExecuteCommandAsync(token, "sit-svc/administration/odata/StartCommand", new
            {
                command = new
                {
                    HostName = PublishHostName,
                    Reason = "reason not specified",
                    PlantId = PublishPlantId
                }
            });
            await PollHostStatusAsync(token, status => status.IsStarted, "Waiting for host to start");
            CompleteStage("Start Host");

            PublishStatusText.Text = $"Publish completed. {selectedApps.Count} App(s) processed.";
            AppendPublishLog("");
            AppendPublishLog($"Publish completed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        }
        catch (Exception ex)
        {
            PublishStatusText.Text = "Publish failed.";
            AppendPublishLog(ex.ToString());
            MessageBox.Show(this, ex.Message, "Publish failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            PublishButton.IsEnabled = true;
            RefreshButton.IsEnabled = true;
        }
    }

    private async void LoadPublishAppsButton_Click(object sender, RoutedEventArgs e)
    {
        LoadPublishAppsButton.IsEnabled = false;
        PublishButton.IsEnabled = false;
        PublishLogTextBox.Clear();
        AppendPublishLog($"Loading Apps: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        try
        {
            var token = await GetAccessTokenAsync();
            AppendPublishLog("Token acquired.");

            var appsUrl = BuildUrl("sit-svc/engineering/odata/RetrieveSolutionAppsFunction(function=@x)?@x=%7B%7D");
            AppendPublishLog($"GET {appsUrl}");

            using var request = new HttpRequestMessage(HttpMethod.Get, appsUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await HttpClient.SendAsync(request);
            var responseBody = await response.Content.ReadAsStringAsync();

            AppendPublishLog($"Status: {(int)response.StatusCode} {response.ReasonPhrase}");
            if (!response.IsSuccessStatusCode)
            {
                if (!string.IsNullOrWhiteSpace(responseBody))
                {
                    AppendPublishLog(responseBody);
                }
                PublishStatusText.Text = "Load Apps failed.";
                return;
            }

            _publishApps = ParseSolutionApps(responseBody);
            PublishAppsList.ItemsSource = _publishApps;
            PublishAppCountText.Text = $"{_publishApps.Count} item(s)";
            PublishStatusText.Text = $"Loaded {_publishApps.Count} App(s).";
            AppendPublishLog($"Loaded {_publishApps.Count} App(s).");
        }
        catch (Exception ex)
        {
            PublishStatusText.Text = "Load Apps failed.";
            AppendPublishLog(ex.ToString());
            MessageBox.Show(this, ex.Message, "Load Apps failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            LoadPublishAppsButton.IsEnabled = true;
            PublishButton.IsEnabled = true;
        }
    }

    private async Task<string> ExecuteCommandAsync(string token, string relativePath, object payload, bool logRequest = true)
    {
        var url = BuildUrl(relativePath);
        var json = JsonSerializer.Serialize(payload);
        if (logRequest)
        {
            AppendPublishLog("");
            AppendPublishLog($"POST {url}");
            AppendPublishLog(json);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = await HttpClient.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();
        if (logRequest)
        {
            AppendPublishLog($"Status: {(int)response.StatusCode} {response.ReasonPhrase}");
            if (!string.IsNullOrWhiteSpace(responseBody))
            {
                AppendPublishLog(responseBody);
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Command failed: {relativePath}");
        }

        return responseBody;
    }

    private async Task<bool> TryExecuteCommandAsync(string token, string relativePath, object payload)
    {
        try
        {
            await ExecuteCommandAsync(token, relativePath, payload);
            return true;
        }
        catch (Exception ex)
        {
            AppendPublishLog($"{relativePath} skipped: {ex.Message}");
            return false;
        }
    }

    private async Task<HostStatus> GetHostStatusAsync(string token)
    {
        await ExecuteCommandAsync(token, "sit-svc/administration/odata/GetHostsInfoCommand", new
        {
            command = new
            {
                HostNames = Array.Empty<string>(),
                PlantId = PublishPlantId
            }
        }, logRequest: false);

        var monitoringUrl = BuildUrl($"sit-svc/monitoring?PlantId={Uri.EscapeDataString(PublishPlantId)}");

        using var request = new HttpRequestMessage(HttpMethod.Get, monitoringUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await HttpClient.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("Failed to read monitoring status.");
        }

        return ParseHostStatus(responseBody);
    }

    private async Task PollHostStatusAsync(string token, Func<HostStatus, bool> isComplete, string activity)
    {
        var deadline = DateTime.UtcNow.AddMinutes(20);
        while (DateTime.UtcNow < deadline)
        {
            var status = await GetHostStatusAsync(token);
            SetHostStatus(status);
            PublishStatusText.Text = $"{activity}: {status.Summary}";

            if (isComplete(status))
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(5));
        }

        throw new TimeoutException($"{activity} timed out.");
    }

    private void SetHostStatus(HostStatus status)
    {
        HostStatusText.Text = $"Host {status.Name}: Internal={status.InternalStatus}, Logical={status.LogicalStatus}, Monitoring={status.MonitoringStatus}";
        AppendPublishLog($"Host status: {status.Summary}");
    }

    private void ResetPublishStages()
    {
        foreach (var stage in _publishStages)
        {
            stage.State = PublishStageState.Pending;
        }
    }

    private void StartStage(string name)
    {
        SetStage(name, PublishStageState.Running);
    }

    private void CompleteStage(string name)
    {
        SetStage(name, PublishStageState.Completed);
    }

    private void SkipStage(string name)
    {
        SetStage(name, PublishStageState.Skipped);
    }

    private void SetStage(string name, PublishStageState state)
    {
        var stage = _publishStages.FirstOrDefault(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (stage is not null)
        {
            stage.State = state;
        }
    }

    private static HostStatus ParseHostStatus(string responseBody)
    {
        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;
        var hosts = FindProperty(root, "Hosts");
        if (hosts.ValueKind != JsonValueKind.Array)
        {
            return new HostStatus(PublishHostName, "", "", "");
        }

        foreach (var host in hosts.EnumerateArray())
        {
            var name = GetFirstStringProperty(host, "Name") ?? "";
            if (!name.Equals(PublishHostName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return new HostStatus(
                name,
                GetFirstStringProperty(host, "InternalStatus") ?? "",
                GetFirstStringProperty(host, "LogicalStatus") ?? "",
                GetFirstStringProperty(host, "MonitoringStatus") ?? "");
        }

        return new HostStatus(PublishHostName, "", "", "");
    }

    private static JsonElement FindProperty(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals(propertyName))
                {
                    return property.Value;
                }

                var nested = FindProperty(property.Value, propertyName);
                if (nested.ValueKind != JsonValueKind.Undefined)
                {
                    return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindProperty(item, propertyName);
                if (nested.ValueKind != JsonValueKind.Undefined)
                {
                    return nested;
                }
            }
        }

        return default;
    }

    private static bool ShouldRunScaffoldDatabase(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return false;
        }

        return responseBody.Contains("ScaffoldDatabase", StringComparison.OrdinalIgnoreCase)
               || responseBody.Contains("DatabaseUpdate", StringComparison.OrdinalIgnoreCase)
               || responseBody.Contains("Database Upgrade", StringComparison.OrdinalIgnoreCase)
               || responseBody.Contains("RequiresDatabase", StringComparison.OrdinalIgnoreCase);
    }

    private void ResetBuildProgress()
    {
        BuildProgressBar.Value = 0;
        BuildProgressBar.IsIndeterminate = false;
        BuildTaskbarProgress.ProgressState = TaskbarItemProgressState.Normal;
        BuildTaskbarProgress.ProgressValue = 0;
    }

    private void SetBuildProgress(int completedSteps, int totalSteps, string status)
    {
        var progress = totalSteps == 0 ? 0 : Math.Clamp((double)completedSteps / totalSteps, 0, 1);
        BuildProgressBar.IsIndeterminate = false;
        BuildProgressBar.Value = progress * 100;
        BuildTaskbarProgress.ProgressState = TaskbarItemProgressState.Normal;
        BuildTaskbarProgress.ProgressValue = progress;
        StatusText.Text = $"{status} ({completedSteps}/{totalSteps})";
    }

    private void SetBuildCompletedProgress()
    {
        BuildProgressBar.IsIndeterminate = false;
        BuildProgressBar.Value = 100;
        BuildTaskbarProgress.ProgressState = TaskbarItemProgressState.Normal;
        BuildTaskbarProgress.ProgressValue = 1;
    }

    private void SetBuildFailedProgress()
    {
        BuildProgressBar.IsIndeterminate = false;
        BuildTaskbarProgress.ProgressState = TaskbarItemProgressState.Error;
    }

    private async Task<int> RestoreReferenceManagerPackagesAsync(SolutionItem solution)
    {
        var solutionDirectory = Path.GetDirectoryName(solution.Path)!;
        var packagesReferencePath = Path.Combine(solutionDirectory, "packages.reference");
        if (!File.Exists(packagesReferencePath))
        {
            AppendLog($"packages.reference not found. Skipping Reference Manager restore: {packagesReferencePath}");
            return 0;
        }

        var beforeRestore = GetPackageSnapshots(solutionDirectory);
        var restoreCode = await RunProcessAsync(MsBuildPath, [
            ReferenceManagerTargetsPath,
            "/t:RestoreSimaticITUAFPackage",
            $"/p:SITUnifiedVSToolingPlatformBin={UnifiedBinPath}",
            $"/p:ReferenceManagerSolutionDirectory={EnsureTrailingSlash(solutionDirectory)}",
            "/p:ReferenceManagerPackageInfoFileName=packages.reference",
            "/v:minimal"
        ], solutionDirectory);

        if (restoreCode == 0)
        {
            var afterRestore = GetPackageSnapshots(solutionDirectory);
            var packagesByFolder = ReadReferencePackages(packagesReferencePath)
                .GroupBy(package => GetPackageFolderName(package), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

            var updatedPackages = afterRestore.Values
                .Where(after => !beforeRestore.TryGetValue(after.FolderName, out var before) || before.Signature != after.Signature)
                .OrderBy(package => package.FolderName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (updatedPackages.Count == 0)
            {
                AppendLog("No reference packages were updated.");
            }
            else
            {
                foreach (var packageSnapshot in updatedPackages)
                {
                    if (packagesByFolder.TryGetValue(packageSnapshot.FolderName, out var package))
                    {
                        AppendLog($"Updated package: {package.Name} {package.Version} ({package.Type})");
                    }
                    else
                    {
                        AppendLog($"Updated package: {packageSnapshot.FolderName}");
                    }
                }
            }
        }

        return restoreCode;
    }

    private void LoadSolutions()
    {
        _libSolutions = GetSolutions(LibSolutionRoot, SolutionKind.Lib).ToList();
        _appSolutions = GetSolutions(AppSolutionRoot, SolutionKind.App).ToList();
        foreach (var appSolution in _appSolutions)
        {
            appSolution.AppName = ResolveAppName(appSolution);
        }
        _publishApps = [];

        _solutionsByName.Clear();
        _nameAliases.Clear();
        foreach (var solution in _libSolutions.Concat(_appSolutions))
        {
            _solutionsByName[solution.Name] = solution;
            AddAlias(solution.Name, solution.Name);
            if (solution.Name.EndsWith("Service", StringComparison.OrdinalIgnoreCase))
            {
                AddAlias($"{solution.Name}s", solution.Name);
            }
        }

        LoadCompileOrder();

        LibSolutionsList.ItemsSource = _libSolutions;
        AppSolutionsList.ItemsSource = _appSolutions;
        PublishAppsList.ItemsSource = _publishApps;

        LibCountText.Text = $"{_libSolutions.Count} item(s)";
        AppCountText.Text = $"{_appSolutions.Count} item(s)";
        PublishAppCountText.Text = "0 item(s)";
        StatusText.Text = $"Last refreshed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}";
        PublishStatusText.Text = "Click Load Apps to retrieve publishable Apps.";
        HostStatusText.Text = "";
    }

    private void LoadCompileOrder()
    {
        _libLevels.Clear();
        _dependencies.Clear();

        if (!File.Exists(CompileOrderWorkbook))
        {
            AppendLog($"Compile order workbook not found: {CompileOrderWorkbook}");
            return;
        }

        string? currentLib = null;
        string? currentApp = null;

        foreach (var row in ReadWorkbookRows(CompileOrderWorkbook).Where(row => row.Number > 1))
        {
            var libName = GetCell(row.Cells, 1);
            var libDep = GetCell(row.Cells, 2);
            var libDepLevel = GetIntCell(row.Cells, 3, 1);
            var libLevel = GetIntCell(row.Cells, 4, 1);

            if (!string.IsNullOrWhiteSpace(libName))
            {
                currentLib = ResolveName(libName) ?? libName;
                _libLevels[currentLib] = libLevel;
                AddAlias(libName, currentLib);
            }

            if (!string.IsNullOrWhiteSpace(libDep) && !string.IsNullOrWhiteSpace(currentLib))
            {
                var dependency = ResolveName(libDep) ?? libDep;
                _libLevels.TryAdd(dependency, libDepLevel);
                AddDependency(currentLib, dependency);
            }

            var appName = GetCell(row.Cells, 7);
            var appDep = GetCell(row.Cells, 8);
            var appDepLevel = GetIntCell(row.Cells, 9, 1);

            if (!string.IsNullOrWhiteSpace(appName))
            {
                currentApp = ResolveName(appName) ?? appName;
                AddAlias(appName, currentApp);
            }

            if (!string.IsNullOrWhiteSpace(appDep) && !string.IsNullOrWhiteSpace(currentApp))
            {
                var dependency = ResolveName(appDep) ?? appDep;
                _libLevels.TryAdd(dependency, appDepLevel);
                AddDependency(currentApp, dependency);
            }
        }
    }

    private IEnumerable<string> GetDependencyClosure(string name)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Visit(name);
        return result;

        void Visit(string target)
        {
            if (!_dependencies.TryGetValue(target, out var directDependencies))
            {
                return;
            }

            foreach (var dependency in directDependencies)
            {
                if (result.Add(dependency))
                {
                    Visit(dependency);
                }
            }
        }
    }

    private async Task<int> RunProcessAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory)
    {
        if (!File.Exists(fileName))
        {
            throw new FileNotFoundException("MSBuild was not found.", fileName);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, args) =>
        {
            if (!string.IsNullOrWhiteSpace(args.Data))
            {
                Dispatcher.Invoke(() => AppendLog(args.Data));
            }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (!string.IsNullOrWhiteSpace(args.Data))
            {
                Dispatcher.Invoke(() => AppendLog(args.Data));
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    private static IEnumerable<ReferencePackage> ReadReferencePackages(string packagesReferencePath)
    {
        XDocument document;
        try
        {
            document = XDocument.Load(packagesReferencePath);
        }
        catch
        {
            yield break;
        }

        var packageElements = document
            .Descendants()
            .Where(element => element.Name.LocalName is "functionalblock" or "reference")
            .Select(element => new ReferencePackage(
                NormalizeName(element.Elements().FirstOrDefault(child => child.Name.LocalName == "name")?.Value ?? ""),
                NormalizeName(element.Elements().FirstOrDefault(child => child.Name.LocalName == "version")?.Value ?? ""),
                NormalizeName(element.Elements().FirstOrDefault(child => child.Name.LocalName == "type")?.Value ?? "")))
            .Where(package => !string.IsNullOrWhiteSpace(package.Name))
            .DistinctBy(package => $"{package.Name}|{package.Version}|{package.Type}")
            .OrderBy(package => package.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(package => package.Version, StringComparer.OrdinalIgnoreCase);

        foreach (var package in packageElements)
        {
            yield return package;
        }
    }

    private static Dictionary<string, PackageSnapshot> GetPackageSnapshots(string solutionDirectory)
    {
        var packageDirectory = Path.Combine(solutionDirectory, "SimaticITPackages");
        if (!Directory.Exists(packageDirectory))
        {
            return new Dictionary<string, PackageSnapshot>(StringComparer.OrdinalIgnoreCase);
        }

        return Directory.EnumerateDirectories(packageDirectory)
            .Select(CreatePackageSnapshot)
            .ToDictionary(snapshot => snapshot.FolderName, snapshot => snapshot, StringComparer.OrdinalIgnoreCase);
    }

    private static PackageSnapshot CreatePackageSnapshot(string packagePath)
    {
        long totalLength = 0;
        var fileCount = 0;
        var latestWriteTime = Directory.GetLastWriteTimeUtc(packagePath).Ticks;

        foreach (var filePath in Directory.EnumerateFiles(packagePath, "*", SearchOption.AllDirectories))
        {
            var fileInfo = new FileInfo(filePath);
            totalLength += fileInfo.Length;
            fileCount++;
            if (fileInfo.LastWriteTimeUtc.Ticks > latestWriteTime)
            {
                latestWriteTime = fileInfo.LastWriteTimeUtc.Ticks;
            }
        }

        var folderName = Path.GetFileName(packagePath);
        var signature = $"{fileCount}|{totalLength}|{latestWriteTime}";
        return new PackageSnapshot(folderName, signature);
    }

    private static string GetPackageFolderName(ReferencePackage package)
    {
        return $"{package.Name}_{package.Version}";
    }

    private static string EnsureTrailingSlash(string path)
    {
        return path.EndsWith(Path.DirectorySeparatorChar) || path.EndsWith(Path.AltDirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;
    }

    private void AddDependency(string target, string dependency)
    {
        if (!_dependencies.TryGetValue(target, out var dependencies))
        {
            dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _dependencies[target] = dependencies;
        }

        if (_solutionsByName.ContainsKey(dependency))
        {
            dependencies.Add(dependency);
        }
    }

    private void AddAlias(string alias, string canonicalName)
    {
        var normalized = NormalizeName(alias);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            _nameAliases[normalized] = canonicalName;
        }
    }

    private string? ResolveName(string name)
    {
        var normalized = NormalizeName(name);
        if (_nameAliases.TryGetValue(normalized, out var canonicalName))
        {
            return canonicalName;
        }

        if (normalized.EndsWith("s", StringComparison.OrdinalIgnoreCase)
            && _nameAliases.TryGetValue(normalized[..^1], out canonicalName))
        {
            return canonicalName;
        }

        return _solutionsByName.ContainsKey(normalized) ? normalized : null;
    }

    private static IEnumerable<SolutionItem> GetSolutions(string rootPath, SolutionKind kind)
    {
        if (!Directory.Exists(rootPath))
        {
            return [];
        }

        return Directory.EnumerateFiles(rootPath, "*.sln", SearchOption.AllDirectories)
            .Select(path => new SolutionItem(Path.GetFileNameWithoutExtension(path), path, kind))
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private static List<WorkbookRow> ReadWorkbookRows(string workbookPath)
    {
        using var archive = ZipFile.OpenRead(workbookPath);
        var sharedStrings = ReadSharedStrings(archive);
        var workbookEntry = archive.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("workbook.xml was not found.");
        var relationshipsEntry = archive.GetEntry("xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException("workbook relationships were not found.");

        var workbook = LoadXml(workbookEntry);
        var relationships = LoadXml(relationshipsEntry);
        XNamespace relNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace docRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        var relMap = relationships.Root!
            .Elements(relNs + "Relationship")
            .ToDictionary(element => element.Attribute("Id")!.Value, element => element.Attribute("Target")!.Value);

        var firstSheet = workbook.Descendants()
            .First(element => element.Name.LocalName == "sheet");
        var relationId = firstSheet.Attribute(docRelNs + "id")!.Value;
        var sheetPath = $"xl/{relMap[relationId].Replace('\\', '/')}";
        var sheetEntry = archive.GetEntry(sheetPath) ?? throw new InvalidDataException($"Worksheet was not found: {sheetPath}");
        var sheet = LoadXml(sheetEntry);

        return sheet.Descendants()
            .Where(element => element.Name.LocalName == "row")
            .Select(row => new WorkbookRow(
                int.Parse(row.Attribute("r")!.Value),
                row.Elements()
                    .Where(cell => cell.Name.LocalName == "c")
                    .Select(cell => new
                    {
                        Column = GetColumnIndex(cell.Attribute("r")!.Value),
                        Value = ReadCellValue(cell, sharedStrings)
                    })
                    .Where(cell => !string.IsNullOrWhiteSpace(cell.Value))
                    .ToDictionary(cell => cell.Column, cell => NormalizeName(cell.Value))))
            .ToList();
    }

    private static List<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        var xml = LoadXml(entry);
        return xml.Root!
            .Elements()
            .Select(si => string.Concat(si.Descendants().Where(node => node.Name.LocalName == "t").Select(node => node.Value)))
            .ToList();
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static string ReadCellValue(XElement cell, IReadOnlyList<string> sharedStrings)
    {
        var value = cell.Elements().FirstOrDefault(element => element.Name.LocalName == "v")?.Value;
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        return cell.Attribute("t")?.Value == "s" ? sharedStrings[int.Parse(value)] : value;
    }

    private static int GetColumnIndex(string cellRef)
    {
        var result = 0;
        foreach (var ch in cellRef.TakeWhile(char.IsLetter))
        {
            result = (result * 26) + ch - 'A' + 1;
        }

        return result;
    }

    private static string GetCell(IReadOnlyDictionary<int, string> cells, int column)
    {
        return cells.TryGetValue(column, out var value) ? value : "";
    }

    private static int GetIntCell(IReadOnlyDictionary<int, string> cells, int column, int fallback)
    {
        return int.TryParse(GetCell(cells, column), out var value) ? value : fallback;
    }

    private static string NormalizeName(string value)
    {
        return value
            .Replace("\u200B", "")
            .Replace("\u200C", "")
            .Replace("\u200D", "")
            .Trim();
    }

    private void AppendLog(string message)
    {
        BuildLogTextBox.AppendText(message + Environment.NewLine);
        BuildLogTextBox.ScrollToEnd();
    }

    private void AppendPublishLog(string message)
    {
        PublishLogTextBox.AppendText(message + Environment.NewLine);
        PublishLogTextBox.ScrollToEnd();
    }

    private async Task<string> GetAccessTokenAsync()
    {
        var username = UsernameTextBox.Text.Trim();
        var password = PasswordBox.Password;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Username and Password are required.");
        }

        var tokenUrl = BuildUrl("sit-auth/OAuth/Token");
        AppendPublishLog($"POST {tokenUrl}");
        AppendPublishLog($"Token user: {username}");

        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", OAuthClientBasicToken);
        var body = $"grant_type=password&username={Uri.EscapeDataString(username)}&password={Uri.EscapeDataString(password)}&scope=global";
        request.Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");

        using var response = await HttpClient.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();
        AppendPublishLog($"Token status: {(int)response.StatusCode} {response.ReasonPhrase}");

        if (!response.IsSuccessStatusCode)
        {
            if (!string.IsNullOrWhiteSpace(responseBody))
            {
                AppendPublishLog(responseBody);
            }
            throw new InvalidOperationException("Failed to acquire token.");
        }

        var token = ExtractToken(responseBody);
        if (string.IsNullOrWhiteSpace(token))
        {
            AppendPublishLog(responseBody);
            throw new InvalidOperationException("Token response did not contain an access token.");
        }

        return token;
    }

    private string BuildUrl(string relativePath)
    {
        var host = HostTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Host is required.");
        }

        var baseUrl = host.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                      || host.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? host.TrimEnd('/')
            : $"http://{host.TrimEnd('/')}";

        return $"{baseUrl}/{relativePath.TrimStart('/')}";
    }

    private static string ExtractToken(string responseBody)
    {
        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;
        foreach (var propertyName in new[] { "access_token", "accessToken", "token", "Token" })
        {
            if (root.TryGetProperty(propertyName, out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String)
            {
                return tokenElement.GetString() ?? "";
            }
        }

        return FindFirstStringProperty(root, "access_token")
               ?? FindFirstStringProperty(root, "accessToken")
               ?? FindFirstStringProperty(root, "token")
               ?? "";
    }

    private static List<SolutionItem> ParseSolutionApps(string responseBody)
    {
        using var document = JsonDocument.Parse(responseBody);
        var items = new List<SolutionItem>();
        var candidates = EnumerateAppElements(document.RootElement).ToList();

        foreach (var item in candidates)
        {
            var appName = GetFirstStringProperty(item, "ProjectName", "projectName", "AppName", "appName", "ApplicationName", "FullName");
            if (string.IsNullOrWhiteSpace(appName))
            {
                continue;
            }

            var displayName = GetFirstStringProperty(item, "ShortName", "shortName", "DisplayName", "displayName", "SolutionName", "solutionName")
                              ?? appName.Split('.').Last();
            items.Add(new SolutionItem(displayName, "", SolutionKind.App)
            {
                AppName = appName
            });
        }

        return items
            .DistinctBy(item => item.AppName, StringComparer.OrdinalIgnoreCase)
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IEnumerable<JsonElement> EnumerateAppElements(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in value.EnumerateArray())
                {
                    yield return item;
                }
                yield break;
            }

            if (root.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.Object)
            {
                foreach (var item in EnumerateAppElements(d))
                {
                    yield return item;
                }
                yield break;
            }

            if (root.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in results.EnumerateArray())
                {
                    yield return item;
                }
                yield break;
            }
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                yield return item;
            }
        }
    }

    private static string? GetFirstStringProperty(JsonElement element, params string[] propertyNames)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var propertyName in propertyNames)
        {
            if (element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static string? FindFirstStringProperty(JsonElement element, string propertyName)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals(propertyName) && property.Value.ValueKind == JsonValueKind.String)
                {
                    return property.Value.GetString();
                }

                var nested = FindFirstStringProperty(property.Value, propertyName);
                if (!string.IsNullOrWhiteSpace(nested))
                {
                    return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindFirstStringProperty(item, propertyName);
                if (!string.IsNullOrWhiteSpace(nested))
                {
                    return nested;
                }
            }
        }

        return null;
    }

    private static string ResolveAppName(SolutionItem appSolution)
    {
        var solutionDirectory = Path.GetDirectoryName(appSolution.Path);
        if (string.IsNullOrWhiteSpace(solutionDirectory) || !Directory.Exists(solutionDirectory))
        {
            return appSolution.Name;
        }

        var projectConfigPath = Directory.EnumerateFiles(solutionDirectory, "Project.config", SearchOption.AllDirectories)
            .FirstOrDefault(path => !path.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)
                                    && !path.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase)
                                    && !path.Contains(@"\packages\", StringComparison.OrdinalIgnoreCase)
                                    && !path.Contains(@"\SimaticITPackages\", StringComparison.OrdinalIgnoreCase));
        if (projectConfigPath is null)
        {
            return appSolution.Name;
        }

        try
        {
            var document = XDocument.Load(projectConfigPath);
            var project = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Project");
            if (project is null)
            {
                return appSolution.Name;
            }

            var prefix = NormalizeName(project.Elements().FirstOrDefault(element => element.Name.LocalName == "Prefix")?.Value ?? "");
            var projectName = NormalizeName(project.Elements().FirstOrDefault(element => element.Name.LocalName == "Name")?.Value ?? "");
            var shortName = StripModelSuffix(projectName);

            if (string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(shortName))
            {
                return appSolution.Name;
            }

            return $"{prefix}.{shortName}";
        }
        catch
        {
            return appSolution.Name;
        }
    }

    private static string StripModelSuffix(string projectName)
    {
        var suffixes = new[]
        {
            ".WTPOMModel",
            ".CAPOMModel",
            ".HBPOMModel",
            ".TAPOMModel",
            ".LDPOMModel",
            ".TRPOMModel",
            ".PRPOMModel",
            ".POMModel"
        };

        foreach (var suffix in suffixes)
        {
            if (projectName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return projectName[..^suffix.Length];
            }
        }

        var pomIndex = projectName.IndexOf("POMModel", StringComparison.OrdinalIgnoreCase);
        if (pomIndex > 0)
        {
            return projectName[..pomIndex].TrimEnd('.');
        }

        return projectName;
    }
}

public enum SolutionKind
{
    Lib,
    App
}

public sealed class SolutionItem(string name, string path, SolutionKind kind)
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    public SolutionKind Kind { get; } = kind;
    public string AppName { get; set; } = name;
    public bool IsChecked { get; set; }
    public bool IsPublishChecked { get; set; }
}

public sealed record WorkbookRow(int Number, Dictionary<int, string> Cells);

public sealed record ReferencePackage(string Name, string Version, string Type);

public sealed record PackageSnapshot(string FolderName, string Signature);

public enum PublishStageState
{
    Pending,
    Running,
    Completed,
    Skipped
}

public sealed class PublishStageItem(string name) : INotifyPropertyChanged
{
    private PublishStageState _state;

    public string Name { get; } = name;

    public PublishStageState State
    {
        get => _state;
        set
        {
            if (_state == value)
            {
                return;
            }

            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Icon));
        }
    }

    public string Icon => State switch
    {
        PublishStageState.Running => "⟳",
        PublishStageState.Completed => "✓",
        _ => "-"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed record HostStatus(string Name, string InternalStatus, string LogicalStatus, string MonitoringStatus)
{
    public string Summary => $"Name={Name}, Internal={InternalStatus}, Logical={LogicalStatus}, Monitoring={MonitoringStatus}";

    public bool IsStarted =>
        IsStatus(InternalStatus, "Started", "Running")
        || IsStatus(LogicalStatus, "Started", "Running")
        || IsStatus(MonitoringStatus, "Started", "Running");

    public bool IsStopped =>
        IsStatus(InternalStatus, "Stopped")
        || IsStatus(LogicalStatus, "Stopped")
        || IsStatus(MonitoringStatus, "Stopped");

    public bool IsFullyStopped =>
        IsStatus(InternalStatus, "Stopped")
        && IsStatus(LogicalStatus, "Stopped")
        && IsStatus(MonitoringStatus, "Stopped");

    public bool CanDeploy =>
        !IsStopping
        && (IsStatus(LogicalStatus, "Stopped") || IsStatus(MonitoringStatus, "Stopped"));

    public bool IsStopping =>
        IsStatus(InternalStatus, "Stopping")
        || IsStatus(LogicalStatus, "Stopping")
        || IsStatus(MonitoringStatus, "Stopping");

    public bool IsDeploying =>
        IsStatus(InternalStatus, "Deploying")
        || IsStatus(LogicalStatus, "Deploying")
        || IsStatus(MonitoringStatus, "Deploying");

    private static bool IsStatus(string value, params string[] expected)
    {
        return expected.Any(status => value.Equals(status, StringComparison.OrdinalIgnoreCase));
    }
}
