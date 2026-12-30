using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using Bonsai.Expressions;

namespace Bonsai
{
    static class MetadataTypeDescriptor
    {
        const string ValuePropertyName = nameof(PropertySource<object, object>.Value);
        const string OperandDescription = "The value of the operand used to process the observable sequence.";
        static readonly string BrowsableAttributeName = typeof(BrowsableAttribute).FullName;
        static readonly string ReadOnlyAttributeName = typeof(ReadOnlyAttribute).FullName;
        static readonly string DescriptionAttributeName = typeof(DescriptionAttribute).FullName;
        static readonly string ExternalizableAttributeName = typeof(ExternalizableAttribute).FullName;
        static readonly string PropertySourceTypeName = typeof(PropertySource<,>).FullName;

        internal static WorkflowPropertyMetadata CreateExternalizedProperty(
            string name,
            string description,
            List<WorkflowPropertyMetadata> targetProperties)
        {
            return new WorkflowPropertyMetadata(
                name,
                targetProperties.Count > 0 ? targetProperties[0].PropertyType : null,
                description ?? GetCommonDescription(targetProperties),
                targetProperties.Any(property => property.IsReadOnly),
                GetCommonAttributes(targetProperties));
        }

        static string GetCommonDescription(List<WorkflowPropertyMetadata> targetProperties)
        {
            if (targetProperties.Count == 0)
                return string.Empty;

            var description = targetProperties[0].Description;
            return targetProperties.All(property => property.Description == description) ? description : string.Empty;
        }

        static CustomAttributeData[] GetCommonAttributes(List<WorkflowPropertyMetadata> targetProperties)
        {
            if (targetProperties.Count == 0)
                return Array.Empty<CustomAttributeData>();
            if (targetProperties.Count == 1)
                return targetProperties[0].Attributes;

            return targetProperties[0].Attributes
                .Where(attribute => targetProperties.All(property => property.Attributes.Any(other => AreEqual(attribute, other))))
                .ToArray();
        }

        static bool AreEqual(CustomAttributeData attribute, CustomAttributeData other)
        {
            if (GetAttributeTypeName(attribute) != GetAttributeTypeName(other))
                return false;

            var arguments = attribute.ConstructorArguments;
            var otherArguments = other.ConstructorArguments;
            if (arguments.Count != otherArguments.Count)
                return false;
            for (int i = 0; i < arguments.Count; i++)
            {
                if (!AreEqual(arguments[i], otherArguments[i]))
                    return false;
            }

            var namedArguments = attribute.NamedArguments;
            var otherNamedArguments = other.NamedArguments;
            return namedArguments.Count == otherNamedArguments.Count &&
                   namedArguments.All(argument => otherNamedArguments.Any(otherArgument =>
                       argument.MemberName == otherArgument.MemberName &&
                       AreEqual(argument.TypedValue, otherArgument.TypedValue)));
        }

        static bool AreEqual(CustomAttributeTypedArgument argument, CustomAttributeTypedArgument other)
        {
            if (argument.ArgumentType.FullName != other.ArgumentType.FullName)
                return false;

            if (argument.Value is IList<CustomAttributeTypedArgument> elements)
            {
                return other.Value is IList<CustomAttributeTypedArgument> otherElements &&
                       elements.Count == otherElements.Count &&
                       elements.Zip(otherElements, AreEqual).All(equal => equal);
            }

            if (argument.Value is Type type)
                return other.Value is Type otherType && type.AssemblyQualifiedName == otherType.AssemblyQualifiedName;

            return Equals(argument.Value, other.Value);
        }

        internal static string GetAttributeTypeName(CustomAttributeData attribute)
        {
            return attribute.Constructor.DeclaringType.FullName;
        }

        internal static Dictionary<string, WorkflowPropertyMetadata> GetOperandProperties(Type operandType)
        {
            var properties = new Dictionary<string, WorkflowPropertyMetadata>();
            var valueProperty = operandType != null ? FindProperty(operandType, ValuePropertyName) : null;
            if (valueProperty != null)
            {
                properties.Add(ValuePropertyName, new WorkflowPropertyMetadata(
                    ValuePropertyName,
                    valueProperty.PropertyType,
                    OperandDescription,
                    isReadOnly: false,
                    Array.Empty<CustomAttributeData>()));
            }

            return properties;
        }

        internal static Dictionary<string, WorkflowPropertyMetadata> GetPropertySourceProperties(Type type, string memberName)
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

            var declaredAttributes = new List<IList<CustomAttributeData>>();
            AddPropertyAttributes(declaredAttributes, type, valueProperty);
            var elementType = genericType.GetGenericArguments()[0];
            var memberProperty = !string.IsNullOrEmpty(memberName) ? FindProperty(elementType, memberName) : null;
            if (memberProperty != null)
                AddPropertyAttributes(declaredAttributes, elementType, memberProperty);

            var attributes = GetDeclaredAttributes(declaredAttributes);
            if (IsExternalizable(attributes))
                properties.Add(ValuePropertyName, CreateProperty(ValuePropertyName, valueProperty, attributes));
            return properties;
        }

        internal static Dictionary<string, WorkflowPropertyMetadata> GetReflectedProperties(Type type)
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

                    var declaredAttributes = new List<IList<CustomAttributeData>>();
                    AddPropertyAttributes(declaredAttributes, type, property);
                    var attributes = GetDeclaredAttributes(declaredAttributes);
                    if (IsExternalizable(attributes))
                        properties.Add(property.Name, CreateProperty(property.Name, property, attributes));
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

        static void AddPropertyAttributes(
            List<IList<CustomAttributeData>> declaredAttributes,
            Type componentType,
            PropertyInfo property)
        {
            var start = declaredAttributes.Count;
            var current = componentType;
            while (current != null)
            {
                var declaration = current.GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (declaration != null)
                    declaredAttributes.Insert(start, declaration.GetCustomAttributesData());
                current = current.BaseType;
            }
        }

        static CustomAttributeData[] GetDeclaredAttributes(List<IList<CustomAttributeData>> declaredAttributes)
        {
            var typeNames = new HashSet<string>();
            var attributes = new List<CustomAttributeData>();
            for (int i = declaredAttributes.Count - 1; i >= 0; i--)
            {
                var declared = declaredAttributes[i].Where(attribute => !typeNames.Contains(GetAttributeTypeName(attribute))).ToArray();
                typeNames.UnionWith(declared.Select(GetAttributeTypeName));
                attributes.InsertRange(0, declared);
            }

            return attributes.ToArray();
        }

        static WorkflowPropertyMetadata CreateProperty(
            string name,
            PropertyInfo property,
            CustomAttributeData[] attributes)
        {
            return new WorkflowPropertyMetadata(
                name,
                property.PropertyType,
                GetArgument(attributes, DescriptionAttributeName, string.Empty),
                property.GetSetMethod() == null || GetArgument(attributes, ReadOnlyAttributeName, false),
                attributes);
        }

        static bool IsExternalizable(CustomAttributeData[] attributes)
        {
            return GetArgument(attributes, BrowsableAttributeName, true) &&
                   GetArgument(attributes, ExternalizableAttributeName, true);
        }

        static T GetArgument<T>(CustomAttributeData[] attributes, string attributeTypeName, T defaultValue)
        {
            foreach (var attribute in attributes)
            {
                if (GetAttributeTypeName(attribute) == attributeTypeName)
                {
                    var arguments = attribute.ConstructorArguments;
                    return arguments.Count > 0 ? (T)arguments[0].Value : defaultValue;
                }
            }

            return defaultValue;
        }
    }
}
