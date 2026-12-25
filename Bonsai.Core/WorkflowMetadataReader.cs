using System;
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
        internal const string ExpressionsNamespace = "Bonsai.Expressions";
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
        internal const string TypeArgumentsAttributeName = "TypeArguments";
        internal static readonly XName XsiTypeAttributeName = XName.Get("type", XmlSchema.InstanceNamespace);
        const char AssemblySeparator = ':';
        const string ResourceSeparator = ".";

        public static WorkflowMetadata ReadMetadata(XmlReader reader, Func<AssemblyName, Assembly> assemblyResolver)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));
            if (assemblyResolver == null)
                throw new ArgumentNullException(nameof(assemblyResolver));

            var document = LoadDocument(reader);
            var metadata = new WorkflowMetadata();
            Initialize(metadata, document, assemblyResolver);
            return metadata;
        }

        internal static XElement LoadDocument(XmlReader reader)
        {
            reader.MoveToContent();
            XElement document;
            using (var documentReader = reader.ReadSubtree())
            {
                document = XElement.Load(documentReader, LoadOptions.SetBaseUri);
            }

            if (document.Name.LocalName != WorkflowBuilderElementName)
            {
                throw new XmlException(
                    $"The element '{document.Name.LocalName}' is not a valid workflow. " +
                    $"The root element must be '{WorkflowBuilderElementName}'.");
            }

            return document;
        }

        internal static void Initialize(WorkflowMetadata metadata, XElement document, Func<AssemblyName, Assembly> assemblyResolver)
        {
            var workflow = GetWorkflowElement(document);
            metadata.Description ??= document.Elements()
                .FirstOrDefault(element => element.Name.LocalName == DescriptionElementName)?.Value;
            metadata.ArgumentRange = Range.Create(0, workflow != null ? GetInputCount(workflow) : 0);
            metadata.WorkflowElement = workflow;
            metadata.AssemblyResolver = assemblyResolver;
        }

        internal static XElement GetWorkflowElement(XElement document)
        {
            return document.Elements().FirstOrDefault(element => element.Name.LocalName == WorkflowElementName);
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

            try { return File.OpenRead(path); }
            catch (FileNotFoundException ex)
            {
                throw new InvalidOperationException("The specified workflow could not be found.", ex);
            }
        }
    }
}
