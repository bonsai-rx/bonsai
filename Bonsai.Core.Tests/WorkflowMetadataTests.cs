using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace Bonsai.Core.Tests
{
    [TestClass]
    public class WorkflowMetadataTests
    {
        const string MappingRulesWorkflowName = "WorkflowMetadata.Properties.MappingRules.bonsai";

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
            return WorkflowMetadata.Read(reader);
        }

        static WorkflowMetadata ReadMetadata(string name, Func<AssemblyName, Assembly> assemblyResolver)
        {
            using var stream = LoadEmbeddedResource(name);
            using var reader = XmlReader.Create(stream);
            return WorkflowMetadata.Read(reader, assemblyResolver);
        }

        static string FormatProperty(WorkflowPropertyMetadata property)
        {
            return $"{property.Name} : {property.PropertyType?.FullName} | {property.Description} | {property.Category} | " +
                $"{property.IsReadOnly} | {property.GetEditorTypeName(DesignTypes.UITypeEditor)} | {property.ConverterTypeName}";
        }

        static WorkflowPropertyMetadata CreatePropertyMetadata(PropertyDescriptor property)
        {
            return new WorkflowPropertyMetadata(
                property.Name,
                property.PropertyType,
                property.IsReadOnly,
                property.Attributes,
                property.Description,
                property.Category);
        }

        static string FormatUnresolvedProperty(string name)
        {
            return $"{name} : resolved at run time";
        }

        static string GetPropertyName(string formattedProperty)
        {
            return formattedProperty.Substring(0, formattedProperty.IndexOf(" : ", StringComparison.Ordinal));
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
                workflowBuilder = WorkflowBuilder.Load(reader);
            }

            if (!TryLoadIncludedWorkflows(workflowBuilder.Workflow, new HashSet<string>()))
                return null;

            var properties = new List<string>();
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(workflowBuilder.Workflow))
            {
                try { _ = property.PropertyType; }
                catch (IndexOutOfRangeException) { continue; }

                properties.Add(FormatProperty(CreatePropertyMetadata(property)));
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

        static WorkflowBuilder CreateMappingWorkflow(ExpressionBuilder target, params string[] propertyNames)
        {
            var workflow = new WorkflowBuilder();
            var mapping = new ExternalizedMappingBuilder();
            foreach (var name in propertyNames)
                mapping.ExternalizedProperties.Add(new ExternalizedMapping { Name = name });
            var mappingNode = workflow.Workflow.Add(mapping);
            var targetNode = workflow.Workflow.Add(target);
            workflow.Workflow.AddEdge(mappingNode, targetNode, new ExpressionBuilderArgument());
            return workflow;
        }

        static XmlReader CreateReader(WorkflowBuilder workflow)
        {
            var builder = new StringBuilder();
            using (var writer = XmlWriter.Create(builder))
            {
                workflow.Save(writer);
            }

            return XmlReader.Create(new StringReader(builder.ToString()));
        }

        static WorkflowMetadata ReadMetadata(WorkflowBuilder workflow)
        {
            using var reader = CreateReader(workflow);
            return WorkflowMetadata.Read(reader);
        }

        static WorkflowMetadata ReadMetadata(WorkflowBuilder workflow, Func<AssemblyName, Assembly> assemblyResolver)
        {
            using var reader = CreateReader(workflow);
            return WorkflowMetadata.Read(reader, assemblyResolver);
        }

        static void AssertMatchesTypeDescriptor(WorkflowBuilder workflow)
        {
            var expected = TypeDescriptor.GetProperties(workflow.Workflow)
                .Cast<PropertyDescriptor>()
                .Select(CreatePropertyMetadata)
                .Select(FormatProperty)
                .ToArray();
            var actual = ReadMetadata(workflow).GetProperties()
                .Select(FormatProperty)
                .ToArray();
            Assert.AreNotEqual(0, expected.Length);
            CollectionAssert.AreEqual(
                expected,
                actual,
                $"{Environment.NewLine}expected:{Environment.NewLine}{string.Join(Environment.NewLine, expected)}" +
                $"{Environment.NewLine}actual:{Environment.NewLine}{string.Join(Environment.NewLine, actual)}");
        }

        [TestMethod]
        public void GetProperties_PropertyTypeAttributes_MatchesTypeDescriptor()
        {
            // Attributes declared on the type of a property are attributes of the property.
            AssertMatchesTypeDescriptor(CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new TypeAttributesCombinator() },
                nameof(TypeAttributesCombinator.AnnotatedTypeProperty)));
        }

        [TestMethod]
        public void GetProperties_MemberAttributes_MatchesTypeDescriptor()
        {
            // Editor and converter attributes declared on a member are attributes of the property,
            // whether their arguments are type names or types.
            AssertMatchesTypeDescriptor(CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new MemberAttributesCombinator() },
                nameof(MemberAttributesCombinator.TypeEditorProperty),
                nameof(MemberAttributesCombinator.ComponentEditorProperty),
                nameof(MemberAttributesCombinator.TypeConverterProperty),
                nameof(MemberAttributesCombinator.QualifiedNameConverterProperty)));
        }

        [TestMethod]
        public void GetProperties_PropertySource_MatchesTypeDescriptor()
        {
            // The value of a property source has the attributes of the member it was created from.
            AssertMatchesTypeDescriptor(CreateMappingWorkflow(
                new PropertySource<MemberAttributesCombinator, string> { MemberName = nameof(MemberAttributesCombinator.TypeEditorProperty) },
                nameof(PropertySource<MemberAttributesCombinator, string>.Value)));
        }

        [TestMethod]
        public void GetProperties_NonBrowsablePropertyType_MatchesTypeDescriptor()
        {
            // A property whose type is not browsable is left out unless its member is browsable.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new TypeAttributesCombinator() },
                nameof(TypeAttributesCombinator.NonBrowsableTypeProperty),
                nameof(TypeAttributesCombinator.BrowsableMemberProperty));
            var names = ReadMetadata(workflow).GetProperties()
                .Select(property => property.Name)
                .ToArray();
            CollectionAssert.AreEqual(new[] { nameof(TypeAttributesCombinator.BrowsableMemberProperty) }, names);
            AssertMatchesTypeDescriptor(workflow);
        }

        [TestMethod]
        public void GetEditorTypeName_BaseTypeName_SelectsEditorByBaseType()
        {
            // The editor of a property is selected by the full type name of its base type.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new MemberAttributesCombinator() },
                nameof(MemberAttributesCombinator.TypeEditorProperty),
                nameof(MemberAttributesCombinator.ComponentEditorProperty),
                nameof(MemberAttributesCombinator.MultipleEditorProperty));
            var properties = ReadMetadata(workflow).GetProperties().ToDictionary(property => property.Name);
            var typeEditorProperty = properties[nameof(MemberAttributesCombinator.TypeEditorProperty)];
            var componentEditorProperty = properties[nameof(MemberAttributesCombinator.ComponentEditorProperty)];
            var multipleEditorProperty = properties[nameof(MemberAttributesCombinator.MultipleEditorProperty)];
            Assert.AreEqual(MemberAttributesCombinator.EditorTypeName, typeEditorProperty.GetEditorTypeName(DesignTypes.UITypeEditor));
            Assert.AreEqual(MemberAttributesCombinator.EditorTypeName, typeEditorProperty.GetEditorTypeName("System.Drawing.Design.UITypeEditor"));
            Assert.IsNull(typeEditorProperty.GetEditorTypeName(MemberAttributesCombinator.ComponentEditorBaseTypeName));
            Assert.IsNull(componentEditorProperty.GetEditorTypeName(DesignTypes.UITypeEditor));
            Assert.AreEqual(
                MemberAttributesCombinator.EditorTypeName,
                componentEditorProperty.GetEditorTypeName(MemberAttributesCombinator.ComponentEditorBaseTypeName));
            Assert.AreEqual(MemberAttributesCombinator.EditorTypeName, multipleEditorProperty.GetEditorTypeName(DesignTypes.UITypeEditor));
            Assert.AreEqual(
                MemberAttributesCombinator.ComponentEditorTypeName,
                multipleEditorProperty.GetEditorTypeName(MemberAttributesCombinator.ComponentEditorBaseTypeName));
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
            var workflow = CreateMappingWorkflow(
                new IncludeWorkflowBuilder { Path = "Bonsai.Core.Tests:Missing" },
                nameof(Reactive.Timer.DueTime));
            var metadata = ReadMetadata(workflow);
            Assert.ThrowsException<InvalidOperationException>(() => metadata.GetProperties());
        }

        [TestMethod]
        public void GetProperties_MissingAssembly_ThrowsFileNotFoundException()
        {
            // A missing assembly prevents reading the properties, while the argument range is still
            // available.
            var testAssemblyName = typeof(MemberAttributesCombinator).Assembly.GetName().Name;
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new MemberAttributesCombinator() },
                nameof(MemberAttributesCombinator.TypeConverterProperty));
            var metadata = ReadMetadata(
                workflow,
                assemblyName => assemblyName.Name == testAssemblyName ? null : Assembly.Load(assemblyName));
            Assert.AreEqual(Range.Create(0, 0), metadata.ArgumentRange);
            Assert.ThrowsException<FileNotFoundException>(() => metadata.GetProperties());
        }

        [TestMethod]
        public void GetReferencedAssemblies_IncludedWorkflowFile_ReturnsDirectReferences()
        {
            // Assembly names come from element types and type arguments as written, and included
            // workflow files and values set on an include are ignored.
            var directory = Path.Combine(Path.GetTempPath(), $"Bonsai.Core.Tests.{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            try
            {
                const string PropertyName = nameof(WorkflowProperty<PolymorphicType>.Value);
                var includedPath = Path.Combine(directory, "Included.bonsai");
                SaveWorkflow(includedPath, CreateMappingWorkflow(
                    new CombinatorBuilder { Combinator = new WorkflowProperty<PolymorphicType>() },
                    PropertyName));
                var include = new IncludeWorkflowBuilder { Path = includedPath };
                _ = include.ArgumentRange;
                TypeDescriptor.GetProperties(include)[PropertyName].SetValue(include, new PolyType());

                var workflow = new WorkflowBuilder();
                workflow.Workflow.Add(new CombinatorBuilder { Combinator = new WorkflowProperty<XmlNodeType>() });
                workflow.Workflow.Add(include);
                var metadata = ReadMetadata(workflow);
                File.Delete(includedPath);
                CollectionAssert.AreEquivalent(
                    new[] { "Bonsai.Core", typeof(XmlNodeType).Assembly.GetName().Name },
                    metadata.GetReferencedAssemblies().Select(assemblyName => assemblyName.Name).ToArray());
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [TestMethod]
        public void GetReferencedAssemblies_EmbeddedInclude_IncludesContainingAssembly()
        {
            // An assembly containing an included workflow is referenced even when the included
            // workflow uses no type declared in it.
            var workflow = new WorkflowBuilder();
            workflow.Workflow.Add(new IncludeWorkflowBuilder { Path = "Bonsai.Core.Tests:WorkflowMetadata.ArgumentRange.DisabledInput" });
            var metadata = ReadMetadata(workflow);
            CollectionAssert.AreEqual(
                new[] { "Bonsai.Core", "Bonsai.Core.Tests" },
                metadata.GetReferencedAssemblies().Select(assemblyName => assemblyName.Name).ToArray());
        }

        static void SaveWorkflow(string path, WorkflowBuilder workflow)
        {
            using var writer = XmlWriter.Create(path);
            workflow.Save(writer);
        }

        [TestMethod]
        public void GetProperties_NestedRelativeInclude_ResolvesAgainstRootDirectory()
        {
            // Relative include paths are resolved against the directory of the root workflow at every
            // nesting level.
            var rootDirectory = Path.Combine(Path.GetTempPath(), $"Bonsai.Core.Tests.{Guid.NewGuid():N}");
            var extensionsDirectory = Path.Combine(rootDirectory, "Extensions");
            Directory.CreateDirectory(extensionsDirectory);
            try
            {
                const string PropertyName = nameof(Reactive.Take.Count);
                var rootPath = Path.Combine(rootDirectory, "Root.bonsai");
                SaveWorkflow(rootPath, CreateMappingWorkflow(
                    new IncludeWorkflowBuilder { Path = Path.Combine("Extensions", "First.bonsai") },
                    PropertyName));
                SaveWorkflow(Path.Combine(extensionsDirectory, "First.bonsai"), CreateMappingWorkflow(
                    new IncludeWorkflowBuilder { Path = Path.Combine("Extensions", "Second.bonsai") },
                    PropertyName));
                SaveWorkflow(Path.Combine(extensionsDirectory, "Second.bonsai"), CreateMappingWorkflow(
                    new CombinatorBuilder { Combinator = new Reactive.Take() },
                    PropertyName));

                var properties = WorkflowMetadata.Read(rootPath).GetProperties();
                CollectionAssert.AreEqual(new[] { PropertyName }, properties.Select(property => property.Name).ToArray());
                Assert.AreEqual(typeof(int), properties[0].PropertyType);
            }
            finally
            {
                Directory.Delete(rootDirectory, recursive: true);
            }
        }

#pragma warning disable CS0618 // Type or member is obsolete
        [TestMethod]
        public void WorkflowBuilder_ObsoleteReadMetadata_DeserializesWorkflow()
        {
            // Metadata read with the obsolete method can be deserialized into a workflow.
            using var stream = LoadEmbeddedResource(MappingRulesWorkflowName);
            using var reader = XmlReader.Create(stream);
            var metadata = WorkflowBuilder.ReadMetadata(reader);
            Assert.IsNotNull(metadata.WorkflowMarkup);
            Assert.AreNotEqual(0, new WorkflowBuilder(metadata).Workflow.Count);
        }

        [TestMethod]
        public void WorkflowBuilder_MetadataFromRead_ThrowsArgumentException()
        {
            // Metadata from Read cannot be deserialized into a workflow.
            var metadata = ReadMetadata(MappingRulesWorkflowName);
            Assert.IsNull(metadata.WorkflowMarkup);
            Assert.AreEqual(0, metadata.GetExtensionTypes().Length);
            Assert.ThrowsException<ArgumentException>(() => new WorkflowBuilder(metadata));
        }
#pragma warning restore CS0618 // Type or member is obsolete
    }
}
