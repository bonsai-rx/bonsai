using System.CommandLine;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Tests;

[TestClass]
public sealed class BonsaiCommandTests
{
    readonly BonsaiCommand command = new();

    static void AssertNoErrors(ParseResult parseResult)
    {
        Assert.AreEqual(0, parseResult.Errors.Count, string.Join(", ", parseResult.Errors));
    }

    static void AssertError(ParseResult parseResult, string message)
    {
        Assert.AreEqual(1, parseResult.Errors.Count, string.Join(", ", parseResult.Errors));
        StringAssert.Contains(parseResult.Errors[0].Message, message);
    }

    [TestMethod]
    public void Parse_WorkflowAfterStart_ReadsWorkflow()
    {
        var parseResult = command.Parse(["--start", "workflow.bonsai"]);
        AssertNoErrors(parseResult);
        Assert.IsTrue(parseResult.GetValue(command.Start));
        Assert.AreEqual(Path.GetFullPath("workflow.bonsai"), parseResult.GetValue(command.Workflow).FullName);
    }

    [TestMethod]
    public void Parse_SecondPositionalArgument_ReportsError()
    {
        var parseResult = command.Parse(["first.bonsai", "second.bonsai"]);
        AssertError(parseResult, "second.bonsai");
    }

    [TestMethod]
    public void Parse_UnknownOption_ReportsError()
    {
        var parseResult = command.Parse(["workflow.bonsai", "--strat"]);
        AssertError(parseResult, "--strat");
    }

    [TestMethod]
    public void Parse_UnknownOptionWithoutWorkflow_ReportsError()
    {
        // An unknown option must not be taken as the workflow file when no workflow is specified.
        var parseResult = command.Parse(["--strat"]);
        AssertError(parseResult, "Unrecognized command or argument '--strat'.");
    }

    [TestMethod]
    [DataRow("--check")]
    [DataRow("--export-image", "workflow.svg")]
    public void Parse_WorkflowActionWithoutWorkflow_ReportsError(params string[] args)
    {
        var parseResult = command.Parse(args);
        AssertError(parseResult, $"The {args[0]} option requires a workflow file.");
    }

    [TestMethod]
    public void Parse_CheckWithFolder_ReportsError()
    {
        var parseResult = command.Parse(["--check", Path.GetTempPath()]);
        AssertError(parseResult, "The --check option requires a workflow file.");
    }

    [TestMethod]
    [DataRow("-calibration.bonsai")]
    [DataRow("-Calibration.BONSAI")]
    public void Parse_WorkflowStartingWithDash_ReadsWorkflow(string fileName)
    {
        var parseResult = command.Parse([fileName]);
        AssertNoErrors(parseResult);
        Assert.AreEqual(Path.GetFullPath(fileName), parseResult.GetValue(command.Workflow).FullName);
    }

    [TestMethod]
    public void Parse_ExistingFolderStartingWithDash_ReadsWorkingDirectory()
    {
        var folderName = "-" + Path.GetRandomFileName();
        Directory.CreateDirectory(folderName);
        try
        {
            var parseResult = command.Parse([folderName]);
            AssertNoErrors(parseResult);
            Assert.AreEqual(Path.GetFullPath(folderName), parseResult.GetValue(command.Workflow).FullName);
        }
        finally { Directory.Delete(folderName); }
    }

