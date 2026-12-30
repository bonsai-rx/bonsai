using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Bonsai.Dag;
using Bonsai.Expressions;

namespace Bonsai
{
    class WorkflowMetadataContext(Func<AssemblyName, Assembly> assemblyResolver, string baseDirectory)
    {
        const string ExternalizedMappingTypeName = WorkflowMetadataReader.ExternalizedMappingTypeName;
        const string PathAttributeName = nameof(IncludeWorkflowBuilder.Path);
        static readonly XNamespace DescriptorNamespace = Constants.XmlNamespace;
        static readonly XName PropertyElementName = DescriptorNamespace + WorkflowMetadataReader.PropertyElementName;
        static readonly XName WorkflowElementName = DescriptorNamespace + nameof(WorkflowExpressionBuilder.Workflow);
        static readonly XName OperandElementName = DescriptorNamespace + nameof(BinaryOperatorBuilder.Operand);
        static readonly XName NameElementName = DescriptorNamespace + nameof(ExternalizedProperty.Name);
        static readonly XName MemberNameElementName = DescriptorNamespace + nameof(ExternalizedProperty.MemberName);
        static readonly XName DescriptionElementName = DescriptorNamespace + nameof(ExternalizedProperty.Description);
        static readonly string CustomTypeDescriptorTypeName = typeof(ICustomTypeDescriptor).FullName;
        static readonly string TypeDescriptionProviderAttributeName = typeof(TypeDescriptionProviderAttribute).FullName;
        static readonly string ExternalizedPropertyTypeName = typeof(ExternalizedProperty).FullName;
        static readonly string BinaryOperatorTypeName = typeof(BinaryOperatorBuilder).FullName;
        static readonly string PropertySourceBaseTypeName = typeof(PropertySource).FullName;
        static readonly string WorkflowExpressionBuilderTypeName = typeof(WorkflowExpressionBuilder).FullName;
        static readonly string ReplayTypeName = typeof(Reactive.Replay).FullName;
        static readonly string IncludeWorkflowBuilderTypeName = typeof(IncludeWorkflowBuilder).FullName;
        static readonly string MulticastSubjectTypeName = typeof(MulticastSubject).FullName;
        readonly WorkflowTypeMap typeMap = new(assemblyResolver);
        readonly Dictionary<ExpressionElement, ElementProperties> elementProperties = new();
        readonly Dictionary<string, List<WorkflowPropertyMetadata>> includedProperties = new();

        public List<WorkflowPropertyMetadata> GetWorkflowProperties(XElement workflow)
        {
            if (workflow.Name.Namespace != DescriptorNamespace)
            {
                throw new NotSupportedException(
                    "Reading the properties of a workflow saved in the legacy descriptor format is not supported.");
            }

            var properties = new List<WorkflowPropertyMetadata>();
            foreach (var node in GetBuildOrder(new ExpressionElementGraph(workflow)))
            {
                var mappings = GetExternalizedMappings(node.Value);
                if (mappings.Count == 0)
                    continue;

                var targets = node.Successors
                    .Select(edge => GetElementProperties(edge.Target.Value))
                    .ToArray();
                foreach (var mapping in mappings)
                {
                    if (string.IsNullOrEmpty(mapping.Name))
                        continue;

                    var property = GetExternalizedProperty(mapping, targets);
                    if (property != null)
                        properties.Add(property);
                }
            }

            return properties;
        }

        static IEnumerable<Node<ExpressionElement, ExpressionBuilderArgument>> GetBuildOrder(ExpressionElementGraph graph)
        {
            var buildOrder = graph.TopologicalSort().ToArray();
            if (buildOrder.Length != graph.Count)
                throw new InvalidOperationException("Cannot read the properties of a workflow with cyclical dependencies.");
            return buildOrder;
        }

