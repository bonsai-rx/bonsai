using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Bonsai.Expressions;

namespace Bonsai
{
    class WorkflowMetadataContext(Func<AssemblyName, Assembly> assemblyResolver, string baseDirectory)
    {
        const string ExternalizedMappingTypeName = WorkflowMetadataReader.ExternalizedMappingTypeName;
        const string PathAttributeName = nameof(IncludeWorkflowBuilder.Path);
        static readonly XName PropertyElementName = XName.Get(WorkflowMetadataReader.PropertyElementName, Constants.XmlNamespace);
        static readonly XName WorkflowElementName = XName.Get(nameof(WorkflowExpressionBuilder.Workflow), Constants.XmlNamespace);
        static readonly XName OperandElementName = XName.Get(nameof(BinaryOperatorBuilder.Operand), Constants.XmlNamespace);
        static readonly XName NameElementName = XName.Get(nameof(ExternalizedProperty.Name), Constants.XmlNamespace);
        static readonly XName MemberNameElementName = XName.Get(nameof(ExternalizedProperty.MemberName), Constants.XmlNamespace);
        static readonly XName DescriptionElementName = XName.Get(nameof(ExternalizedProperty.Description), Constants.XmlNamespace);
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
        readonly Dictionary<ExpressionElement, WorkflowPropertyMetadataCollection> elementProperties = new();
        readonly Dictionary<string, List<WorkflowPropertyMetadata>> workflowProperties = new();

        public List<WorkflowPropertyMetadata> GetWorkflowProperties(XElement workflow)
        {
            if (workflow.Name.NamespaceName != Constants.XmlNamespace)
            {
                throw new NotSupportedException(
                    "Reading the properties of a workflow saved in the legacy workflow format is not supported.");
            }

            var properties = new List<WorkflowPropertyMetadata>();
            foreach (var node in new ExpressionElementGraph(workflow))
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

        static WorkflowPropertyMetadata GetExternalizedProperty(ExternalizedMappingData mapping, WorkflowPropertyMetadataCollection[] mappingTargets)
        {
            if (mappingTargets.Length == 0)
                return null;

            var targetProperties = new List<WorkflowPropertyMetadata>(mappingTargets.Length);
            foreach (var target in mappingTargets)
            {
                if (target.Contains(mapping.Name))
                {
                    var property = target[mapping.Name];
                    if (targetProperties.Count > 0 && property.PropertyType != targetProperties[0].PropertyType)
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

        WorkflowPropertyMetadataCollection GetElementProperties(ExpressionElement element)
        {
            if (elementProperties.TryGetValue(element, out WorkflowPropertyMetadataCollection properties))
                return properties;

            properties = new WorkflowPropertyMetadataCollection();
            var workflowElement = element.GetWorkflowElement();
            var type = workflowElement != null ? typeMap.ResolveXmlType(workflowElement) : null;
            if (type != null)
                AddElementProperties(properties, workflowElement, type);

            elementProperties.Add(element, properties);
            return properties;
        }

        void AddElementProperties(WorkflowPropertyMetadataCollection properties, XElement workflowElement, Type type)
        {
            if (ImplementsInterface(type, CustomTypeDescriptorTypeName))
            {
                if (IsSubclassOf(type, BinaryOperatorTypeName))
                {
                    properties.UnionWith(GetOperandProperties(workflowElement));
                }
                else
                {
                    properties.UnionWith(MetadataTypeDescriptor.GetReflectedProperties(type));
                    properties.HasCustomDescriptor = true;
                }
            }
            else
            {
                var providerDeclaringTypeName = GetTypeDescriptionProviderDeclaringTypeName(type);
                if (providerDeclaringTypeName == PropertySourceBaseTypeName && !type.IsAbstract)
                {
                    var memberName = (string)workflowElement.Element(MemberNameElementName);
                    properties.UnionWith(MetadataTypeDescriptor.GetPropertySourceProperties(type, memberName));
                }
                else
                {
                    properties.UnionWith(MetadataTypeDescriptor.GetReflectedProperties(type));
                    if (providerDeclaringTypeName == WorkflowExpressionBuilderTypeName || providerDeclaringTypeName == ReplayTypeName)
                    {
                        var workflow = workflowElement.Element(WorkflowElementName);
                        if (workflow != null)
                            properties.UnionWith(GetWorkflowProperties(workflow));
                    }
                    else if (providerDeclaringTypeName == IncludeWorkflowBuilderTypeName)
                    {
                        var path = (string)workflowElement.Attribute(PathAttributeName);
                        if (!string.IsNullOrEmpty(path))
                            properties.UnionWith(GetWorkflowProperties(path));
                    }
                    else if (providerDeclaringTypeName != null && providerDeclaringTypeName != MulticastSubjectTypeName)
                    {
                        properties.HasCustomDescriptor = true;
                    }
                }
            }
        }

        List<WorkflowPropertyMetadata> GetWorkflowProperties(string path)
        {
            path = WorkflowMetadataReader.GetWorkflowPath(path);
            if (workflowProperties.TryGetValue(path, out List<WorkflowPropertyMetadata> properties))
                return properties ?? throw new InvalidOperationException($"Included workflow '{path}' includes itself.");

            workflowProperties.Add(path, null);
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
                workflowProperties.Remove(path);
                throw;
            }

            workflowProperties[path] = properties;
            return properties;
        }

        IEnumerable<WorkflowPropertyMetadata> GetOperandProperties(XElement element)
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

        class WorkflowPropertyMetadataCollection : KeyedCollection<string, WorkflowPropertyMetadata>
        {
            public bool HasCustomDescriptor { get; set; }

            public void UnionWith(IEnumerable<WorkflowPropertyMetadata> properties)
            {
                foreach (var property in properties)
                {
                    if (!Contains(property.Name))
                        Add(property);
                }
            }

            protected override string GetKeyForItem(WorkflowPropertyMetadata item)
            {
                return item.Name;
            }
        }

        readonly struct ExternalizedMappingData(string name, string displayName, string description)
        {
            public readonly string Name = name;
            public readonly string DisplayName = displayName;
            public readonly string Description = description;
        }
    }
}
