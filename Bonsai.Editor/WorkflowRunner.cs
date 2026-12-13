using Bonsai.Design;
using Bonsai.Editor.GraphModel;
using Bonsai.Editor.Layout;
using Bonsai.Editor.Properties;
using Bonsai.Expressions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

namespace Bonsai.Editor
{
    internal class WorkflowRunner
    {
        static void RunLayout(
            WorkflowBuilder workflowBuilder,
            WorkflowRuntimeExceptionCache exceptionCache,
            Dictionary<string, string> propertyAssignments,
            IObservable<TypeVisualizerDescriptor> visualizerProvider,
            string layoutPath,
            string fileName,
            bool debugger,
            CancellationToken cancellationToken)
        {
            var layout = layoutPath is not null ? VisualizerLayout.Load(layoutPath) : new VisualizerLayout();
            var typeVisualizers = new TypeVisualizerMap();
            var loadVisualizers = (from typeVisualizer in visualizerProvider
                                   let targetType = Type.GetType(typeVisualizer.TargetTypeName)
                                   let visualizerType = Type.GetType(typeVisualizer.VisualizerTypeName)
                                   where targetType != null && visualizerType != null
                                   select (targetType, visualizerType))
                                   .Do(entry => typeVisualizers.Add(entry.targetType, entry.visualizerType))
                                   .ToEnumerable().ToList();

            var previousContext = SynchronizationContext.Current;
            using var synchronizationContext = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(synchronizationContext);
            try
            {
                var run = RunLayoutAsync(
                    workflowBuilder,
                    exceptionCache,
                    propertyAssignments,
                    typeVisualizers,
                    layout,
                    fileName,
                    debugger,
                    cancellationToken);
                using var applicationContext = new TaskApplicationContext(run);
                Application.Run(applicationContext);
                run.GetAwaiter().GetResult();
            }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
        }

