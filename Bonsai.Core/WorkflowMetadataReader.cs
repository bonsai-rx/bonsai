using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Bonsai.Expressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Bonsai
{
    static class WorkflowMetadataReader
    {
        internal const string WorkflowBuilderElementName = nameof(WorkflowBuilder);
        internal const string DescriptionElementName = nameof(WorkflowBuilder.Description);
        internal const string WorkflowElementName = nameof(WorkflowBuilder.Workflow);
        internal const string NodesElementName = nameof(ExpressionBuilderGraphDescriptor.Nodes);
        internal const string ExpressionElementName = "Expression";
        internal const string EdgeElementName = "Edge";
        internal const string PropertyElementName = "Property";
        internal const string DisableTypeName = "Disable";
        internal const string CombinatorTypeName = "Combinator";
        internal const string ExternalizedMappingTypeName = "ExternalizedMapping";
        internal const string WorkflowInputTypeName = "WorkflowInput";
        internal const string IncludeWorkflowTypeName = "IncludeWorkflow";
        internal const string TypeArgumentsAttributeName = "TypeArguments";
        internal static readonly XName XsiTypeAttributeName = XName.Get("type", XmlSchema.InstanceNamespace);
        const string TypeMappingTypeName = nameof(TypeMapping);
        const string PathAttributeName = nameof(IncludeWorkflowBuilder.Path);
        const char AssemblySeparator = ':';
        const string ResourceSeparator = ".";
        static readonly char[] TypeArgumentSeparators = { '(', ')', ',' };
        internal static readonly Dictionary<string, string> FrameworkAssemblyNames = new Dictionary<string, string>
        {
            { "mscorlib", typeof(int).Assembly.FullName },
            { "System", typeof(Uri).Assembly.FullName },
            { "System.Core", typeof(Enumerable).Assembly.FullName },
            { "System.Drawing", "System.Drawing, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a" }
        };

        internal static Assembly ResolveAssembly(AssemblyName assemblyName)
        {
            if (FrameworkAssemblyNames.TryGetValue(assemblyName.Name, out string assemblyString))
            {
                return Assembly.Load(assemblyString);
            }
            else return Assembly.Load(assemblyName);
        }

        public static WorkflowMetadata ReadMetadata(XmlReader reader, Func<AssemblyName, Assembly> assemblyResolver)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));
            if (assemblyResolver == null)
                throw new ArgumentNullException(nameof(assemblyResolver));

            var document = LoadDocument(reader);
            return new WorkflowMetadata(document, assemblyResolver);
        }

        internal static XElement LoadDocument(XmlReader reader)
        {
            reader.MoveToContent();
            XElement document;
            using (var documentReader = reader.ReadSubtree())
            {
                document = XElement.Load(documentReader, LoadOptions.PreserveWhitespace | LoadOptions.SetBaseUri);
            }

            if (document.Name.LocalName != WorkflowBuilderElementName)
            {
                throw new XmlException(
                    $"The element '{document.Name.LocalName}' is not a valid workflow. " +
                    $"The root element must be '{WorkflowBuilderElementName}'.");
            }

            return document;
        }

        internal static Range<int> GetArgumentRange(XElement workflow)
        {
            return Range.Create(0, workflow != null ? GetInputCount(workflow) : 0);
        }

        internal static string GetDescription(XElement document)
        {
            return document.Elements()
                .FirstOrDefault(element => element.Name.LocalName == DescriptionElementName)?.Value;
        }

        internal static XElement GetWorkflowElement(XElement document)
        {
            return document.Elements().FirstOrDefault(element => element.Name.LocalName == WorkflowElementName);
        }

        internal static string GetBaseDirectory(XElement document)
        {
            return Uri.TryCreate(document.BaseUri, UriKind.Absolute, out Uri baseUri) && baseUri.IsFile
                ? Path.GetDirectoryName(baseUri.LocalPath)
                : null;
        }

        static int GetInputCount(XElement workflow)
        {
            var descriptorNamespace = workflow.Name.Namespace;
            var nodes = workflow.Element(descriptorNamespace + NodesElementName);
            if (nodes == null)
                return 0;

            return nodes
                .Elements(descriptorNamespace + ExpressionElementName)
                .Count(node => IsXmlType(node, descriptorNamespace.NamespaceName, WorkflowInputTypeName));
        }

        internal static bool IsXmlType(XElement element, string xmlNamespace, string typeName)
        {
            var value = (string)element.Attribute(XsiTypeAttributeName);
            if (value == null)
                return false;

            var separator = value.IndexOf(':');
            var prefix = separator < 0 ? string.Empty : value.Substring(0, separator);
            var name = separator < 0 ? value : value.Substring(separator + 1);
            if (name != typeName)
                return false;

            var elementNamespace = string.IsNullOrEmpty(prefix)
                ? element.GetDefaultNamespace()
                : element.GetNamespaceOfPrefix(prefix);
            return elementNamespace != null && elementNamespace.NamespaceName == xmlNamespace;
        }

        internal static string GetWorkflowPath(string path)
        {
            if (Path.GetExtension(path) == string.Empty)
                return Path.ChangeExtension(path, Constants.BonsaiExtension);
            return path;
        }

        internal static bool IsEmbeddedResourcePath(string path)
        {
            var separatorIndex = path.IndexOf(AssemblySeparator);
            return separatorIndex >= 0 && !Path.IsPathRooted(path);
        }

        internal static Stream OpenWorkflowStream(string path, Func<AssemblyName, Assembly> assemblyResolver)
        {
            return OpenWorkflowStream(path, assemblyResolver, baseDirectory: null);
        }

        internal static Stream OpenWorkflowStream(string path, Func<AssemblyName, Assembly> assemblyResolver, string baseDirectory)
        {
            if (IsEmbeddedResourcePath(path))
            {
                var nameElements = path.Split(new[] { AssemblySeparator }, 2);
                if (string.IsNullOrEmpty(nameElements[0]))
                {
                    throw new InvalidOperationException(
                        "The embedded resource path \"" + path +
                        "\" must be qualified with a valid assembly name.");
                }

                var assemblyName = new AssemblyName(nameElements[0]);
                var assembly = assemblyResolver(assemblyName) ?? throw new FileNotFoundException(
                    $"Could not find assembly '{assemblyName.FullName}'.",
                    assemblyName.FullName);
                var resourceName = string.Join(ResourceSeparator, nameElements);
                var workflowStream = assembly.GetManifestResourceStream(resourceName);
                if (workflowStream == null)
                {
                    throw new InvalidOperationException(
                        "The specified embedded resource \"" + nameElements[1] +
                        "\" was not found in assembly \"" + nameElements[0] + "\"");
                }

                return workflowStream;
            }

            if (baseDirectory != null)
                path = Path.Combine(baseDirectory, path);

            try { return File.OpenRead(path); }
            catch (FileNotFoundException ex)
            {
                throw new InvalidOperationException("The specified workflow could not be found.", ex);
            }
        }

        internal static AssemblyName[] GetReferencedAssemblies(XElement workflow)
        {
            if (workflow == null)
                return Array.Empty<AssemblyName>();

            var collector = new AssemblyReferenceCollector();
            collector.AddWorkflow(workflow);
            return collector.References.ToArray();
        }

        sealed class AssemblyReferenceCollector
        {
            readonly HashSet<string> assemblyNames = new(StringComparer.OrdinalIgnoreCase);

            public List<AssemblyName> References { get; } = new();

            public void AddWorkflow(XElement workflow)
            {
                AddElement(workflow, workflow.Name.Namespace);
            }

            void AddElement(XElement element, XNamespace descriptorNamespace)
            {
                var typeName = (string)element.Attribute(XsiTypeAttributeName);
                if (typeName != null && (element.Name.Namespace == descriptorNamespace || typeName == TypeMappingTypeName))
                {
                    AddTypeReference(element, typeName, descriptorNamespace);
                    var typeArguments = (string)element.Attribute(TypeArgumentsAttributeName);
                    if (!string.IsNullOrEmpty(typeArguments))
                    {
                        foreach (var token in typeArguments.Split(TypeArgumentSeparators, StringSplitOptions.RemoveEmptyEntries))
                            AddTypeReference(element, token, descriptorNamespace);
                    }

                    if (IsXmlType(element, descriptorNamespace.NamespaceName, IncludeWorkflowTypeName))
                    {
                        AddIncludedWorkflow((string)element.Attribute(PathAttributeName));
                        return;
                    }
                }

                foreach (var child in element.Elements())
                    AddElement(child, descriptorNamespace);
            }

            void AddTypeReference(XElement element, string typeName, XNamespace descriptorNamespace)
            {
                WorkflowTypeMap.SplitPrefix(typeName, out string prefix);
                var xmlNamespace = WorkflowTypeMap.GetNamespace(element, prefix);
                if (xmlNamespace == descriptorNamespace.NamespaceName)
                    AddAssemblyName(WorkflowTypeMap.CoreAssemblyName);
                else
                {
                    WorkflowTypeMap.ParseClrNamespace(xmlNamespace, out _, out string assemblyName);
                    AddAssemblyName(assemblyName);
                }
            }

            void AddIncludedWorkflow(string path)
            {
                if (!string.IsNullOrEmpty(path) && IsEmbeddedResourcePath(path))
                    AddAssemblyName(path.Substring(0, path.IndexOf(AssemblySeparator)));
            }

            void AddAssemblyName(string assemblyName)
            {
                if (string.IsNullOrEmpty(assemblyName))
                    return;

                var name = new AssemblyName(assemblyName);
                if (assemblyNames.Add(name.FullName))
                    References.Add(name);
            }
        }
    }
}
