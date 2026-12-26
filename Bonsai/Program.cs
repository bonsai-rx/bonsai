using Bonsai.Configuration;
using NuGet.Packaging.Core;
using NuGet.Versioning;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Bonsai
{
    static class Program
    {
        const string RepositoryPath = "Packages";
        const string ExtensionsPath = "Extensions";
        internal const int NormalExitCode = 0;
        internal const int ErrorExitCode = 1;
        internal const int InterruptExitCode = 130;

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        [LoaderOptimization(LoaderOptimization.MultiDomainHost)]
        internal static int Main(string[] args)
        {
            SystemResourcesExtensionsSupport.Initialize();

            var command = new BonsaiCommand();
            var parseResult = command.Parse(args);
            if (parseResult.Action is not null)
                return parseResult.Invoke();

            var launchFlags = EditorFlags.None;
            if (parseResult.GetValue(command.Debug)) launchFlags |= EditorFlags.Debugging;
            if (parseResult.GetValue(command.Start)) launchFlags |= EditorFlags.Start | EditorFlags.Debugging;
            if (parseResult.GetValue(command.StartWithoutDebugging)) launchFlags |= EditorFlags.Start;

            var launchResult = EditorResult.Exit;
            var packageManagerResult = parseResult.GetResult(command.PackageManager);
            if (packageManagerResult is not null) launchResult = EditorResult.ManagePackages;
            else if (parseResult.GetValue(command.ExportPackage)) launchResult = EditorResult.ExportPackage;
            else if (parseResult.GetValue(command.Gallery)) launchResult = EditorResult.OpenGallery;
            else if (parseResult.GetValue(command.ReloadEditor)) launchResult = EditorResult.ReloadEditor;

            var bootstrap = launchResult == EditorResult.Exit && !parseResult.GetValue(command.SuppressBootstrap);
            var updatePackages = packageManagerResult?.GetValueOrDefault<string>() == BonsaiCommand.PackageManagerUpdates;
            var createEnvironment = parseResult.GetValue(command.InitializeEnvironment);
            var displayEnvironmentInfo = parseResult.GetValue(command.DisplayEnvironmentInfo);
            var debugScripts = parseResult.GetValue(command.DebugScripts);
            var editorScale = parseResult.GetValue(command.EditorScale);
            var check = parseResult.GetValue(command.Check);
            var imageFileName = parseResult.GetValue(command.ExportImage)?.FullName;
            var exportImage = imageFileName is not null;
            var launchEditor = !parseResult.GetValue(command.SuppressEditor) && !exportImage && !check;
            var initialFileName = parseResult.GetValue(command.Workflow)?.FullName;
            var pipeHandle = parseResult.GetValue(command.Pipe);
            var layoutPath = parseResult.GetValue(command.VisualizerLayout)?.FullName;
            var libFolders = parseResult.GetValue(command.LibraryFolders) ?? Array.Empty<DirectoryInfo>();
            var propertyAssignments = parseResult.GetValue(command.PropertyAssignments) ?? new Dictionary<string, string>();

            var editorAssembly = typeof(Program).Assembly;
            var editorPath = editorAssembly.Location;
            var editorFolder = Path.GetDirectoryName(editorPath);
            var editorPackageId = editorAssembly.GetName().Name;
            var editorPackageVersion = NuGetVersion.Parse(editorAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);
            var editorPackageName = new PackageIdentity(editorPackageId, editorPackageVersion);
            var editorRepositoryPath = Path.Combine(editorFolder, RepositoryPath);
            var editorExtensionsPath = Path.Combine(editorFolder, ExtensionsPath);

            if (command.TargetsLocalEnvironment(parseResult) &&
                EnvironmentSelector.TryGetLocalBootstrapper(initialFileName, out BootstrapperInfo localBootstrapper) &&
                localBootstrapper.Path != editorPath)
            {
                IEnvironmentBootstrapper bootstrapper = launchEditor
                    ? new EditorEnvironmentBootstrapper()
                    : new ConsoleEnvironmentBootstrapper();

                if (!bootstrapper.EnsureBoostrapperExecutableAsync(localBootstrapper).Result)
                    return ErrorExitCode;

                var bootstrapperArgs = new List<string>(args);
                // Suppress environment select only in versions with the feature
                if (NuGetVersion.Parse(localBootstrapper.Version) > SemanticVersion.Parse("2.8.5"))
                    bootstrapperArgs.Add(command.SuppressEnvironment.Name);

                return EnvironmentSelector.RunProcess(localBootstrapper.Path, bootstrapperArgs);
            }

            var packageConfiguration = ConfigurationHelper.Load();
            if (!bootstrap)
            {
                using var pipeClient = pipeHandle != null ? new NamedPipeClientStream(".", pipeHandle, PipeDirection.Out) : null;
                using var pipeWriter = AppResult.OpenWrite(pipeClient);
                if (launchResult == EditorResult.Exit)
                {
                    if (!string.IsNullOrEmpty(initialFileName) || check) launchResult = EditorResult.ReloadEditor;
                    else if (launchEditor)
                    {
                        ConfigurationHelper.SetAssemblyResolve(packageConfiguration);
                        launchResult = (EditorResult)Launcher.LaunchStartScreen(out initialFileName);
                        if (launchResult == EditorResult.ReloadEditor)
                        {
                            if (!string.IsNullOrEmpty(initialFileName) && File.Exists(initialFileName))
                            {
                                Environment.CurrentDirectory = Path.GetDirectoryName(initialFileName);
                            }
                        }
                        AppResult.SetResult(EditorResult.Exit);
                        AppResult.SetResult(launchFlags);
                        AppResult.SetResult(initialFileName);
                        AppResult.SetResult((int)launchResult);
                        return NormalExitCode;
                    }
                }

                AppResult.SetResult(launchResult);
                if (launchResult == EditorResult.ExportPackage)
                {
                    ConfigurationHelper.SetAssemblyResolve(packageConfiguration);
                    if (!launchEditor) return Launcher.LaunchExportPackage(packageConfiguration, initialFileName);
                    else return Launcher.LaunchExportPackageDialog(packageConfiguration, initialFileName);
                }
                else if (launchResult == EditorResult.ManagePackages)
                {
                    return Launcher.LaunchPackageManager(
                        packageConfiguration,
                        editorRepositoryPath,
                        editorPath,
                        editorPackageName,
                        updatePackages);
                }
                else if (launchResult == EditorResult.OpenGallery)
                {
                    ConfigurationHelper.SetAssemblyResolve(packageConfiguration);
                    return Launcher.LaunchGallery(packageConfiguration, editorRepositoryPath, editorPath, editorPackageName);
                }
                else if (launchResult == EditorResult.ReloadEditor)
                {
                    if (!string.IsNullOrEmpty(initialFileName))
                    {
                        var initialPath = Path.GetDirectoryName(initialFileName);
                        var customExtensionsPath = Path.Combine(initialPath, ExtensionsPath);
                        ConfigurationHelper.RegisterPath(packageConfiguration, customExtensionsPath);
                    }

                    ConfigurationHelper.RegisterPath(packageConfiguration, editorExtensionsPath);
                    foreach (var folder in libFolders)
                        ConfigurationHelper.RegisterPath(packageConfiguration, folder.FullName);
                    ConfigurationHelper.SetAssemblyResolve(packageConfiguration);
                    using var scriptExtensions = ScriptExtensionsCompiler.CompileAssembly(Launcher.ProjectFramework, packageConfiguration, editorRepositoryPath, editorPackageName, debugScripts);
                    if (exportImage) return Launcher.LaunchExportImage(initialFileName, imageFileName, packageConfiguration);
                    if (check) return Launcher.LaunchWorkflowCheck(initialFileName, propertyAssignments);
                    if (!launchEditor) return Launcher.LaunchWorkflowPlayer(initialFileName, layoutPath, packageConfiguration, propertyAssignments, launchFlags.HasFlag(EditorFlags.Debugging));
                    else return Launcher.LaunchWorkflowEditor(
                        packageConfiguration,
                        scriptExtensions,
                        editorRepositoryPath,
                        initialFileName,
                        editorScale,
                        launchFlags,
                        propertyAssignments);
                }
            }
            else if (displayEnvironmentInfo)
            {
                EnvironmentSelector.TryGetLocalBootstrapper(initialFileName, out BootstrapperInfo bootstrapperInfo);
                Console.WriteLine(new StringBuilder()
                    .AppendLine($"Path: {bootstrapperInfo.Path}")
                    .AppendLine($"Version: {bootstrapperInfo.Version}")
                    .AppendLine($"Checksum: {bootstrapperInfo.Checksum}"));
                return NormalExitCode;
            }
            else if (createEnvironment)
            {
                string bootstrapperPath;
                try { bootstrapperPath = EnvironmentSelector.CreateLocalBootstrapper(); }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex.Message);
                    return ErrorExitCode;
                }

                if (!string.IsNullOrEmpty(initialFileName))
                {
                    var searchPath = File.Exists(initialFileName)
                        ? Path.GetDirectoryName(initialFileName)
                        : initialFileName;
                    var workflowFiles = Directory.GetFiles(searchPath, $"*{NuGet.Constants.BonsaiExtension}", SearchOption.AllDirectories);
                    
                    ConfigurationHelper.SetAssemblyResolve(packageConfiguration);
                    Configuration.PackageReference[] packageDependencies;
                    try { packageDependencies = DependencyInspector.GetPackageDependencies(workflowFiles, packageConfiguration); }
                    catch (InvalidOperationException ex)
                    {
                        Console.Error.WriteLine(ex.Message);
                        return ErrorExitCode;
                    }

                    var environmentConfigFile = Path.ChangeExtension(bootstrapperPath, ".config");
                    var environmentConfiguration = new PackageConfiguration();
                    foreach (var dependency in packageDependencies)
                        environmentConfiguration.Packages.Add(dependency);
                    environmentConfiguration.Save(environmentConfigFile);
                }

                var bootstrapperArgs = command
                    .GetForwardedArguments(parseResult)
                    .Append(command.SuppressEnvironment.Name);
                return EnvironmentSelector.RunProcess(bootstrapperPath, bootstrapperArgs);
            }
            else
            {
                var bootstrapperExitCode = Launcher.LaunchBootstrapper(
                    packageConfiguration,
                    editorRepositoryPath,
                    editorPath,
                    editorPackageName,
                    launchEditor);
                if (bootstrapperExitCode != NormalExitCode)
                    return bootstrapperExitCode;

                Console.CancelKeyPress += (sender, e) => e.Cancel = true;
                var startScreen = launchEditor;
                var pipeName = Guid.NewGuid().ToString();
                do
                {
                    var editorArgs = command.GetForwardedArguments(parseResult).ToList();
                    var workingDirectory = Environment.CurrentDirectory;
                    if (launchEditor && startScreen) launchResult = EditorResult.Exit;
                    if (launchResult == EditorResult.ExportPackage) editorArgs.AddRange(new[] { initialFileName, command.ExportPackage.Name });
                    else if (launchResult == EditorResult.OpenGallery) editorArgs.Add(command.Gallery.Name);
                    else if (launchResult == EditorResult.ManagePackages)
                    {
                        editorArgs.AddRange(updatePackages
                            ? new[] { command.PackageManager.Name + ":" + BonsaiCommand.PackageManagerUpdates }
                            : new[] { command.PackageManager.Name });
                    }
                    else
                    {
                        if (debugScripts) editorArgs.Add(command.DebugScripts.Name);
                        var debugging = launchFlags.HasFlag(EditorFlags.Debugging);
                        if (launchFlags.HasFlag(EditorFlags.Start)) editorArgs.Add(debugging ? command.Start.Name : command.StartWithoutDebugging.Name);
                        else if (debugging) editorArgs.Add(command.Debug.Name);
                        if (propertyAssignments.Count > 0)
                        {
                            foreach (var assignment in propertyAssignments)
                                editorArgs.Add($"{command.PropertyAssignments.Name}:{assignment.Key}={assignment.Value}");
                        }
                        if (launchResult == EditorResult.ReloadEditor) editorArgs.Add(command.ReloadEditor.Name);
                        else editorArgs.Add(command.SuppressBootstrap.Name);
                        if (!string.IsNullOrEmpty(initialFileName))
                        {
                            if (Directory.Exists(initialFileName))
                            {
                                workingDirectory = initialFileName;
                                initialFileName = string.Empty;
                            }
                            else
                            {
                                editorArgs.Add(initialFileName);
                                workingDirectory = Path.GetDirectoryName(initialFileName);
                            }
                        }
                    }

                    using var pipeServer = new NamedPipeServerStream(pipeName, PipeDirection.In);
                    editorArgs = editorArgs.ConvertAll(arg => arg.Contains(" ") ? $"\"{arg}\"" : arg);
                    editorArgs.AddRange(new[] { command.Pipe.Name, pipeName });

                    var setupInfo = new ProcessStartInfo();
#if NETFRAMEWORK
                    setupInfo.FileName = Assembly.GetEntryAssembly().Location;
#else
                    setupInfo.FileName = Environment.ProcessPath;
#endif
                    setupInfo.Arguments = string.Join(" ", editorArgs);
                    setupInfo.WorkingDirectory = workingDirectory;
                    setupInfo.UseShellExecute = false;
                    using var process = Process.Start(setupInfo);
                    pipeServer.WaitForConnection();
                    using var pipeReader = AppResult.OpenRead(pipeServer);
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                        return process.ExitCode;

                    launchResult = AppResult.GetResult<EditorResult>();
                    if (launchEditor)
                    {
                        if (launchResult == EditorResult.ReloadEditor) launchEditor = false;
                        else startScreen = launchResult != EditorResult.Exit;
                    }

                    if (launchResult != EditorResult.Exit && launchResult != EditorResult.ReloadEditor)
                    {
                        if (launchResult == EditorResult.OpenGallery ||
                            launchResult == EditorResult.ManagePackages)
                        {
                            var result = AppResult.GetResult<string>();
                            if (!string.IsNullOrEmpty(result) && File.Exists(result))
                            {
                                initialFileName = result;
                            }
                        }
                        launchResult = EditorResult.ReloadEditor;
                    }
                    else
                    {
                        var editorFlags = AppResult.GetResult<EditorFlags>();
                        debugScripts = editorFlags.HasFlag(EditorFlags.DebugScripts);
                        updatePackages = editorFlags.HasFlag(EditorFlags.UpdatesAvailable);
                        launchFlags = editorFlags & (EditorFlags.Start | EditorFlags.Debugging);
                        initialFileName = AppResult.GetResult<string>();
                        if (!string.IsNullOrEmpty(initialFileName) && !File.Exists(initialFileName))
                            initialFileName = null;
                        launchResult = (EditorResult)AppResult.GetResult<int>();
                        propertyAssignments.Clear();
                    }
                }
                while (launchResult != EditorResult.Exit);
            }

            return NormalExitCode;
        }
    }
}
