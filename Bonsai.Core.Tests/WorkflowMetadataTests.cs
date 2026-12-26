using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml;

namespace Bonsai.Core.Tests
{
    [TestClass]
    public class WorkflowMetadataTests
    {
        const string MappingRulesWorkflowName = "WorkflowMetadata.Properties.MappingRules.bonsai";
        const string UITypeEditorTypeName = "System.Drawing.Design.UITypeEditor";

        static Stream LoadEmbeddedResource(string name)
        {
            var qualifierType = typeof(WorkflowMetadataTests);
            return qualifierType.Assembly.GetManifestResourceStream(qualifierType.Namespace + "." + name);
        }

        static IEnumerable<string> GetEmbeddedWorkflowNames()
        {
            var prefix = typeof(WorkflowMetadataTests).Namespace + ".";
            return typeof(WorkflowMetadataTests).Assembly
                .GetManifestResourceNames()
                .Where(name => name.StartsWith(prefix) && name.EndsWith(".bonsai"))
                .Select(name => name.Substring(prefix.Length));
        }

        static WorkflowMetadata ReadMetadata(string name)
        {
            using var stream = LoadEmbeddedResource(name);
            using var reader = XmlReader.Create(stream);
            return WorkflowBuilder.ReadMetadata(reader);
        }

        static WorkflowMetadata ReadMetadata(string name, Func<AssemblyName, Assembly> assemblyResolver)
        {
            using var stream = LoadEmbeddedResource(name);
            using var reader = XmlReader.Create(stream);
            return WorkflowBuilder.ReadMetadata(reader, assemblyResolver);
        }

        static WorkflowMetadata ReadMetadataFromText(string text, Func<AssemblyName, Assembly> assemblyResolver)
        {
            using var reader = XmlReader.Create(new StringReader(text));
            return WorkflowBuilder.ReadMetadata(reader, assemblyResolver);
        }

        static string FormatProperty(string name, Type propertyType, string description, string category, string editorTypeName, string converterTypeName)
        {
            return $"{name} : {propertyType?.FullName} | {description} | {category} | {editorTypeName} | {converterTypeName}";
        }

        static string FormatUnresolvedProperty(string name)
        {
            return $"{name} : resolved at run time";
        }

        static string GetPropertyName(string formattedProperty)
        {
            return formattedProperty.Substring(0, formattedProperty.IndexOf(" : ", StringComparison.Ordinal));
        }

        static string FormatProperty(WorkflowPropertyMetadata property)
        {
            return FormatProperty(
                property.Name,
                property.PropertyType,
                property.Description,
                property.Category,
                property.EditorTypeName,
                property.ConverterTypeName);
        }

        static bool TryLoadIncludedWorkflows(ExpressionBuilderGraph workflow, HashSet<string> includePaths)
        {
            foreach (var node in workflow)
            {
                var element = ExpressionBuilder.GetWorkflowElement(node.Value);
                if (element is IncludeWorkflowBuilder includeBuilder)
                {
                    if (string.IsNullOrEmpty(includeBuilder.Path))
                        continue;
                    if (!includePaths.Add(includeBuilder.Path))
                        return false;

                    _ = includeBuilder.ArgumentRange;
                    var loaded = includeBuilder.Workflow != null &&
                        TryLoadIncludedWorkflows(includeBuilder.Workflow, includePaths);
                    includePaths.Remove(includeBuilder.Path);
                    if (!loaded)
                        return false;
                }
                else if (element is IWorkflowExpressionBuilder workflowBuilder &&
                         workflowBuilder.Workflow != null &&
                         !TryLoadIncludedWorkflows(workflowBuilder.Workflow, includePaths))
                {
                    return false;
                }
            }

            return true;
        }

        static string[] GetDescriptorProperties(string name)
        {
            WorkflowBuilder workflowBuilder;
            using (var stream = LoadEmbeddedResource(name))
            using (var reader = XmlReader.Create(stream))
            {
                reader.MoveToContent();
                workflowBuilder = (WorkflowBuilder)WorkflowBuilder.Serializer.Deserialize(reader);
            }

            if (!TryLoadIncludedWorkflows(workflowBuilder.Workflow, new HashSet<string>()))
                return null;

            var properties = new List<string>();
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(workflowBuilder.Workflow))
            {
                Type propertyType;
                try { propertyType = property.PropertyType; }
                catch (IndexOutOfRangeException) { continue; }

                var editor = property.Attributes[typeof(EditorAttribute)] as EditorAttribute;
                var editorTypeName = editor != null && editor.EditorBaseTypeName?.Split(',')[0].Trim() == UITypeEditorTypeName
                    ? editor.EditorTypeName
                    : null;
                var converter = property.Attributes[typeof(TypeConverterAttribute)] as TypeConverterAttribute;
                var converterTypeName = string.IsNullOrEmpty(converter?.ConverterTypeName) ? null : converter.ConverterTypeName;
                properties.Add(FormatProperty(
                    property.Name,
                    propertyType,
                    property.Description,
                    property.Category,
                    editorTypeName,
                    converterTypeName));
            }

            return properties.ToArray();
        }

