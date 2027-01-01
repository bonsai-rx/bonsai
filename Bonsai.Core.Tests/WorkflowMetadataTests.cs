using Bonsai.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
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

        static WorkflowMetadata ReadMetadata(XmlReader reader, Func<AssemblyName, Assembly> assemblyResolver)
        {
            return assemblyResolver != null
                ? WorkflowMetadata.Read(reader, assemblyResolver)
                : WorkflowMetadata.Read(reader);
        }

        static WorkflowMetadata ReadMetadata(string name, Func<AssemblyName, Assembly> assemblyResolver = null)
        {
            using var stream = EmbeddedResources.Open(name);
            using var reader = XmlReader.Create(stream);
            return ReadMetadata(reader, assemblyResolver);
        }

        static string FormatProperty(WorkflowPropertyMetadata property)
        {
            return $"{property.Name} : {property.PropertyType?.FullName} | {property.Description}";
        }

        static string FormatProperty(PropertyDescriptor property)
        {
            return $"{property.Name} : {property.PropertyType?.FullName} | {property.Description}";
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
            var workflowBuilder = EmbeddedResources.LoadWorkflow(name);
            if (!TryLoadIncludedWorkflows(workflowBuilder.Workflow, new HashSet<string>()))
                return null;

            var properties = new List<string>();
            foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(workflowBuilder.Workflow))
            {
                try { _ = property.PropertyType; }
                catch (IndexOutOfRangeException) { continue; }

                properties.Add(FormatProperty(property));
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

        static WorkflowMetadata ReadMetadata(WorkflowBuilder workflow, Func<AssemblyName, Assembly> assemblyResolver = null)
        {
            var builder = new StringBuilder();
            using (var writer = XmlWriter.Create(builder))
            {
                workflow.Save(writer);
            }

            using var stringReader = new StringReader(builder.ToString());
            using var reader = XmlReader.Create(stringReader);
            return ReadMetadata(reader, assemblyResolver);
        }

        static void AssertMatchesTypeDescriptor(WorkflowBuilder workflow)
        {
            var expected = TypeDescriptor.GetProperties(workflow.Workflow)
                .Cast<PropertyDescriptor>()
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
        public void GetProperties_PropertyTypeAttributes_AreIgnored()
        {
            // The description, visibility and attributes of a property come from its member
            // declarations, never from attributes declared on the type of the property.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new TypeAttributesCombinator() },
                nameof(TypeAttributesCombinator.AnnotatedTypeProperty),
                nameof(TypeAttributesCombinator.NonBrowsableTypeProperty));
            var properties = ReadMetadata(workflow).GetProperties();
            CollectionAssert.AreEqual(
                new[] { nameof(TypeAttributesCombinator.AnnotatedTypeProperty), nameof(TypeAttributesCombinator.NonBrowsableTypeProperty) },
                properties.Select(property => property.Name).ToArray());
            Assert.AreEqual(string.Empty, properties[0].Description);
            Assert.AreEqual(0, properties[0].GetAttributes().Length);
        }

        [TestMethod]
        public void GetProperties_PropertySource_MatchesTypeDescriptor()
        {
            // The value of a property source has the attributes of the member selected by the source.
            AssertMatchesTypeDescriptor(CreateMappingWorkflow(
                new PropertySource<MemberAttributesCombinator, string> { MemberName = nameof(MemberAttributesCombinator.TypeEditorProperty) },
                nameof(PropertySource<MemberAttributesCombinator, string>.Value)));
        }

        [TestMethod]
        public void GetProperties_EmbeddedWorkflows_MatchesTypeDescriptor()
        {
            // The externalized properties of every embedded workflow match the type descriptor of the
            // loaded workflow, in the same order.
            var comparedWorkflows = new List<string>();
            foreach (var name in EmbeddedResources.GetWorkflowNames())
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

        static MetadataLoadContext CreateMetadataLoadContext()
        {
            var testDirectory = Path.GetDirectoryName(typeof(WorkflowMetadataTests).Assembly.Location);
            var assemblyPaths = Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll")
                .Concat(Directory.GetFiles(testDirectory, "*.dll"));
            var coreAssemblyName = typeof(object).Assembly.GetName().Name;
            return new MetadataLoadContext(new PathAssemblyResolver(assemblyPaths), coreAssemblyName);
        }

        [TestMethod]
        public void GetProperties_MetadataLoadContext_MatchesRuntimeTypes()
        {
            // Properties read through a metadata load context match those read at run time, and every
            // property type comes from the load context.
            using var context = CreateMetadataLoadContext();
            var expected = ReadMetadata(MappingRulesWorkflowName).GetProperties();
            var actual = ReadMetadata(MappingRulesWorkflowName, context.LoadFromAssemblyName).GetProperties();
            CollectionAssert.AreEqual(
                expected.Select(FormatProperty).ToArray(),
                actual.Select(FormatProperty).ToArray());
            Assert.IsTrue(actual.All(property => property.PropertyType.Assembly is not null &&
                context.GetAssemblies().Contains(property.PropertyType.Assembly)));
        }

        static string FormatAttribute(CustomAttributeData attribute)
        {
            static string FormatValue(CustomAttributeTypedArgument argument) =>
                argument.Value is Type type ? type.FullName : Convert.ToString(argument.Value, CultureInfo.InvariantCulture);

            var arguments = attribute.ConstructorArguments.Select(FormatValue)
                .Concat(attribute.NamedArguments.Select(argument => $"{argument.MemberName} = {FormatValue(argument.TypedValue)}"));
            return $"{attribute.Constructor.DeclaringType.FullName}({string.Join(", ", arguments)})";
        }

        static string[] GetAttributes(WorkflowMetadata metadata, string propertyName)
        {
            return metadata.GetProperties()
                .Single(property => property.Name == propertyName)
                .GetAttributes()
                .Select(FormatAttribute)
                .ToArray();
        }

        static void AddMappingTarget(WorkflowBuilder workflow, ExpressionBuilder target)
        {
            var mappingNode = workflow.Workflow.Single(node => node.Value is ExternalizedMappingBuilder);
            var targetNode = workflow.Workflow.Add(target);
            workflow.Workflow.AddEdge(mappingNode, targetNode, new ExpressionBuilderArgument());
        }

        [TestMethod]
        public void GetAttributes_MemberAttributes_ReturnsDeclaredAttributes()
        {
            // The attributes declared on the target member are returned.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new MemberAttributesCombinator() },
                nameof(MemberAttributesCombinator.RangeProperty));
            CollectionAssert.AreEqual(
                new[] { "Bonsai.RangeAttribute(0, 1)" },
                GetAttributes(ReadMetadata(workflow), nameof(MemberAttributesCombinator.RangeProperty)));
        }

        [TestMethod]
        public void GetAttributes_OverriddenProperty_InheritsBaseAttributes()
        {
            // An overriding property inherits the attributes declared by the overridden properties,
            // unless it declares an attribute of the same type that allows a single instance.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new AttributeOverrideCombinator() },
                nameof(AttributeOverrideCombinator.InheritedRangeProperty),
                nameof(AttributeOverrideCombinator.RedeclaredRangeProperty));
            var metadata = ReadMetadata(workflow);
            CollectionAssert.AreEqual(
                new[] { "System.ComponentModel.DescriptionAttribute(The property that inherits its range.)", "Bonsai.RangeAttribute(0, 1)" },
                GetAttributes(metadata, nameof(AttributeOverrideCombinator.InheritedRangeProperty)));
            CollectionAssert.AreEqual(
                new[] { "Bonsai.RangeAttribute(0, 10)" },
                GetAttributes(metadata, nameof(AttributeOverrideCombinator.RedeclaredRangeProperty)));
        }

        [TestMethod]
        public void GetAttributes_MultipleUseAttribute_IncludesBaseInstances()
        {
            // An attribute that allows multiple instances is inherited from the overridden properties
            // together with the instances declared by the overriding property, most derived first.
            var workflow = CreateMappingWorkflow(
                new CombinatorBuilder { Combinator = new AttributeOverrideCombinator() },
                nameof(AttributeOverrideCombinator.EditorProperty));
            CollectionAssert.AreEqual(
                new[]
                {
                    $"System.ComponentModel.EditorAttribute({AttributeOverrideCombinator.OverrideEditorTypeName}, {AttributeOverrideCombinator.OverrideEditorBaseTypeName})",
                    $"System.ComponentModel.EditorAttribute({AttributeBaseCombinator.EditorTypeName}, {DesignTypes.UITypeEditor})"
                },
                GetAttributes(ReadMetadata(workflow), nameof(AttributeOverrideCombinator.EditorProperty)));
        }

        [TestMethod]
        public void GetAttributes_NonInheritedAttribute_ExcludesBaseInstances()
        {
            // An attribute that is not inherited is returned for the property that declares it, and not
            // for an overriding property that does not declare it.
            const string PropertyName = nameof(AttributeBaseCombinator.NonInheritedProperty);
            var baseWorkflow = CreateMappingWorkflow(new CombinatorBuilder { Combinator = new AttributeBaseCombinator() }, PropertyName);
            var overrideWorkflow = CreateMappingWorkflow(new CombinatorBuilder { Combinator = new AttributeOverrideCombinator() }, PropertyName);
            CollectionAssert.AreEqual(new[] { "Bonsai.Core.Tests.NonInheritedAttribute()" }, GetAttributes(ReadMetadata(baseWorkflow), PropertyName));
            Assert.AreEqual(0, GetAttributes(ReadMetadata(overrideWorkflow), PropertyName).Length);
        }

        [TestMethod]
        public void GetAttributes_TargetsDisagree_ReturnsCommonAttributes()
        {
            // An attribute is returned only when every target declares it with the same arguments.
            const string PropertyName = nameof(AttributeBaseCombinator.RedeclaredRangeProperty);
            var equalWorkflow = CreateMappingWorkflow(new CombinatorBuilder { Combinator = new AttributeBaseCombinator() }, PropertyName);
            AddMappingTarget(equalWorkflow, new CombinatorBuilder { Combinator = new AttributeBaseCombinator() });
            var differentWorkflow = CreateMappingWorkflow(new CombinatorBuilder { Combinator = new AttributeBaseCombinator() }, PropertyName);
            AddMappingTarget(differentWorkflow, new CombinatorBuilder { Combinator = new AttributeOverrideCombinator() });
            CollectionAssert.AreEqual(new[] { "Bonsai.RangeAttribute(0, 1)" }, GetAttributes(ReadMetadata(equalWorkflow), PropertyName));
            Assert.AreEqual(0, GetAttributes(ReadMetadata(differentWorkflow), PropertyName).Length);
        }

        [TestMethod]
        public void GetAttributes_MetadataLoadContext_MatchesRuntimeAttributes()
        {
            // Attributes read through a metadata load context match those read at run time.
            var propertyNames = new[]
            {
                nameof(MemberAttributesCombinator.RangeProperty),
                nameof(MemberAttributesCombinator.TypeEditorProperty),
                nameof(MemberAttributesCombinator.TypeConverterProperty)
            };
            var workflow = CreateMappingWorkflow(new CombinatorBuilder { Combinator = new MemberAttributesCombinator() }, propertyNames);
            using var context = CreateMetadataLoadContext();
            var expected = propertyNames.SelectMany(name => GetAttributes(ReadMetadata(workflow), name)).ToArray();
            var actual = propertyNames.SelectMany(name => GetAttributes(ReadMetadata(workflow, context.LoadFromAssemblyName), name)).ToArray();
            Assert.AreEqual(propertyNames.Length, expected.Length);
            CollectionAssert.AreEqual(expected, actual);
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
            using var directory = new TempDirectory();
            const string PropertyName = nameof(WorkflowProperty<PolymorphicType>.Value);
            var includedPath = Path.Combine(directory.Path, "Included.bonsai");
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

        [TestMethod]
        public void GetReferencedAssemblies_EmbeddedInclude_IncludesContainingAssembly()
        {
            // The assembly that embeds an included workflow is referenced even when the workflow uses
            // no types from that assembly.
            var workflow = new WorkflowBuilder();
            workflow.Workflow.Add(new IncludeWorkflowBuilder { Path = "Bonsai.Core.Tests:WorkflowMetadata.ArgumentRange.DisabledInput" });
            var metadata = ReadMetadata(workflow);
            CollectionAssert.AreEquivalent(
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
            using var rootDirectory = new TempDirectory();
            var extensionsDirectory = Path.Combine(rootDirectory.Path, "Extensions");
            Directory.CreateDirectory(extensionsDirectory);
            const string PropertyName = nameof(Reactive.Take.Count);
            var rootPath = Path.Combine(rootDirectory.Path, "Root.bonsai");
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

        [TestMethod]
        public void GetProperties_SelfIncludingWorkflow_ThrowsInvalidOperationException()
        {
            // Properties cannot be read when an externalized property targets an include of its own
            // workflow.
            using var directory = new TempDirectory();
            var path = Path.Combine(directory.Path, "Self.bonsai");
            SaveWorkflow(path, CreateMappingWorkflow(
                new IncludeWorkflowBuilder { Path = "Self.bonsai" },
                nameof(Reactive.Take.Count)));
            var metadata = WorkflowMetadata.Read(path);
            Assert.ThrowsException<InvalidOperationException>(() => metadata.GetProperties());
        }

#pragma warning disable CS0618 // Type or member is obsolete
        [TestMethod]
        public void WorkflowBuilder_ObsoleteReadMetadata_DeserializesWorkflow()
        {
            // Metadata read with the obsolete method can be deserialized into a workflow.
            using var stream = EmbeddedResources.Open(MappingRulesWorkflowName);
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

        sealed class TempDirectory : IDisposable
        {
            public TempDirectory()
            {
                Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bonsai.Core.Tests.{Guid.NewGuid():N}");
                Directory.CreateDirectory(Path);
            }

            public string Path { get; }

            public void Dispose()
            {
                try { Directory.Delete(Path, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