        static async Task RunLayoutAsync(
            WorkflowBuilder workflowBuilder,
            WorkflowRuntimeExceptionCache exceptionCache,
            Dictionary<string, string> propertyAssignments,
            TypeVisualizerMap typeVisualizers,
            VisualizerLayout layout,
            string fileName,
            bool debugger,
            CancellationToken cancellationToken)
        {
            BuildAssignProperties(workflowBuilder, propertyAssignments);

            var visualizerSettings = CreateVisualizerSettings(workflowBuilder, layout, typeVisualizers);
            var visualizerWindows = visualizerSettings.CreateVisualizerWindows(workflowBuilder);
            LayoutHelper.SetWorkflowNotifications(workflowBuilder.Workflow, publishNotifications: debugger);
            LayoutHelper.SetLayoutNotifications(workflowBuilder.Workflow, visualizerWindows);

            var services = new System.ComponentModel.Design.ServiceContainer();
            services.AddService(typeof(WorkflowBuilder), workflowBuilder);
            var runtimeWorkflow = workflowBuilder.Workflow.BuildObservable();
            using var exceptionSubscription = SubscribeRuntimeExceptionCache(workflowBuilder, exceptionCache);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var contextMenu = new ContextMenuStrip();
            foreach (var launcher in visualizerWindows)
            {
                var activeLauncher = launcher;
                contextMenu.Items.Add(new ToolStripMenuItem(launcher.Text, null, (sender, e) =>
                {
                    activeLauncher.Show(services);
                }));
            }
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(new ToolStripMenuItem("Stop", null, (sender, e) => cts.Cancel()));

            using var notifyIcon = new NotifyIcon();
            notifyIcon.Icon = Properties.Resources.Icon;
            notifyIcon.Text = Path.GetFileName(fileName);
            notifyIcon.ContextMenuStrip = contextMenu;
            notifyIcon.Visible = true;

            visualizerWindows.Show(visualizerSettings, services);
            try
            {
                await SubscribeAsync(runtimeWorkflow, cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cts.IsCancellationRequested)
            {
                throw GetWorkflowException(ex, exceptionCache);
            }
        }

        static WorkflowException GetWorkflowException(Exception exception, WorkflowRuntimeExceptionCache exceptionCache)
        {
            return exceptionCache.TryGetWorkflowException(exception, out var workflowException)
                ? workflowException
                : new WorkflowRuntimeException(exception.Message, exception);
        }

        static async Task SubscribeAsync(IObservable<Unit> workflow, CancellationToken cancellationToken)
        {
            var termination = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (workflow.IgnoreElements().Subscribe(
                _ => { },
                ex => termination.TrySetException(ex),
                () => termination.TrySetResult(true)))
            using (cancellationToken.Register(() => termination.TrySetCanceled(cancellationToken)))
            {
                await termination.Task;
            }
        }

        internal static VisualizerLayoutMap CreateVisualizerSettings(
            WorkflowBuilder workflowBuilder,
            VisualizerLayout layout,
            TypeVisualizerMap typeVisualizers)
        {
            try
            {
                return VisualizerLayoutMap.FromVisualizerLayout(workflowBuilder, layout, typeVisualizers);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                Console.Error.WriteLine($"The visualizer layout could not be applied and was skipped. {ex.Message}");
                return VisualizerLayoutMap.FromVisualizerLayout(workflowBuilder, new VisualizerLayout(), typeVisualizers);
            }
        }

        static async Task RunHeadlessAsync(
            WorkflowBuilder workflowBuilder,
            WorkflowRuntimeExceptionCache exceptionCache,
            Dictionary<string, string> propertyAssignments,
            CancellationToken cancellationToken)
        {
            BuildAssignProperties(workflowBuilder, propertyAssignments);
            var runtimeWorkflow = workflowBuilder.Workflow.BuildObservable();
            using var exceptionSubscription = SubscribeRuntimeExceptionCache(workflowBuilder, exceptionCache);

            try
            {
                await SubscribeAsync(runtimeWorkflow, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                throw GetWorkflowException(ex, exceptionCache);
            }
        }

        static IDisposable SubscribeRuntimeExceptionCache(WorkflowBuilder workflowBuilder, WorkflowRuntimeExceptionCache exceptionCache)
        {
            return workflowBuilder.Workflow.InspectErrorsEx().Synchronize().Subscribe(ex =>
            {
                if (ex is WorkflowRuntimeException workflowException)
                {
                    exceptionCache.TryAdd(workflowException);
                }
            });
        }

        static void BuildAssignProperties(WorkflowBuilder workflowBuilder, Dictionary<string, string> propertyAssignments)
        {
            workflowBuilder.Workflow.Build();
            foreach (var assignment in propertyAssignments)
            {
                workflowBuilder.Workflow.SetWorkflowProperty(assignment.Key, assignment.Value);
            }
        }

        public static void Run(
            string fileName,
            Dictionary<string, string> propertyAssignments,
            IObservable<TypeVisualizerDescriptor> visualizerProvider = null,
            string layoutPath = null,
            bool debugger = true,
            CancellationToken cancellationToken = default)
        {
            var workflowBuilder = LoadWorkflow(fileName);
            var settingsPath = Project.GetWorkflowSettingsDirectory(fileName);
            layoutPath ??= LayoutHelper.GetCompatibleLayoutPath(settingsPath, fileName);

            var hasLayout = File.Exists(layoutPath);
            var hasVisualizerWindow = workflowBuilder.Workflow.Descendants().OfType<VisualizerWindow>().Any();
            var runLayout = visualizerProvider != null && (hasLayout || hasVisualizerWindow);
            if (debugger || runLayout)
                workflowBuilder = new WorkflowBuilder(workflowBuilder.Workflow.ToInspectableGraph());

            var exceptionCache = new WorkflowRuntimeExceptionCache();
            try
            {
                if (runLayout)
                {
                    RunLayout(
                        workflowBuilder,
                        exceptionCache,
                        propertyAssignments,
                        visualizerProvider,
                        hasLayout ? layoutPath : null,
                        fileName,
                        debugger,
                        cancellationToken);
                }
                else
                {
                    RunHeadlessAsync(workflowBuilder, exceptionCache, propertyAssignments, cancellationToken)
                        .GetAwaiter()
                        .GetResult();
                }
            }
            catch (WorkflowException ex)
            {
                throw CreateRunnerException(fileName, workflowBuilder, ex);
            }
        }

        static WorkflowRunnerException CreateRunnerException(
            string fileName,
            WorkflowBuilder workflowBuilder,
            WorkflowException exception)
        {
            Exception error = exception;
            while (error is WorkflowRuntimeException && error.InnerException != null)
                error = error.InnerException;

            var workflowStackTrace = new StringBuilder();
            if (exception.Builder != null)
                WriteWorkflowExceptionStackTrace(fileName, exception, workflowBuilder, workflowStackTrace);
            return new WorkflowRunnerException(workflowStackTrace.ToString(), error);
        }

        public static bool Check(string fileName, Dictionary<string, string> propertyAssignments)
        {
            var workflowBuilder = LoadWorkflow(fileName);
            try
            {
                BuildAssignProperties(workflowBuilder, propertyAssignments);

                // Assigned properties can change the build result
                if (propertyAssignments.Count > 0)
                    workflowBuilder.Workflow.Build();
                return true;
            }
            catch (WorkflowException ex)
            {
                var sb = new StringBuilder();
                sb.AppendLine(ex.Message);
                if (ex.Builder != null)
                    WriteWorkflowExceptionStackTrace(fileName, ex, workflowBuilder, sb);
                Console.Error.Write(sb);
                return false;
            }
        }

        static WorkflowBuilder LoadWorkflow(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            if (!File.Exists(fileName))
            {
                throw new FileNotFoundException(string.Format(Resources.OpenWorkflow_FileNotFound, fileName), fileName);
            }

            try { return ElementStore.LoadWorkflow(fileName); }
            catch (Exception ex) when (IsWorkflowFormatError(ex))
            {
                throw new InvalidOperationException(
                    string.Format(Resources.OpenWorkflow_InvalidFormat, fileName), ex);
            }
        }

        internal static bool IsWorkflowFormatError(Exception exception)
        {
            for (var error = exception; error != null; error = error.InnerException)
            {
                if (error is XmlException)
                    return true;
            }

            return false;
        }

        static void WriteWorkflowExceptionStackTrace(
            string path,
            WorkflowException ex,
            WorkflowBuilder workflowBuilder,
            StringBuilder stringBuilder)
        {
            using var stream = UpgradeHelper.GetWorkflowStream(path);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { CloseInput = true });
            WriteWorkflowExceptionStackTrace(path, reader, ex, workflowBuilder, stringBuilder);
        }

        static void WriteWorkflowExceptionStackTrace(
            string path,
            XmlReader reader,
            WorkflowException ex,
            WorkflowBuilder workflowBuilder,
            StringBuilder stringBuilder)
        {
            if (reader is IXmlLineInfo lineInfo)
            {
                var workflowPath = WorkflowEditorPath.GetBuilderPath(workflowBuilder, ex.Builder);
                if (reader.ReadToDescendant(nameof(ExpressionBuilderGraphDescriptor.Nodes)))
                {
                    reader.ReadStartElement();
                    for (var i = 0; i <= workflowPath.Index; i++)
                    {
                        if (!reader.ReadToNextSibling("Expression"))
                            return;
                    }

                    var builder = ExpressionBuilder.Unwrap(ex.Builder);
                    var element = ExpressionBuilder.GetWorkflowElement(builder);
                    var typeName = element.GetType().FullName;
                    var elementName = (element as INamedElement)?.Name;
                    var lineNumber = lineInfo.LineNumber;

                    if (ex.InnerException is WorkflowException innerException)
                    {
                        if (builder is IncludeWorkflowBuilder includeBuilder)
                            WriteWorkflowExceptionStackTrace(includeBuilder.Path, innerException, workflowBuilder, stringBuilder);
                        else
                            WriteWorkflowExceptionStackTrace(path, reader, innerException, workflowBuilder, stringBuilder);
                    }

                    var location = $"in {path}:line {lineNumber}";
                    if (string.IsNullOrEmpty(elementName))
                        stringBuilder.AppendLine($"   at {typeName} {location}");
                    else
                        stringBuilder.AppendLine($"   at {typeName} named {elementName} {location}");
                }
            }
        }
    }
}
