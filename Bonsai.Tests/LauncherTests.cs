using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Tests;

[TestClass]
[DoNotParallelize]
public sealed class LauncherTests
{
    const string InvalidXml = "not xml";

    const string ExternalizedTimerWorkflow =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <WorkflowBuilder Version="2.9.0"
                         xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                         xmlns:rx="clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core"
                         xmlns="https://bonsai-rx.org/2018/workflow">
          <Workflow>
            <Nodes>
              <Expression xsi:type="ExternalizedMapping">
                <Property Name="DueTime" />
              </Expression>
              <Expression xsi:type="Combinator">
                <Combinator xsi:type="rx:Timer">
                  <rx:DueTime>PT0S</rx:DueTime>
                  <rx:Period>PT0S</rx:Period>
                </Combinator>
              </Expression>
            </Nodes>
            <Edges>
              <Edge From="0" To="1" Label="Source1" />
            </Edges>
          </Workflow>
        </WorkflowBuilder>
        """;

    const string MissingTypeWorkflow =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <WorkflowBuilder Version="2.9.0"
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

    const string DivideByZeroWorkflow =
        """
        <?xml version="1.0" encoding="utf-8"?>
        <WorkflowBuilder Version="2.9.0"
                         xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                         xmlns:rx="clr-namespace:Bonsai.Reactive;assembly=Bonsai.Core"
                         xmlns:sys="clr-namespace:System;assembly=mscorlib"
                         xmlns="https://bonsai-rx.org/2018/workflow">
          <Workflow>
            <Nodes>
              <Expression xsi:type="Combinator">
                <Combinator xsi:type="rx:Timer">
                  <rx:DueTime>PT0S</rx:DueTime>
                  <rx:Period>PT0S</rx:Period>
                </Combinator>
              </Expression>
              <Expression xsi:type="Divide">
                <Operand xsi:type="WorkflowProperty" TypeArguments="sys:Int64">
                  <Value>0</Value>
                </Operand>
              </Expression>
            </Nodes>
            <Edges>
              <Edge From="0" To="1" Label="Source1" />
            </Edges>
          </Workflow>
        </WorkflowBuilder>
        """;

    [TestMethod]
    public void LaunchWorkflowCheck_NoWorkflowFile_ReturnsError()
    {
        var output = CaptureError(() => Launcher.LaunchWorkflowCheck(null, new()), out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, Properties.Resources.WorkflowFileNotSpecifiedWarning);
    }

    [TestMethod]
    public void LaunchWorkflowCheck_MissingWorkflowFile_ReportsMessageOnly()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
        var output = CaptureError(() => Launcher.LaunchWorkflowCheck(path, new()), out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        Assert.AreEqual($"The workflow file '{path}' does not exist.{Environment.NewLine}", output);
    }

    [TestMethod]
    public void LaunchExportImage_MissingWorkflowFile_ReportsMessageOnly()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
        var output = CaptureError(() => Launcher.LaunchExportImage(path, "image.svg", packageConfiguration: null), out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        Assert.AreEqual($"The workflow file '{path}' does not exist.{Environment.NewLine}", output);
    }

    [TestMethod]
    public void LaunchWorkflowCheck_ValidPropertyValue_ReturnsNormalExit()
    {
        var output = CheckWorkflow(ExternalizedTimerWorkflow, out var exitCode, ("DueTime", "00:00:01"));
        Assert.AreEqual(Program.NormalExitCode, exitCode);
        Assert.AreEqual(string.Empty, output);
    }

    [TestMethod]
    public void LaunchWorkflowCheck_InvalidPropertyValue_ReportsValueAndType()
    {
        var output = CheckWorkflow(ExternalizedTimerWorkflow, out var exitCode, ("DueTime", "abc"));
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, "abc is not a valid value for TimeSpan");
    }

    [TestMethod]
    public void LaunchWorkflowCheck_InvalidXml_ReturnsError()
    {
        var output = CheckWorkflow(InvalidXml, out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, "is not a valid workflow");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LaunchWorkflowPlayer_CompletedWorkflow_ReturnsNormalExit(bool debugger)
    {
        var output = RunWorkflow(ExternalizedTimerWorkflow, debugger, out var exitCode);
        Assert.AreEqual(Program.NormalExitCode, exitCode);
        Assert.AreEqual(string.Empty, output);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LaunchWorkflowPlayer_BuildError_ReturnsError(bool debugger)
    {
        var output = RunWorkflow(MissingTypeWorkflow, debugger, out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, "UnknownDummyType");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LaunchWorkflowPlayer_RuntimeError_ReturnsError(bool debugger)
    {
        var output = RunWorkflow(DivideByZeroWorkflow, debugger, out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, nameof(DivideByZeroException));
    }

    [TestMethod]
    public void LaunchWorkflowPlayer_InvalidXml_ReturnsError()
    {
        var output = RunWorkflow(InvalidXml, debugger: false, out var exitCode);
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, "is not a valid workflow");
    }

    [TestMethod]
    public void LaunchWorkflowPlayer_InvalidPropertyValue_ReportsValueAndType()
    {
        var output = RunWorkflow(ExternalizedTimerWorkflow, debugger: false, out var exitCode, ("DueTime", "abc"));
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(output, "abc is not a valid value for TimeSpan");
    }

    static string CheckWorkflow(string workflow, out int exitCode, params (string Name, string Value)[] properties)
    {
        var propertyAssignments = GetPropertyAssignments(properties);
        return WithWorkflowFile(workflow, out exitCode, path => Launcher.LaunchWorkflowCheck(path, propertyAssignments));
    }

    static string RunWorkflow(string workflow, bool debugger, out int exitCode, params (string Name, string Value)[] properties)
    {
        var propertyAssignments = GetPropertyAssignments(properties);
        return WithWorkflowFile(workflow, out exitCode, path => Launcher.LaunchWorkflowPlayer(
            path,
            layoutPath: null,
            packageConfiguration: null,
            propertyAssignments,
            debugger));
    }

    static Dictionary<string, string> GetPropertyAssignments((string Name, string Value)[] properties)
    {
        var propertyAssignments = new Dictionary<string, string>();
        foreach (var (name, value) in properties)
            propertyAssignments.Add(name, value);
        return propertyAssignments;
    }

    static string WithWorkflowFile(string workflow, out int exitCode, Func<string, int> launch)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bonsai");
        File.WriteAllText(path, workflow);
        try { return CaptureError(() => launch(path), out exitCode); }
        finally { File.Delete(path); }
    }

    static string CaptureError(Func<int> launch, out int exitCode)
    {
        var originalError = Console.Error;
        var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            exitCode = launch();
        }
        finally
        {
            Console.SetError(originalError);
        }
        return writer.ToString();
    }
}