    [TestMethod]
    public void Invoke_ParseError_WritesErrorWithoutHelp()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var parseResult = command.Parse(["--strat"]);
        var exitCode = parseResult.Invoke(new() { Output = output, Error = error });
        Assert.AreEqual(Program.ErrorExitCode, exitCode);
        StringAssert.Contains(error.ToString(), "Unrecognized command or argument '--strat'.");
        Assert.IsFalse(output.ToString().Contains("Usage:"), output.ToString());
    }

    [TestMethod]
    public void Invoke_HelpOption_WritesHelp()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var parseResult = command.Parse(["--help"]);
        var exitCode = parseResult.Invoke(new() { Output = output, Error = error });
        Assert.AreEqual(Program.NormalExitCode, exitCode);
        StringAssert.Contains(output.ToString(), "Usage:");
        Assert.AreEqual(string.Empty, error.ToString());
    }

    [TestMethod]
    [DataRow("--gallery")]
    [DataRow("--no-boot")]
    [DataRow("--package-manager")]
    [DataRow("--package-manager:updates")]
    [DataRow("--export-package", "workflow.bonsai")]
    [DataRow("workflow.bonsai")]
    public void TargetsLocalEnvironment_UserLaunch_ReturnsTrue(params string[] args)
    {
        var parseResult = command.Parse(args);
        AssertNoErrors(parseResult);
        Assert.IsTrue(command.TargetsLocalEnvironment(parseResult));
    }

    [TestMethod]
    [DataRow("--init")]
    [DataRow("--info")]
    [DataRow("--package-manager", "--no-env")]
    [DataRow("--reload-editor", "--@pipe", "pipe")]
    [DataRow("--package-manager", "--@pipe", "pipe")]
    public void TargetsLocalEnvironment_RelaunchOrEnvironmentCommand_ReturnsFalse(params string[] args)
    {
        // A process started by the bootstrapper carries a pipe and must keep running in the
        // installation that started it, which honors a --no-env given to the first launch.
        var parseResult = command.Parse(args);
        AssertNoErrors(parseResult);
        Assert.IsFalse(command.TargetsLocalEnvironment(parseResult));
    }

    [TestMethod]
    public void Parse_InlinePropertyValue_ReadsAssignment()
    {
        var parseResult = command.Parse(["--property:A=1"]);
        AssertNoErrors(parseResult);
        Assert.AreEqual("1", parseResult.GetValue(command.PropertyAssignments)["A"]);
    }

    [TestMethod]
    public void Parse_SeparatePropertyValue_ReadsAssignment()
    {
        var parseResult = command.Parse(["--property", "A=1"]);
        AssertNoErrors(parseResult);
        Assert.AreEqual("1", parseResult.GetValue(command.PropertyAssignments)["A"]);
    }

    [TestMethod]
    public void Parse_PropertyShorthand_ReadsAssignment()
    {
        var parseResult = command.Parse(["-p", "A=1"]);
        AssertNoErrors(parseResult);
        Assert.AreEqual("1", parseResult.GetValue(command.PropertyAssignments)["A"]);
    }

    [TestMethod]
    public void Parse_RepeatedProperty_ReadsAllAssignments()
    {
        var parseResult = command.Parse(["--property:A=1", "--start", "--property", "B=2"]);
        AssertNoErrors(parseResult);
        var assignments = parseResult.GetValue(command.PropertyAssignments);
        Assert.AreEqual("1", assignments["A"]);
        Assert.AreEqual("2", assignments["B"]);
    }

    [TestMethod]
    public void Parse_PropertyBeforeWorkflow_ReadsWorkflow()
    {
        var parseResult = command.Parse(["--property", "A=1", "workflow.bonsai"]);
        AssertNoErrors(parseResult);
        Assert.AreEqual(1, parseResult.GetValue(command.PropertyAssignments).Count);
        Assert.AreEqual(Path.GetFullPath("workflow.bonsai"), parseResult.GetValue(command.Workflow).FullName);
    }

    [TestMethod]
    public void Parse_DuplicatePropertyName_ReportsError()
    {
        var parseResult = command.Parse(["--property:A=1", "--property:A=2"]);
        AssertError(parseResult, "'A'");
    }

    [TestMethod]
    public void Parse_PropertyWithoutValue_ReportsError()
    {
        var parseResult = command.Parse(["--property", "A"]);
        AssertError(parseResult, "'A'");
    }

    [TestMethod]
    public void Parse_InlinePackageManagerUpdates_ReadsUpdates()
    {
        var parseResult = command.Parse(["--package-manager:updates"]);
        AssertNoErrors(parseResult);
        Assert.AreEqual(BonsaiCommand.PackageManagerUpdates, parseResult.GetValue(command.PackageManager));
    }

    [TestMethod]
    public void Parse_PackageManagerShorthand_ReadsOptionWithoutValue()
    {
        var parseResult = command.Parse(["-pm"]);
        AssertNoErrors(parseResult);
        Assert.IsNotNull(parseResult.GetResult(command.PackageManager));
        Assert.IsNull(parseResult.GetValue(command.PackageManager));
    }

    [TestMethod]
    public void Parse_PackageManagerUnknownValue_ReportsError()
    {
        var parseResult = command.Parse(["--package-manager", "workflow.bonsai"]);
        AssertError(parseResult, "workflow.bonsai");
    }

    [TestMethod]
    public void Parse_EditorScaleNotSpecified_ReadsOne()
    {
        var parseResult = command.Parse([]);
        AssertNoErrors(parseResult);
        Assert.AreEqual(1f, parseResult.GetValue(command.EditorScale));
    }

    [TestMethod]
    public void Parse_EditorScaleDecimalCommaCulture_ReadsInvariantFormat()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var parseResult = command.Parse(["--editor-scale", "1.5"]);
            AssertNoErrors(parseResult);
            Assert.AreEqual(1.5f, parseResult.GetValue(command.EditorScale));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [TestMethod]
    public void Parse_InvalidEditorScale_ReportsError()
    {
        var parseResult = command.Parse(["--editor-scale", "large"]);
        AssertError(parseResult, "'large'");
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("NaN")]
    [DataRow("Infinity")]
    public void Parse_NonPositiveEditorScale_ReportsError(string scale)
    {
        var parseResult = command.Parse(["--editor-scale", scale]);
        AssertError(parseResult, $"'{scale}'");
    }

    [TestMethod]
    public void Parse_ConcatenatedAlias_SelectsOption()
    {
        var parseResult = command.Parse(["--startnodebug"]);
        AssertNoErrors(parseResult);
        Assert.IsTrue(parseResult.GetValue(command.StartWithoutDebugging));
    }

    [TestMethod]
    public void Parse_NoEditorShorthand_SelectsNoEditorOnly()
    {
        // The shorthand -ne is shared by --no-editor and --no-env, and has always selected --no-editor.
        var parseResult = command.Parse(["-ne"]);
        AssertNoErrors(parseResult);
        Assert.IsTrue(parseResult.GetValue(command.SuppressEditor));
        Assert.IsFalse(parseResult.GetValue(command.SuppressEnvironment));
    }

    [TestMethod]
    public void Parse_InitShorthand_SelectsInitOnly()
    {
        // The shorthand -i is shared by --init and --info, and has always selected --init.
        var parseResult = command.Parse(["-i"]);
        AssertNoErrors(parseResult);
        Assert.IsTrue(parseResult.GetValue(command.InitializeEnvironment));
        Assert.IsFalse(parseResult.GetValue(command.DisplayEnvironmentInfo));
    }

    [TestMethod]
    public void GetForwardedArguments_ApplyOnceOptions_Omitted()
    {
        var parseResult = command.Parse(["--start", "--debug-scripts", "--property", "A=1", "workflow.bonsai"]);
        AssertNoErrors(parseResult);
        CollectionAssert.AreEqual(new string[0], command.GetForwardedArguments(parseResult).ToArray());
    }

    [TestMethod]
    public void GetForwardedArguments_DefaultEditorScale_Omitted()
    {
        var parseResult = command.Parse([]);
        CollectionAssert.AreEqual(new string[0], command.GetForwardedArguments(parseResult).ToArray());
    }

    [TestMethod]
    public void GetForwardedArguments_Aliases_WriteOptionNames()
    {
        var parseResult = command.Parse(["-ne", "-es", "1.5"]);
        AssertNoErrors(parseResult);
        CollectionAssert.AreEqual(
            new[] { "--editor-scale", "1.5", "--no-editor" },
            command.GetForwardedArguments(parseResult).ToArray());
    }

    [TestMethod]
    public void GetForwardedArguments_RelativeLibraryFolders_WriteFullPaths()
    {
        var parseResult = command.Parse(["--lib", "first", "-l", "second"]);
        AssertNoErrors(parseResult);
        CollectionAssert.AreEqual(
            new[] { "--lib", Path.GetFullPath("first"), "--lib", Path.GetFullPath("second") },
            command.GetForwardedArguments(parseResult).ToArray());
    }

    [TestMethod]
    public void GetForwardedArguments_Reparse_ReproducesArguments()
    {
        var parseResult = command.Parse(["-l", "lib", "-c", "-vl", "layout.xml", "-ei", "image.svg", "-es", "2", "workflow.bonsai"]);
        AssertNoErrors(parseResult);
        var forwardedArgs = command.GetForwardedArguments(parseResult).ToArray();
        var reparseResult = command.Parse([.. forwardedArgs, "workflow.bonsai"]);
        AssertNoErrors(reparseResult);
        CollectionAssert.AreEqual(forwardedArgs, command.GetForwardedArguments(reparseResult).ToArray());
    }
}