        [TestMethod]
        public void ArgumentRange_TwoInputs_UpperBoundIsTwo()
        {
            var metadata = ReadMetadata("IncludeWorkflow.ArgumentRange.TwoInputs.bonsai");
            Assert.AreEqual(Range.Create(0, 2), metadata.ArgumentRange);
        }

        [TestMethod]
        public void ArgumentRange_DisabledInput_IsExcluded()
        {
            var metadata = ReadMetadata("WorkflowMetadata.ArgumentRange.DisabledInput.bonsai");
            Assert.AreEqual(Range.Create(0, 1), metadata.ArgumentRange);
        }

        [TestMethod]
        public void GetProperties_MappingRules_KeepsResolvableProperties()
        {
            // Mappings that are disabled, have no target, target a missing or hidden member, or target
            // members of different types are left out, and renamed properties use the externalized name.
            var metadata = ReadMetadata(MappingRulesWorkflowName);
            var names = metadata.GetProperties().Select(property => property.Name).ToArray();
            CollectionAssert.AreEquivalent(
                new[]
                {
                    "DueTime",
                    "Interval",
                    "LegacyDueTime",
                    "SharedDueTime",
                    "Operand",
                    "Source",
                    "NestedDueTime",
                    "IncludedDueTime",
                    "KeySelector",
                    "Scheduler",
                    "SubjectName"
                },
                names);
        }

        [TestMethod]
        public void GetProperties_CustomDescriptorMember_ReportsUnknownType()
        {
            // A member declared only by the type description provider of the target keeps its
            // mapping with an unknown type.
            var properties = ReadMetadata("WorkflowMetadata.Properties.CustomDescriptorMember.bonsai").GetProperties();
            CollectionAssert.AreEqual(
                new[] { "Value", "Gain" },
                properties.Select(property => property.Name).ToArray());
            Assert.AreEqual(typeof(int), properties[0].PropertyType);
            Assert.IsNull(properties[1].PropertyType);
            Assert.AreEqual("The gain applied by the operator.", properties[1].Description);
        }

        [TestMethod]
        public void GetProperties_EmbeddedWorkflows_MatchesTypeDescriptor()
        {
            // The externalized properties of every embedded workflow match the type descriptor of the
            // loaded workflow, in the same order.
            var comparedWorkflows = new List<string>();
            foreach (var name in GetEmbeddedWorkflowNames())
            {
                var expected = GetDescriptorProperties(name);
                if (expected == null)
                    continue;

                var properties = ReadMetadata(name).GetProperties();
                var unresolvedNames = new HashSet<string>(properties
                    .Where(property => property.PropertyType == null)
                    .Select(property => property.Name));
                expected = expected
                    .Select(property => unresolvedNames.Contains(GetPropertyName(property))
                        ? FormatUnresolvedProperty(GetPropertyName(property))
                        : property)
                    .ToArray();
                var actual = properties
                    .Select(property => property.PropertyType == null
                        ? FormatUnresolvedProperty(property.Name)
                        : FormatProperty(property))
                    .ToArray();
                CollectionAssert.AreEqual(
                    expected,
                    actual,
                    $"{name}{Environment.NewLine}expected:{Environment.NewLine}{string.Join(Environment.NewLine, expected)}" +
                    $"{Environment.NewLine}actual:{Environment.NewLine}{string.Join(Environment.NewLine, actual)}");
                comparedWorkflows.Add(name);
            }

            CollectionAssert.Contains(comparedWorkflows, MappingRulesWorkflowName);
        }

        [TestMethod]
        public void GetProperties_MetadataLoadContext_MatchesRuntimeTypes()
        {
            // Properties read through a metadata load context match those read at run time, and every
            // property type comes from the load context.
            var testDirectory = Path.GetDirectoryName(typeof(WorkflowMetadataTests).Assembly.Location);
            var assemblyPaths = Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
                .Concat(Directory.GetFiles(testDirectory, "*.dll"));
            var coreAssemblyName = typeof(object).Assembly.GetName().Name;
            using var context = new MetadataLoadContext(new PathAssemblyResolver(assemblyPaths), coreAssemblyName);

            var expected = ReadMetadata(MappingRulesWorkflowName).GetProperties();
            var actual = ReadMetadata(MappingRulesWorkflowName, context.LoadFromAssemblyName).GetProperties();
            CollectionAssert.AreEqual(
                expected.Select(FormatProperty).ToArray(),
                actual.Select(FormatProperty).ToArray());
            Assert.IsTrue(actual.All(property => property.PropertyType.Assembly is not null &&
                context.GetAssemblies().Contains(property.PropertyType.Assembly)));
        }

        [TestMethod]
        public void GetProperties_MissingInclude_ThrowsInvalidOperationException()
        {
            var metadata = ReadMetadataFromText(
                """
                <WorkflowBuilder xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns="https://bonsai-rx.org/2018/workflow">
                  <Workflow>
                    <Nodes>
                      <Expression xsi:type="ExternalizedMapping">
                        <Property Name="DueTime" />
                      </Expression>
                      <Expression xsi:type="IncludeWorkflow" Path="Bonsai.Core.Tests:Missing.bonsai" />
                    </Nodes>
                    <Edges>
                      <Edge From="0" To="1" Label="Source1" />
                    </Edges>
                  </Workflow>
                </WorkflowBuilder>
                """,
                Assembly.Load);
            Assert.ThrowsException<InvalidOperationException>(() => metadata.GetProperties());
        }

