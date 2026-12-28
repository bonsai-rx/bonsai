using System;
using System.IO;
using System.Linq;
using System.Xml;
using Bonsai.Configuration;
using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Bonsai.Tests;

// Stand-in type used only as the generic type argument in the test workflow, so its assembly
// can be mapped to a package and asserted as a dependency.
public sealed class GenericArgumentMarker
{
}

[TestClass]
public sealed class DependencyInspectorTests
{
    const string ArgumentAssembly = "Bonsai.Tests";
    const string ArgumentPackageId = "Fake.ArgumentTypePackage";
    const string ArgumentPackageVersion = "4.5.6";

    const string CoreAssembly = "Bonsai.Core";
    const string CorePackageId = "Bonsai.Core";
    const string CorePackageVersion = "1.0.0";

    // The assembly location uses the default Packages\<id>.<version> layout so the package mapping
    // resolves Bonsai.Core to its package id, using the realistic Bonsai.Core package id.
    static readonly string CorePackageLocation = $@"Packages\{CorePackageId}.{CorePackageVersion}\lib\{CoreAssembly}.dll";

    static readonly string CoreConfigurationMarkup =
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <PackageConfiguration xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <Packages>
            <Package id="{CorePackageId}" version="{CorePackageVersion}" />
          </Packages>
          <AssemblyReferences>
            <AssemblyReference assemblyName="{CoreAssembly}" />
          </AssemblyReferences>
          <AssemblyLocations>
            <AssemblyLocation assemblyName="{CoreAssembly}" processorArchitecture="MSIL" location="{CorePackageLocation}" />
          </AssemblyLocations>
          <LibraryFolders>
          </LibraryFolders>
        </PackageConfiguration>
        """;

    // A configuration file is loaded from disk so that ConfigurationFile is populated through the
    // public Load entry point. The single assembly location maps the test assembly to a fake package
    // following the default Packages\<id>.<version> layout that GetAssemblyPackageReference parses.
    static readonly string ConfigurationMarkup =
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <PackageConfiguration xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <Packages>
            <Package id="{ArgumentPackageId}" version="{ArgumentPackageVersion}" />
          </Packages>
          <AssemblyReferences>
            <AssemblyReference assemblyName="{ArgumentAssembly}" />
          </AssemblyReferences>
          <AssemblyLocations>
            <AssemblyLocation assemblyName="{ArgumentAssembly}" processorArchitecture="MSIL" location="Packages\{ArgumentPackageId}.{ArgumentPackageVersion}\lib\{ArgumentAssembly}.dll" />
          </AssemblyLocations>
          <LibraryFolders>
          </LibraryFolders>
        </PackageConfiguration>
        """;

    static string[] GetWorkflowPackageIds(string configurationMarkup, params ExpressionBuilder[] nodes)
    {
        var workflow = new WorkflowBuilder();
        foreach (var node in nodes)
            workflow.Workflow.Add(node);

        var tempDirectory = Path.Combine(Path.GetTempPath(), $"Bonsai.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        try
        {
            var workflowPath = Path.Combine(tempDirectory, "Workflow.bonsai");
            using (var writer = XmlWriter.Create(workflowPath))
            {
                WorkflowBuilder.Serializer.Serialize(writer, workflow);
            }

            var configurationPath = Path.Combine(tempDirectory, "Bonsai.config");
            File.WriteAllText(configurationPath, configurationMarkup);
            var configuration = ConfigurationHelper.Load(configurationPath);
            var dependencies = DependencyInspector.GetPackageDependencies(new[] { workflowPath }, configuration);
            return dependencies.Select(package => package.Id).ToArray();
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [TestMethod]
    // Regression test for https://github.com/bonsai-rx/bonsai/issues/2338
    public void GetPackageDependencies_GenericArgumentInDistinctAssembly_IncludesArgumentPackage()
    {
        var packageIds = GetWorkflowPackageIds(
            ConfigurationMarkup,
            new CombinatorBuilder { Combinator = new WorkflowProperty<GenericArgumentMarker>() });
        CollectionAssert.Contains(packageIds, ArgumentPackageId, "the generic argument package should be collected as a dependency");
    }

    [TestMethod]
    // Regression test for https://github.com/bonsai-rx/bonsai/issues/2336
    public void GetPackageDependencies_AssemblyCollectedTwice_ReturnsPackageOnce()
    {
        var packageIds = GetWorkflowPackageIds(
            CoreConfigurationMarkup,
            new CombinatorBuilder { Combinator = new Reactive.Timer() });
        var distinctCount = packageIds.Distinct(StringComparer.OrdinalIgnoreCase).Count();

        Assert.AreEqual(distinctCount, packageIds.Length, "the collected package ids should contain no duplicates");
        Assert.AreEqual(1, packageIds.Count(id => string.Equals(id, CorePackageId, StringComparison.OrdinalIgnoreCase)), "the core package should appear exactly once");
    }

    [TestMethod]
    public void GetPackageDependencies_MissingIncludedWorkflow_ReturnsWorkflowDependencies()
    {
        // A workflow contributes its own dependencies even when its included workflow files cannot be found.
        var packageIds = GetWorkflowPackageIds(
            ConfigurationMarkup,
            new IncludeWorkflowBuilder { Path = Path.Combine("Missing", "Workflow.bonsai") },
            new CombinatorBuilder { Combinator = new WorkflowProperty<GenericArgumentMarker>() });
        CollectionAssert.Contains(packageIds, ArgumentPackageId);
    }

    [TestMethod]
    public void GetPackageDependencies_EmbeddedInclude_ReturnsContainingPackage()
    {
        // The assembly containing an included workflow as an embedded resource is a dependency.
        var packageIds = GetWorkflowPackageIds(
            ConfigurationMarkup,
            new IncludeWorkflowBuilder { Path = $"{ArgumentAssembly}:Included" });
        CollectionAssert.Contains(packageIds, ArgumentPackageId);
    }
}
