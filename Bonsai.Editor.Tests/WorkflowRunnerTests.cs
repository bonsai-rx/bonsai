using System;
using System.IO;
using System.Reactive.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Editor.Tests
{
    [TestClass]
    [DoNotParallelize]
    public class WorkflowRunnerTests
    {
        const string MissingTypesWorkflow = """
            <?xml version="1.0" encoding="utf-8"?>
            <WorkflowBuilder Version="2.8.0"
                             xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                             xmlns:rx="clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core"
                             xmlns="https://bonsai-rx.org/2018/workflow">
              <Workflow>
                <Nodes>
                  <Expression xsi:type="Combinator">
                    <Combinator xsi:type="rx:UnknownDummyType" />
                  </Expression>
                </Nodes>
                <Edges />
              </Workflow>
            </WorkflowBuilder>
            """;

        const string InfiniteTimerWorkflow = """
            <?xml version="1.0" encoding="utf-8"?>
            <WorkflowBuilder Version="2.9.0"
                             xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                             xmlns:rx="clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core"
                             xmlns="https://bonsai-rx.org/2018/workflow">
              <Workflow>
                <Nodes>
                  <Expression xsi:type="Combinator">
                    <Combinator xsi:type="rx:Timer">
                      <rx:DueTime>PT0S</rx:DueTime>
                      <rx:Period>PT0.01S</rx:Period>
                    </Combinator>
                  </Expression>
                </Nodes>
                <Edges />
              </Workflow>
            </WorkflowBuilder>
            """;

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Run_Cancellation_ThrowsOperationCanceled(bool debugger)
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
            File.WriteAllText(path, InfiniteTimerWorkflow);
            try
            {
                using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
                OperationCanceledException exception = null;
                try { WorkflowRunner.Run(path, new(), visualizerProvider: null, layoutPath: null, debugger, cancellation.Token); }
                catch (OperationCanceledException ex) { exception = ex; }
                Assert.IsNotNull(exception);
            }
            finally { File.Delete(path); }
        }

        [TestMethod]
        public void Run_LayoutRun_LoadsVisualizersBeforeSynchronizationContext()
        {
            // Visualizer types load before the runner installs its own synchronization context,
            // since loading them enables visual styles, which fails once a window handle exists.
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
            var layoutPath = Path.ChangeExtension(path, ".layout");
            File.WriteAllText(path, InfiniteTimerWorkflow);
            File.WriteAllText(layoutPath, "<VisualizerLayout />");
            try
            {
                var callerContext = SynchronizationContext.Current;
                SynchronizationContext providerContext = null;
                var visualizerProvider = Observable.Defer(() =>
                {
                    providerContext = SynchronizationContext.Current;
                    return Observable.Throw<TypeVisualizerDescriptor>(new InvalidOperationException());
                });

                Assert.ThrowsException<InvalidOperationException>(
                    () => WorkflowRunner.Run(path, new(), visualizerProvider, layoutPath, debugger: false));
                Assert.AreSame(callerContext, providerContext);
            }
            finally
            {
                File.Delete(path);
                File.Delete(layoutPath);
            }
        }

        [TestMethod]
        public void Run_WithoutLayout_SkipsVisualizerProvider()
        {
            // A run without visualizers never loads visualizer types, so it does not depend on
            // Windows Forms.
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
            var layoutPath = Path.ChangeExtension(path, ".layout");
            File.WriteAllText(path, InfiniteTimerWorkflow);
            try
            {
                var subscribed = false;
                var visualizerProvider = Observable.Defer(() =>
                {
                    subscribed = true;
                    return Observable.Empty<TypeVisualizerDescriptor>();
                });

                using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
                try { WorkflowRunner.Run(path, new(), visualizerProvider, layoutPath, debugger: false, cancellation.Token); }
                catch (OperationCanceledException) { }
                Assert.IsFalse(subscribed);
            }
            finally { File.Delete(path); }
        }

        [TestMethod]
        [DataRow("IncludeWorkflowBuildException.bonsai", "NestedWorkflowBuildException.bonsai")]
        [DataRow("IncludeWorkflowRuntimeException.bonsai", "NestedWorkflowRuntimeException.bonsai")]
        [DataRow("IncludeEmbeddedWorkflowBuildException.bonsai", "Bonsai.Editor.Tests:NestedWorkflowBuildException.bonsai")]
        [DataRow("IncludeEmbeddedWorkflowRuntimeException.bonsai", "Bonsai.Editor.Tests:NestedWorkflowRuntimeException.bonsai")]
        public void Run_NestedWorkflowException_ErrorMessageIncludesLineNumbers(string fileName, string nestedPath)
        {
            var output = RunAndCaptureError(fileName);
            StringAssert.Matches(output, new Regex($@"at .+ in {Regex.Escape(nestedPath)}:line \d+"));
            StringAssert.Matches(output, new Regex($@"at .+ in {Regex.Escape(fileName)}:line \d+"));
        }

        [TestMethod]
        [DataRow("IncludeWorkflowBuildException.bonsai", "NestedWorkflowBuildException.bonsai")]
        [DataRow("IncludeEmbeddedWorkflowBuildException.bonsai", "Bonsai.Editor.Tests:NestedWorkflowBuildException.bonsai")]
        public void Check_NestedWorkflowBuildException_FailsWithLineNumbers(string fileName, string nestedPath)
        {
            var output = CaptureError(() => Assert.IsFalse(WorkflowRunner.Check(fileName, new())));
            StringAssert.Matches(output, new Regex($@"at .+ in {Regex.Escape(nestedPath)}:line \d+"));
            StringAssert.Matches(output, new Regex($@"at .+ in {Regex.Escape(fileName)}:line \d+"));
            StringAssert.DoesNotMatch(output, new Regex(@"^\s+at \S+\(.*\)", RegexOptions.Multiline));
        }

        [TestMethod]
        [DataRow("IncludeWorkflowRuntimeException.bonsai")]
        [DataRow("IncludeEmbeddedWorkflowRuntimeException.bonsai")]
        public void Check_NestedWorkflowRuntimeException_SucceedsWithoutRunning(string fileName)
        {
            var output = CaptureError(() => Assert.IsTrue(WorkflowRunner.Check(fileName, new())));
            Assert.AreEqual(string.Empty, output);
        }

        [TestMethod]
        public void Check_MissingTypes_Fails()
        {
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
            File.WriteAllText(path, MissingTypesWorkflow);
            try
            {
                var output = CaptureError(() => Assert.IsFalse(WorkflowRunner.Check(path, new())));
                StringAssert.Contains(output, "UnknownDummyType");
            }
            finally { File.Delete(path); }
        }

        static string RunAndCaptureError(string fileName)
        {
            try { WorkflowRunner.Run(fileName, new()); }
            catch (WorkflowRunnerException ex) { return ex.ToString(); }
            return string.Empty;
        }

        static string CaptureError(Action action)
        {
            var originalError = Console.Error;
            var writer = new StringWriter();
            Console.SetError(writer);
            try
            {
                action();
            }
            finally
            {
                Console.SetError(originalError);
            }
            return writer.ToString();
        }
    }
}