        List<ExternalizedMappingData> GetExternalizedMappings(ExpressionElement element)
        {
            var mappings = new List<ExternalizedMappingData>();
            if (element.IsXmlType(ExternalizedMappingTypeName))
            {
                foreach (var property in element.Xml.Elements(PropertyElementName))
                {
                    mappings.Add(new ExternalizedMappingData(
                        (string)property.Attribute(nameof(ExternalizedMapping.Name)),
                        (string)property.Attribute(nameof(ExternalizedMapping.DisplayName)),
                        (string)property.Attribute(nameof(ExternalizedMapping.Description))));
                }
            }
            else if (!element.IsDisabled && IsExternalizedProperty(element))
            {
                var displayName = (string)element.Xml.Element(NameElementName);
                if (!string.IsNullOrEmpty(displayName))
                {
                    mappings.Add(new ExternalizedMappingData(
                        (string)element.Xml.Element(MemberNameElementName),
                        displayName,
                        (string)element.Xml.Element(DescriptionElementName)));
                }
            }

            return mappings;
        }

        bool IsExternalizedProperty(ExpressionElement element)
        {
            var memberName = (string)element.Xml.Element(MemberNameElementName);
            if (memberName == null)
                return false;

            var type = typeMap.ResolveXmlType(element.Xml);
            return type != null && IsSubclassOf(type, ExternalizedPropertyTypeName);
        }

        static WorkflowPropertyMetadata GetExternalizedProperty(ExternalizedMappingData mapping, ElementProperties[] targets)
        {
            if (targets.Length == 0)
                return null;

            var targetProperties = new List<WorkflowPropertyMetadata>(targets.Length);
            foreach (var target in targets)
            {
                if (target.Properties.TryGetValue(mapping.Name, out WorkflowPropertyMetadata property))
                {
                    if (targetProperties.Count > 0 && !AreEqual(property.PropertyType, targetProperties[0].PropertyType))
                        return null;
                    targetProperties.Add(property);
                }
                else if (!target.HasCustomDescriptor)
                    return null;
            }

            var name = string.IsNullOrEmpty(mapping.DisplayName) ? mapping.Name : mapping.DisplayName;
            var description = string.IsNullOrEmpty(mapping.Description) ? null : mapping.Description;
            return MetadataTypeDescriptor.CreateExternalizedProperty(name, description, targetProperties);
        }

        static bool AreEqual(Type type, Type other)
        {
            return type == other || type?.AssemblyQualifiedName == other?.AssemblyQualifiedName;
        }

        ElementProperties GetElementProperties(ExpressionElement element)
        {
            if (elementProperties.TryGetValue(element, out ElementProperties cached))
                return cached;

            var workflowElement = element.GetWorkflowElement();
            Dictionary<string, WorkflowPropertyMetadata> properties;
            var hasCustomDescriptor = false;
            var type = workflowElement != null ? typeMap.ResolveXmlType(workflowElement) : null;
            if (type == null)
                properties = new Dictionary<string, WorkflowPropertyMetadata>();
            else if (ImplementsInterface(type, CustomTypeDescriptorTypeName))
            {
                if (IsSubclassOf(type, BinaryOperatorTypeName))
                    properties = GetOperandProperties(workflowElement);
                else
                {
                    properties = MetadataTypeDescriptor.GetReflectedProperties(type);
                    hasCustomDescriptor = true;
                }
            }
            else
            {
                var providerDeclaringTypeName = GetTypeDescriptionProviderDeclaringTypeName(type);
                if (providerDeclaringTypeName == PropertySourceBaseTypeName && !type.IsAbstract)
                {
                    var memberName = (string)workflowElement.Element(MemberNameElementName);
                    properties = MetadataTypeDescriptor.GetPropertySourceProperties(type, memberName);
                }
                else
                {
                    properties = MetadataTypeDescriptor.GetReflectedProperties(type);
                    if (providerDeclaringTypeName == WorkflowExpressionBuilderTypeName || providerDeclaringTypeName == ReplayTypeName)
                    {
                        var workflow = workflowElement.Element(WorkflowElementName);
                        if (workflow != null)
                            AddProperties(properties, GetWorkflowProperties(workflow));
                    }
                    else if (providerDeclaringTypeName == IncludeWorkflowBuilderTypeName)
                    {
                        var path = (string)workflowElement.Attribute(PathAttributeName);
                        if (!string.IsNullOrEmpty(path))
                            AddProperties(properties, GetIncludedProperties(path));
                    }
                    else if (providerDeclaringTypeName != null && providerDeclaringTypeName != MulticastSubjectTypeName)
                        hasCustomDescriptor = true;
                }
            }

            var result = new ElementProperties(properties, hasCustomDescriptor);
            elementProperties.Add(element, result);
            return result;
        }

