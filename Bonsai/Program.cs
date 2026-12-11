using Bonsai.Configuration;
using NuGet.Packaging.Core;
using NuGet.Versioning;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Bonsai
{
    static class Program
    {
        const string StartCommand = "--start";
        const string LibraryCommand = "--lib";
        const string PropertyCommand = "--property";
        const string LayoutCommand = "--visualizer-layout";
        const string DebugScriptCommand = "--debug-scripts";
        const string EditorScaleCommand = "--editor-scale";
        const string StartWithoutDebugging = "--start-no-debug";
        const string SuppressBootstrapCommand = "--no-boot";
        const string SuppressEditorCommand = "--no-editor";
        const string SuppressEnvironmentCommand = "--no-env";
        const string InitializeEnvironmentCommand = "--init";
        const string DisplayEnvironmentInfo = "--info";
        const string PackageManagerCommand = "--package-manager";
        const string PackageManagerUpdates = "updates";
        const string ExportPackageCommand = "--export-package";
        const string ExportImageCommand = "--export-image";
        const string CheckCommand = "--check";
        const string ReloadEditorCommand = "--reload-editor";
        const string GalleryCommand = "--gallery";
        const string DebugCommand = "--debug";
        const string PipeCommand = "--@pipe";
        const string RepositoryPath = "Packages";
        const string ExtensionsPath = "Extensions";
        internal const int NormalExitCode = 0;
        internal const int ErrorExitCode = -1;

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        [LoaderOptimization(LoaderOptimization.MultiDomainHost)]
        internal static int Main(string[] args)
        {
            SystemResourcesExtensionsSupport.Initialize();

            var bootstrap = true;
            var launchEditor = true;
            var selectEnvironment = true;
            var createEnvironment = false;
            var displayEnvironmentInfo = false;
            var debugScripts = false;
            var editorScale = 1.0f;
            var exportImage = false;
            var check = false;
            var updatePackages = false;
            var launchFlags = EditorFlags.None;
            var launchResult = default(EditorResult);
            var initialFileName = default(string);
            var fileNameIndex = -1;
            var imageFileName = default(string);
            var pipeHandle = default(string);
            var layoutPath = default(string);
            var libFolders = new List<string>();
            var propertyAssignments = new Dictionary<string, string>();
            var parser = new CommandLineParser();
            parser.RegisterCommand(DebugCommand, () => launchFlags |= EditorFlags.Debugging);
            parser.RegisterCommand(StartCommand, () => launchFlags |= EditorFlags.Start | EditorFlags.Debugging);
            parser.RegisterCommand(StartWithoutDebugging, () => launchFlags |= EditorFlags.Start);
            parser.RegisterCommand(LibraryCommand, path => libFolders.Add(Path.GetFullPath(path)));
            parser.RegisterCommand(LayoutCommand, path => layoutPath = Path.GetFullPath(path));
            parser.RegisterCommand(DebugScriptCommand, () => debugScripts = true);
            parser.RegisterCommand(SuppressBootstrapCommand, () => bootstrap = false);
            parser.RegisterCommand(SuppressEditorCommand, () => launchEditor = false);
            parser.RegisterCommand(SuppressEnvironmentCommand, () => selectEnvironment = false);
            parser.RegisterCommand(InitializeEnvironmentCommand, () => createEnvironment = true);
            parser.RegisterCommand(DisplayEnvironmentInfo, () => displayEnvironmentInfo = true);
            parser.RegisterCommand(PipeCommand, pipeName => pipeHandle = pipeName);
            parser.RegisterCommand(ExportImageCommand, fileName => { imageFileName = Path.GetFullPath(fileName); exportImage = true; });
            parser.RegisterCommand(CheckCommand, () => check = true);
            parser.RegisterCommand(ExportPackageCommand, () => { launchResult = EditorResult.ExportPackage; bootstrap = false; });
            parser.RegisterCommand(ReloadEditorCommand, () => { launchResult = EditorResult.ReloadEditor; bootstrap = false; });
            parser.RegisterCommand(GalleryCommand, () => { launchResult = EditorResult.OpenGallery; bootstrap = false; });
            parser.RegisterCommand(EditorScaleCommand, scale => editorScale = float.Parse(scale, CultureInfo.InvariantCulture));
            parser.RegisterCommand(PackageManagerCommand, option =>
            {
                launchResult = EditorResult.ManagePackages;
                updatePackages = option == PackageManagerUpdates;
                bootstrap = false;
            });
            parser.RegisterCommand(PropertyCommand, property =>
            {
                var assignment = PropertyAssignment.Parse(property);
                propertyAssignments.Add(assignment.Name, assignment.Value);
            });
            parser.RegisterCommand((command, i) =>
            {
                initialFileName = Path.GetFullPath(command);
                fileNameIndex = i;
            });
            parser.Parse(args);

            if (exportImage || check)
                launchEditor = false;

            var editorAssembly = typeof(Program).Assembly;
            var editorPath = editorAssembly.Location;
            var editorFolder = Path.GetDirectoryName(editorPath);
            var editorPackageId = editorAssembly.GetName().Name;
            var editorPackageVersion = NuGetVersion.Parse(editorAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);
            var editorPackageName = new PackageIdentity(editorPackageId, editorPackageVersion);
            var editorRepositoryPath = Path.Combine(editorFolder, RepositoryPath);
            var editorExtensionsPath = Path.Combine(editorFolder, ExtensionsPath);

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
                    libFolders.ForEach(path => ConfigurationHelper.RegisterPath(packageConfiguration, path));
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
                    var packageDependencies = DependencyInspector.GetPackageDependencies(workflowFiles, packageConfiguration);
                    var environmentConfigFile = Path.ChangeExtension(bootstrapperPath, ".config");
                    var environmentConfiguration = new PackageConfiguration();
                    foreach (var dependency in packageDependencies)
                        environmentConfiguration.Packages.Add(dependency);
                    environmentConfiguration.Save(environmentConfigFile);
                }

                var bootstrapperArgs = args
                    .Where((arg, i) => arg != InitializeEnvironmentCommand && i != fileNameIndex)
                    .Append(SuppressEnvironmentCommand);
                return EnvironmentSelector.RunProcess(bootstrapperPath, bootstrapperArgs);
            }
            else if (selectEnvironment &&
                    EnvironmentSelector.TryGetLocalBootstrapper(initialFileName, out BootstrapperInfo bootstrapperInfo) &&
                    bootstrapperInfo.Path != editorPath)
            {
                IEnvironmentBootstrapper bootstrapper = launchEditor
                    ? new EditorEnvironmentBootstrapper()
                    : new ConsoleEnvironmentBootstrapper();

                if (!bootstrapper.EnsureBoostrapperExecutableAsync(bootstrapperInfo).Result)
                    return ErrorExitCode;

                var bootstrapperArgs = new List<string>(args);
                // Suppress environment select only in versions with the feature
                if (NuGetVersion.Parse(bootstrapperInfo.Version) > SemanticVersion.Parse("2.8.5"))
                    bootstrapperArgs.Add(SuppressEnvironmentCommand);

                return EnvironmentSelector.RunProcess(bootstrapperInfo.Path, bootstrapperArgs);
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

                var startScreen = launchEditor;
                var pipeName = Guid.NewGuid().ToString();
                var propertyIndices = parser.GetArgumentIndices(PropertyCommand);
                args = args.Where((arg, i) =>
                    arg != DebugScriptCommand &&
                    arg != DebugCommand &&
                    arg != StartCommand &&
                    arg != StartWithoutDebugging &&
                    i != fileNameIndex &&
                    !propertyIndices.Contains(i)).ToArray();
                do
                {
                    var editorArgs = new List<string>(args);
                    var workingDirectory = Environment.CurrentDirectory;
                    if (launchEditor && startScreen) launchResult = EditorResult.Exit;
                    if (launchResult == EditorResult.ExportPackage) editorArgs.AddRange(new[] { initialFileName, ExportPackageCommand });
                    else if (launchResult == EditorResult.OpenGallery) editorArgs.Add(GalleryCommand);
                    else if (launchResult == EditorResult.ManagePackages)
                    {
                        editorArgs.AddRange(updatePackages
                            ? new[] { PackageManagerCommand + ":" + PackageManagerUpdates }
                            : new[] { PackageManagerCommand });
                    }
                    else
                    {
                        if (debugScripts) editorArgs.Add(DebugScriptCommand);
                        var debugging = launchFlags.HasFlag(EditorFlags.Debugging);
                        if (launchFlags.HasFlag(EditorFlags.Start)) editorArgs.Add(debugging ? StartCommand : StartWithoutDebugging);
                        else if (debugging) editorArgs.Add(DebugCommand);
                        if (propertyAssignments.Count > 0)
                        {
                            foreach (var assignment in propertyAssignments)
                                editorArgs.Add($"{PropertyCommand}:{assignment.Key}={assignment.Value}");
                        }
                        if (launchResult == EditorResult.ReloadEditor) editorArgs.Add(ReloadEditorCommand);
                        else editorArgs.Add(SuppressBootstrapCommand);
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
                    editorArgs.AddRange(new[] { PipeCommand, pipeName });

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
