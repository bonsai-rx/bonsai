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
    class WorkflowPropertyResolver(Func<AssemblyName, Assembly> assemblyResolver)
    {
        const string DisableTypeName = WorkflowMetadataReader.DisableTypeName;
        const string CombinatorTypeName = WorkflowMetadataReader.CombinatorTypeName;
        const string ExternalizedMappingTypeName = WorkflowMetadataReader.ExternalizedMappingTypeName;
        const string ValuePropertyName = nameof(PropertySource<object, object>.Value);
        const string PathAttributeName = nameof(IncludeWorkflowBuilder.Path);
        const string OperandDescription = "The value of the operand used to process the observable sequence.";
        static readonly XNamespace DescriptorNamespace = Constants.XmlNamespace;
        static readonly XName NodesElementName = DescriptorNamespace + WorkflowMetadataReader.NodesElementName;
        static readonly XName ExpressionElementName = DescriptorNamespace + WorkflowMetadataReader.ExpressionElementName;
        static readonly XName EdgesElementName = DescriptorNamespace + nameof(ExpressionBuilderGraphDescriptor.Edges);
        static readonly XName EdgeElementName = DescriptorNamespace + WorkflowMetadataReader.EdgeElementName;
        static readonly XName PropertyElementName = DescriptorNamespace + WorkflowMetadataReader.PropertyElementName;
        static readonly XName WorkflowElementName = DescriptorNamespace + nameof(WorkflowExpressionBuilder.Workflow);
        static readonly XName BuilderElementName = DescriptorNamespace + nameof(DisableBuilder.Builder);
        static readonly XName CombinatorElementName = DescriptorNamespace + nameof(CombinatorBuilder.Combinator);
        static readonly XName OperandElementName = DescriptorNamespace + nameof(BinaryOperatorBuilder.Operand);
        static readonly XName NameElementName = DescriptorNamespace + nameof(ExternalizedProperty.Name);
        static readonly XName MemberNameElementName = DescriptorNamespace + nameof(ExternalizedProperty.MemberName);
        static readonly XName DescriptionElementName = DescriptorNamespace + nameof(ExternalizedProperty.Description);
        static readonly XName CategoryElementName = DescriptorNamespace + nameof(ExternalizedProperty.Category);
        static readonly string UITypeEditorTypeName = GetFullTypeName(DesignTypes.UITypeEditor);
        static readonly string CustomTypeDescriptorTypeName = typeof(ICustomTypeDescriptor).FullName;
        static readonly string TypeDescriptionProviderAttributeName = typeof(TypeDescriptionProviderAttribute).FullName;
        static readonly string BrowsableAttributeName = typeof(BrowsableAttribute).FullName;
        static readonly string DescriptionAttributeName = typeof(DescriptionAttribute).FullName;
        static readonly string CategoryAttributeName = typeof(CategoryAttribute).FullName;
        static readonly string EditorAttributeName = typeof(EditorAttribute).FullName;
        static readonly string TypeConverterAttributeName = typeof(TypeConverterAttribute).FullName;
        static readonly string ExternalizableAttributeName = typeof(ExternalizableAttribute).FullName;
        static readonly string ExternalizedPropertyTypeName = typeof(ExternalizedProperty).FullName;
        static readonly string BinaryOperatorTypeName = typeof(BinaryOperatorBuilder).FullName;
        static readonly string PropertySourceTypeName = typeof(PropertySource<,>).FullName;
        static readonly string PropertySourceBaseTypeName = typeof(PropertySource).FullName;
        static readonly string WorkflowExpressionBuilderTypeName = typeof(WorkflowExpressionBuilder).FullName;
        static readonly string ReplayTypeName = typeof(Reactive.Replay).FullName;
        static readonly string IncludeWorkflowBuilderTypeName = typeof(IncludeWorkflowBuilder).FullName;
        static readonly string MulticastSubjectTypeName = typeof(MulticastSubject).FullName;
        readonly WorkflowTypeMap typeMap = new(assemblyResolver);
        readonly Dictionary<XElement, List<WorkflowPropertyMetadata>> workflowProperties = new();
        readonly Dictionary<XElement, TargetProperties> componentProperties = new();
        readonly Dictionary<string, XElement> includedWorkflows = new();
        readonly HashSet<string> includeStack = new();

        public static WorkflowPropertyMetadata[] GetProperties(XElement workflow, Func<AssemblyName, Assembly> assemblyResolver)
        {
            if (workflow == null)
                return Array.Empty<WorkflowPropertyMetadata>();

            var resolver = new WorkflowPropertyResolver(assemblyResolver);
            return resolver.GetWorkflowProperties(workflow).ToArray();
        }

        List<WorkflowPropertyMetadata> GetWorkflowProperties(XElement workflow)
        {
            if (workflow.Name.Namespace != DescriptorNamespace)
            {
                throw new NotSupportedException(
                    "Reading the properties of a workflow saved in the legacy descriptor format is not supported.");
            }

            if (workflowProperties.TryGetValue(workflow, out List<WorkflowPropertyMetadata> properties))
                return properties;

            properties = new List<WorkflowPropertyMetadata>();
            foreach (var node in GetBuildOrder(workflow))
            {
                var mappings = GetMappings(node.Value);
                if (mappings.Count == 0)
                    continue;

                var targetProperties = node.Successors
                    .Select(edge => GetComponentProperties(GetWorkflowElement(edge.Target.Value)))
                    .ToArray();
                foreach (var mapping in mappings)
                {
                    if (string.IsNullOrEmpty(mapping.Name))
                        continue;

                    var property = GetExternalizedProperty(mapping, targetProperties);
                    if (property != null)
                        properties.Add(property);
                }
            }

            workflowProperties.Add(workflow, properties);
            return properties;
        }

        static IEnumerable<Node<XElement, ExpressionBuilderArgument>> GetBuildOrder(XElement workflow)
        {
            var graph = new DirectedGraph<XElement, ExpressionBuilderArgument>();
            var nodes = workflow.Element(NodesElementName)?
                .Elements(ExpressionElementName)
                .Select(graph.Add)
                .ToArray() ?? Array.Empty<Node<XElement, ExpressionBuilderArgument>>();
            var edges = workflow.Element(EdgesElementName)?
                .Elements(EdgeElementName) ?? Enumerable.Empty<XElement>();
            foreach (var edge in edges)
            {
                var from = XmlConvert.ToInt32((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.From)));
                var to = XmlConvert.ToInt32((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.To)));
                var label = new ExpressionBuilderArgument((string)edge.Attribute(nameof(ExpressionBuilderArgumentDescriptor.Label)));
                graph.AddEdge(nodes[from], nodes[to], label);
            }

            var buildOrder = graph.TopologicalSort().ToArray();
            if (buildOrder.Length != graph.Count)
                throw new InvalidOperationException("Cannot read the properties of a workflow with cyclical dependencies.");
            return buildOrder;
        }

        List<Mapping> GetMappings(XElement node)
        {
            var mappings = new List<Mapping>();
            if (IsDescriptorType(node, ExternalizedMappingTypeName))
            {
                foreach (var property in node.Elements(PropertyElementName))
                {
                    mappings.Add(new Mapping(
                        (string)property.Attribute(nameof(ExternalizedMapping.Name)),
                        (string)property.Attribute(nameof(ExternalizedMapping.DisplayName)),
                        (string)property.Attribute(nameof(ExternalizedMapping.Description)),
                        (string)property.Attribute(nameof(ExternalizedMapping.Category))));
                }
            }
            else if (!IsDescriptorType(node, DisableTypeName) && IsExternalizedProperty(node))
            {
                var displayName = (string)node.Element(NameElementName);
                if (!string.IsNullOrEmpty(displayName))
                {
                    mappings.Add(new Mapping(
                        (string)node.Element(MemberNameElementName),
                        displayName,
                        (string)node.Element(DescriptionElementName),
                        (string)node.Element(CategoryElementName)));
                }
            }

            return mappings;
        }

        bool IsExternalizedProperty(XElement node)
        {
            var memberName = (string)node.Element(MemberNameElementName);
            if (memberName == null)
                return false;

            var type = typeMap.GetElementType(node);
            return type != null && IsSubclassOf(type, ExternalizedPropertyTypeName);
        }

        static XElement GetWorkflowElement(XElement node)
        {
            var element = node;
            if (IsDescriptorType(element, DisableTypeName))
                element = element.Element(BuilderElementName);
            if (element != null && IsDescriptorType(element, CombinatorTypeName))
                element = element.Element(CombinatorElementName);
            return element;
        }

        static bool IsDescriptorType(XElement element, string typeName)
        {
            return WorkflowMetadataReader.IsXmlType(element, Constants.XmlNamespace, typeName);
        }

        static WorkflowPropertyMetadata GetExternalizedProperty(Mapping mapping, TargetProperties[] targetProperties)
        {
            if (targetProperties.Length == 0)
                return null;

            var properties = new List<WorkflowPropertyMetadata>(targetProperties.Length);
            foreach (var target in targetProperties)
            {
                if (target.Properties.TryGetValue(mapping.Name, out WorkflowPropertyMetadata property))
                {
                    if (properties.Count > 0 && !AreEqual(property.PropertyType, properties[0].PropertyType))
                        return null;
                    properties.Add(property);
                }
                else if (!target.HasCustomDescriptor)
                    return null;
            }

            var name = string.IsNullOrEmpty(mapping.DisplayName) ? mapping.Name : mapping.DisplayName;
            var description = string.IsNullOrEmpty(mapping.Description) ? null : mapping.Description;
            var category = string.IsNullOrEmpty(mapping.Category) ? null : mapping.Category;
            if (properties.Count == 0)
            {
                return new WorkflowPropertyMetadata(
                    name,
                    propertyType: null,
                    description ?? string.Empty,
                    category ?? CategoryAttribute.Default.Category,
                    editorTypeName: null,
                    converterTypeName: null);
            }

            description ??= GetCommonValue(properties, property => property.Description, string.Empty);
            category ??= GetCommonValue(properties, property => property.Category, CategoryAttribute.Default.Category);
            return new WorkflowPropertyMetadata(
                name,
                properties[0].PropertyType,
                description,
                category,
                properties[0].EditorTypeName,
                properties[0].ConverterTypeName);
        }

        static string GetCommonValue(
            List<WorkflowPropertyMetadata> properties,
            Func<WorkflowPropertyMetadata, string> selector,
            string defaultValue)
        {
            var value = selector(properties[0]);
            if (string.IsNullOrEmpty(value))
                return defaultValue;

            for (int i = 1; i < properties.Count; i++)
            {
                if (!value.Equals(selector(properties[i])))
                    return defaultValue;
            }

            return value;
        }

        TargetProperties GetComponentProperties(XElement element)
        {
            if (element == null)
                return new TargetProperties(new Dictionary<string, WorkflowPropertyMetadata>(), hasCustomDescriptor: false);

            if (componentProperties.TryGetValue(element, out TargetProperties targetProperties))
                return targetProperties;

            Dictionary<string, WorkflowPropertyMetadata> properties;
            var hasCustomDescriptor = false;
            var type = typeMap.GetElementType(element);
            if (type == null)
                properties = new Dictionary<string, WorkflowPropertyMetadata>();
            else if (ImplementsInterface(type, CustomTypeDescriptorTypeName))
            {
                if (IsSubclassOf(type, BinaryOperatorTypeName))
                    properties = GetOperandProperties(element);
                else
                {
                    properties = GetReflectedProperties(type);
                    hasCustomDescriptor = true;
                }
            }
            else
            {
                var providerDeclaringTypeName = GetTypeDescriptionProviderDeclaringTypeName(type);
                if (providerDeclaringTypeName == PropertySourceBaseTypeName && !type.IsAbstract)
                    properties = GetPropertySourceProperties(element, type);
                else
                {
                    properties = GetReflectedProperties(type);
                    if (providerDeclaringTypeName == WorkflowExpressionBuilderTypeName || providerDeclaringTypeName == ReplayTypeName)
                    {
                        var workflow = element.Element(WorkflowElementName);
                        if (workflow != null)
                            AddProperties(properties, GetWorkflowProperties(workflow));
                    }
                    else if (providerDeclaringTypeName == IncludeWorkflowBuilderTypeName)
                    {
                        var path = (string)element.Attribute(PathAttributeName);
                        if (!string.IsNullOrEmpty(path))
                            AddProperties(properties, GetIncludedProperties(path));
                    }
                    else if (providerDeclaringTypeName != null && providerDeclaringTypeName != MulticastSubjectTypeName)
                        hasCustomDescriptor = true;
                }
            }

            targetProperties = new TargetProperties(properties, hasCustomDescriptor);
            componentProperties.Add(element, targetProperties);
            return targetProperties;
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
            if (!includeStack.Add(path))
                throw new InvalidOperationException($"Included workflow '{path}' includes itself.");

            try
            {
                if (!includedWorkflows.TryGetValue(path, out XElement workflow))
                {
                    using (var stream = WorkflowMetadataReader.OpenWorkflowStream(path, assemblyResolver))
                    using (var reader = XmlReader.Create(stream, null, path))
                    {
                        var document = WorkflowMetadataReader.LoadDocument(reader);
                        workflow = WorkflowMetadataReader.GetWorkflowElement(document);
                    }

                    includedWorkflows.Add(path, workflow);
                }

                return workflow != null ? GetWorkflowProperties(workflow) : new List<WorkflowPropertyMetadata>();
            }
            finally
            {
                includeStack.Remove(path);
            }
        }

        Dictionary<string, WorkflowPropertyMetadata> GetOperandProperties(XElement element)
        {
            var properties = new Dictionary<string, WorkflowPropertyMetadata>();
            var operand = element.Element(OperandElementName);
            var operandType = operand != null ? typeMap.GetElementType(operand) : null;
            var valueProperty = operandType != null ? FindProperty(operandType, ValuePropertyName) : null;
            if (valueProperty != null)
            {
                var typeAttributes = new List<CustomAttributeData>();
                AddTypeAttributes(typeAttributes, valueProperty.PropertyType);
                properties.Add(ValuePropertyName, new WorkflowPropertyMetadata(
                    ValuePropertyName,
                    valueProperty.PropertyType,
                    OperandDescription,
                    CategoryAttribute.Default.Category,
                    GetEditorTypeName(typeAttributes),
                    GetConverterTypeName(typeAttributes)));
            }

            return properties;
        }

        static Dictionary<string, WorkflowPropertyMetadata> GetPropertySourceProperties(XElement element, Type type)
        {
            var properties = new Dictionary<string, WorkflowPropertyMetadata>();
            var valueProperty = FindProperty(type, ValuePropertyName);
            var genericType = type;
            while (genericType != null && !(genericType.IsGenericType && genericType.GetGenericTypeDefinition().FullName == PropertySourceTypeName))
            {
                genericType = genericType.BaseType;
            }

            if (valueProperty == null || genericType == null)
                return properties;

            var attributes = GetPropertyAttributes(type, valueProperty);
            var memberName = (string)element.Element(MemberNameElementName);
            var elementType = genericType.GetGenericArguments()[0];
            var memberProperty = !string.IsNullOrEmpty(memberName) ? FindProperty(elementType, memberName) : null;
            if (memberProperty != null)
                attributes.AddRange(GetPropertyAttributes(elementType, memberProperty));

            if (IsExternalizable(attributes))
                properties.Add(ValuePropertyName, CreateProperty(ValuePropertyName, valueProperty.PropertyType, attributes));
            return properties;
        }

        static Dictionary<string, WorkflowPropertyMetadata> GetReflectedProperties(Type type)
        {
            var properties = new Dictionary<string, WorkflowPropertyMetadata>();
            var visited = new HashSet<string>();
            var current = type;
            while (current != null)
            {
                foreach (var property in current.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (property.GetIndexParameters().Length > 0 || property.GetGetMethod() == null)
                        continue;
                    if (!visited.Add(property.Name))
                        continue;

                    var attributes = GetPropertyAttributes(type, property);
                    if (IsExternalizable(attributes))
                        properties.Add(property.Name, CreateProperty(property.Name, property.PropertyType, attributes));
                }

                current = current.BaseType;
            }

            return properties;
        }

        static PropertyInfo FindProperty(Type type, string name)
        {
            var current = type;
            while (current != null)
            {
                var property = current.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (property != null && property.GetIndexParameters().Length == 0 && property.GetGetMethod() != null)
                    return property;
                current = current.BaseType;
            }

            return null;
        }

        static List<CustomAttributeData> GetPropertyAttributes(Type componentType, PropertyInfo property)
        {
            var attributes = new List<CustomAttributeData>();
            AddTypeAttributes(attributes, property.PropertyType);

            var declarations = new List<PropertyInfo>();
            var current = componentType;
            while (current != null)
            {
                var declaration = current.GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (declaration != null)
                    declarations.Add(declaration);
                current = current.BaseType;
            }

            for (int i = declarations.Count - 1; i >= 0; i--)
            {
                attributes.AddRange(declarations[i].GetCustomAttributesData());
            }

            return attributes;
        }

        static void AddTypeAttributes(List<CustomAttributeData> attributes, Type type)
        {
            var interfaces = type.GetInterfaces();
            for (int i = interfaces.Length - 1; i >= 0; i--)
            {
                attributes.AddRange(interfaces[i].GetCustomAttributesData());
            }

            var hierarchy = new List<Type>();
            var current = type;
            while (current != null && current.BaseType != null)
            {
                hierarchy.Add(current);
                current = current.BaseType;
            }

            for (int i = hierarchy.Count - 1; i >= 0; i--)
            {
                attributes.AddRange(hierarchy[i].GetCustomAttributesData());
            }
        }

        static WorkflowPropertyMetadata CreateProperty(string name, Type propertyType, List<CustomAttributeData> attributes)
        {
            var description = GetStringArgument(FindAttribute(attributes, DescriptionAttributeName)) ?? string.Empty;
            var category = GetCategory(FindAttribute(attributes, CategoryAttributeName));

            return new WorkflowPropertyMetadata(
                name,
                propertyType,
                description,
                category,
                GetEditorTypeName(attributes),
                GetConverterTypeName(attributes));
        }

        static bool IsExternalizable(List<CustomAttributeData> attributes)
        {
            return GetBooleanArgument(FindAttribute(attributes, BrowsableAttributeName), defaultValue: true) &&
                   GetBooleanArgument(FindAttribute(attributes, ExternalizableAttributeName), defaultValue: true);
        }

        static CustomAttributeData FindAttribute(List<CustomAttributeData> attributes, string attributeTypeName)
        {
            CustomAttributeData derivedAttribute = null;
            for (int i = attributes.Count - 1; i >= 0; i--)
            {
                var attributeType = attributes[i].AttributeType;
                if (attributeType.FullName == attributeTypeName)
                    return attributes[i];
                if (derivedAttribute == null && IsSubclassOf(attributeType.BaseType, attributeTypeName))
                    derivedAttribute = attributes[i];
            }

            return derivedAttribute;
        }

        static string GetEditorTypeName(List<CustomAttributeData> attributes)
        {
            for (int i = attributes.Count - 1; i >= 0; i--)
            {
                var attribute = attributes[i];
                if (attribute.AttributeType.FullName != EditorAttributeName || attribute.ConstructorArguments.Count < 2)
                    continue;

                var baseTypeName = GetTypeName(attribute.ConstructorArguments[1].Value);
                if (baseTypeName == null || GetFullTypeName(baseTypeName) != UITypeEditorTypeName)
                    continue;

                return GetTypeName(attribute.ConstructorArguments[0].Value);
            }

            return null;
        }

        static string GetConverterTypeName(List<CustomAttributeData> attributes)
        {
            for (int i = attributes.Count - 1; i >= 0; i--)
            {
                var attribute = attributes[i];
                if (attribute.AttributeType.FullName != TypeConverterAttributeName)
                    continue;

                var typeName = attribute.ConstructorArguments.Count > 0
                    ? GetTypeName(attribute.ConstructorArguments[0].Value)
                    : null;
                return string.IsNullOrEmpty(typeName) ? null : typeName;
            }

            return null;
        }

        static string GetTypeName(object value)
        {
            return value is Type type ? type.AssemblyQualifiedName : value as string;
        }

        static string GetFullTypeName(string typeName)
        {
            return typeName.Split(',')[0].Trim();
        }

        static string GetStringArgument(CustomAttributeData attribute)
        {
            if (attribute == null)
                return null;

            return attribute.ConstructorArguments.Count > 0
                ? attribute.ConstructorArguments[0].Value as string ?? string.Empty
                : string.Empty;
        }

        static string GetCategory(CustomAttributeData attribute)
        {
            if (attribute == null)
                return CategoryAttribute.Default.Category;

            return attribute.ConstructorArguments.Count > 0 && attribute.ConstructorArguments[0].Value is string category
                ? new CategoryAttribute(category).Category
                : new CategoryAttribute().Category;
        }

        static bool GetBooleanArgument(CustomAttributeData attribute, bool defaultValue)
        {
            if (attribute == null || attribute.ConstructorArguments.Count == 0)
                return defaultValue;
            return attribute.ConstructorArguments[0].Value is bool value ? value : defaultValue;
        }

        static string GetTypeDescriptionProviderDeclaringTypeName(Type type)
        {
            var current = type;
            while (current != null)
            {
                foreach (var attribute in current.GetCustomAttributesData())
                {
                    if (attribute.AttributeType.FullName == TypeDescriptionProviderAttributeName)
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

        static bool AreEqual(Type type, Type other)
        {
            return type == other || type?.AssemblyQualifiedName == other?.AssemblyQualifiedName;
        }

        readonly struct TargetProperties(Dictionary<string, WorkflowPropertyMetadata> properties, bool hasCustomDescriptor)
        {
            public readonly Dictionary<string, WorkflowPropertyMetadata> Properties = properties;
            public readonly bool HasCustomDescriptor = hasCustomDescriptor;
        }

        readonly struct Mapping(string name, string displayName, string description, string category)
        {
            public readonly string Name = name;
            public readonly string DisplayName = displayName;
            public readonly string Description = description;
            public readonly string Category = category;
        }
    }
}