        static void AddProperties(Dictionary<string, WorkflowPropertyMetadata> properties, List<WorkflowPropertyMetadata> extendedProperties)
        {
            foreach (var property in extendedProperties)
            {
                if (!properties.ContainsKey(property.Name))
                    properties.Add(property.Name, property);
            }
        }

        List<WorkflowPropertyMetadata> GetIncludedProperties(string path)
        {
            path = WorkflowMetadataReader.GetWorkflowPath(path);
            if (includedProperties.TryGetValue(path, out List<WorkflowPropertyMetadata> properties))
                return properties ?? throw new InvalidOperationException($"Included workflow '{path}' includes itself.");

            includedProperties.Add(path, null);
            try
            {
                XElement workflow;
                using (var stream = WorkflowMetadataReader.OpenWorkflowStream(path, assemblyResolver, baseDirectory))
                using (var reader = XmlReader.Create(stream, null, path))
                {
                    var document = WorkflowMetadataReader.LoadDocument(reader);
                    workflow = WorkflowMetadataReader.GetWorkflowXml(document);
                }

                properties = workflow != null ? GetWorkflowProperties(workflow) : new List<WorkflowPropertyMetadata>();
            }
            catch
            {
                includedProperties.Remove(path);
                throw;
            }

            includedProperties[path] = properties;
            return properties;
        }

        Dictionary<string, WorkflowPropertyMetadata> GetOperandProperties(XElement element)
        {
            var operand = element.Element(OperandElementName);
            var operandType = operand != null ? typeMap.ResolveXmlType(operand) : null;
            return MetadataTypeDescriptor.GetOperandProperties(operandType);
        }

        static string GetTypeDescriptionProviderDeclaringTypeName(Type type)
        {
            var current = type;
            while (current != null)
            {
                foreach (var attribute in current.GetCustomAttributesData())
                {
                    if (MetadataTypeDescriptor.GetAttributeTypeName(attribute) == TypeDescriptionProviderAttributeName)
                    {
                        return current.IsGenericType
                            ? current.GetGenericTypeDefinition().FullName
                            : current.FullName;
                    }
                }

                current = current.BaseType;
            }

            return null;
        }

        static bool IsSubclassOf(Type type, string typeName)
        {
            var current = type;
            while (current != null)
            {
                var name = current.IsGenericType && !current.IsGenericTypeDefinition
                    ? current.GetGenericTypeDefinition().FullName
                    : current.FullName;
                if (name == typeName)
                    return true;
                current = current.BaseType;
            }

            return false;
        }

        static bool ImplementsInterface(Type type, string typeName)
        {
            return type.GetInterfaces().Any(interfaceType => interfaceType.FullName == typeName);
        }

        readonly struct ElementProperties(Dictionary<string, WorkflowPropertyMetadata> properties, bool hasCustomDescriptor)
        {
            public readonly Dictionary<string, WorkflowPropertyMetadata> Properties = properties;
            public readonly bool HasCustomDescriptor = hasCustomDescriptor;
        }

        readonly struct ExternalizedMappingData(string name, string displayName, string description)
        {
            public readonly string Name = name;
            public readonly string DisplayName = displayName;
            public readonly string Description = description;
        }
    }
}