        [TestMethod]
        public void GetProperties_MissingAssembly_ThrowsFileNotFoundException()
        {
            // A missing assembly prevents reading the properties, while the argument range is still
            // available.
            var metadata = ReadMetadataFromText(
                """
                <WorkflowBuilder xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                                 xmlns:missing="clr-namespace:Missing;assembly=Missing.Assembly"
                                 xmlns="https://bonsai-rx.org/2018/workflow">
                  <Workflow>
                    <Nodes>
                      <Expression xsi:type="ExternalizedMapping">
                        <Property Name="Value" />
                      </Expression>
                      <Expression xsi:type="Combinator">
                        <Combinator xsi:type="missing:Operator" />
                      </Expression>
                    </Nodes>
                    <Edges>
                      <Edge From="0" To="1" Label="Source1" />
                    </Edges>
                  </Workflow>
                </WorkflowBuilder>
                """,
                assemblyName => assemblyName.Name == "Missing.Assembly" ? null : Assembly.Load(assemblyName));
            Assert.AreEqual(Range.Create(0, 0), metadata.ArgumentRange);
            Assert.ThrowsException<FileNotFoundException>(() => metadata.GetProperties());
        }

        [TestMethod]
        public void GetReferencedAssemblies_IncludedWorkflow_ReturnsNamesAsWritten()
        {
            // Assembly names come from element types, type arguments and included workflows, as
            // written and without resolving any type, while the values set on an include are ignored.
            var includedPath = Path.Combine(Path.GetTempPath(), $"Bonsai.Core.Tests.{Guid.NewGuid():N}.bonsai");
            File.WriteAllText(
                includedPath,
                """
                <WorkflowBuilder xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                                 xmlns:included="clr-namespace:Included;assembly=Included.Assembly"
                                 xmlns="https://bonsai-rx.org/2018/workflow">
                  <Workflow>
                    <Nodes>
                      <Expression xsi:type="Combinator">
                        <Combinator xsi:type="included:Operator" />
                      </Expression>
                    </Nodes>
                    <Edges />
                  </Workflow>
                </WorkflowBuilder>
                """);
            try
            {
                var metadata = ReadMetadataFromText(
                    $"""
                    <WorkflowBuilder xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"
                                     xmlns:argument="clr-namespace:Arguments;assembly=Argument.Assembly"
                                     xmlns:ignored="clr-namespace:Ignored;assembly=Ignored.Assembly"
                                     xmlns="https://bonsai-rx.org/2018/workflow">
                      <Workflow>
                        <Nodes>
                          <Expression xsi:type="WorkflowProperty" TypeArguments="argument:Value" />
                          <Expression xsi:type="IncludeWorkflow" Path="{includedPath}">
                            <Value xsi:type="ignored:Value" />
                          </Expression>
                        </Nodes>
                        <Edges />
                      </Workflow>
                    </WorkflowBuilder>
                    """,
                    assemblyName => null);
                CollectionAssert.AreEqual(
                    new[] { "Bonsai.Core", "Argument.Assembly", "Included.Assembly" },
                    metadata.GetReferencedAssemblies().Select(assemblyName => assemblyName.Name).ToArray());
            }
            finally
            {
                File.Delete(includedPath);
            }
        }

        [TestMethod]
        public void GetReferencedAssemblies_EmbeddedInclude_IncludesContainingAssembly()
        {
            // An assembly containing an included workflow is referenced even when the included
            // workflow uses no type declared in it.
            var metadata = ReadMetadataFromText(
                """
                <WorkflowBuilder xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns="https://bonsai-rx.org/2018/workflow">
                  <Workflow>
                    <Nodes>
                      <Expression xsi:type="IncludeWorkflow" Path="Bonsai.Core.Tests:WorkflowMetadata.ArgumentRange.DisabledInput.bonsai" />
                    </Nodes>
                    <Edges />
                  </Workflow>
                </WorkflowBuilder>
                """,
                Assembly.Load);
            CollectionAssert.AreEqual(
                new[] { "Bonsai.Core", "Bonsai.Core.Tests" },
                metadata.GetReferencedAssemblies().Select(assemblyName => assemblyName.Name).ToArray());
        }

        [TestMethod]
        public void WorkflowBuilder_ResolverMetadata_ThrowsArgumentException()
        {
            // Metadata read with an assembly resolver has no workflow markup or extension types, and cannot
            // be used to create a workflow.
            var metadata = ReadMetadata(MappingRulesWorkflowName, Assembly.Load);
            Assert.IsNull(metadata.WorkflowMarkup);
            Assert.AreEqual(0, metadata.GetExtensionTypes().Length);
            Assert.ThrowsException<ArgumentException>(() => new WorkflowBuilder(metadata));
        }
    }
}
