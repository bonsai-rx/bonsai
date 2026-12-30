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
        static readonly string AttributeUsageAttributeName = typeof(AttributeUsageAttribute).FullName;
        static readonly string BrowsableAttributeName = typeof(BrowsableAttribute).FullName;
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
                GetCommonAttributes(targetProperties));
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
                attributes);
        }

        static string GetCommonDescription(List<WorkflowPropertyMetadata> targetProperties)
        {
            if (targetProperties.Count == 0)
                return string.Empty;

            var description = targetProperties[0].Description;
            return targetProperties.Skip(1).All(property => property.Description == description) ? description : string.Empty;
        }

        static CustomAttributeData[] GetCommonAttributes(List<WorkflowPropertyMetadata> targetProperties)
        {
            if (targetProperties.Count == 0)
                return Array.Empty<CustomAttributeData>();

            return targetProperties[0].Attributes
                .Where(attribute => targetProperties.Skip(1).All(property => property.Attributes.Any(other => AreEqual(attribute, other))))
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

        internal static IEnumerable<WorkflowPropertyMetadata> GetOperandProperties(Type operandType)
        {
            var properties = new List<WorkflowPropertyMetadata>();
            var valueProperty = operandType != null ? FindProperty(operandType, ValuePropertyName) : null;
            if (valueProperty != null)
            {
                properties.Add(new WorkflowPropertyMetadata(
                    ValuePropertyName,
                    valueProperty.PropertyType,
                    OperandDescription,
                    Array.Empty<CustomAttributeData>()));
            }

            return properties;
        }

        internal static IEnumerable<WorkflowPropertyMetadata> GetPropertySourceProperties(Type type, string memberName)
        {
            var properties = new List<WorkflowPropertyMetadata>();
            var valueProperty = FindProperty(type, ValuePropertyName);
            var genericType = type;
            while (genericType != null && !(genericType.IsGenericType && genericType.GetGenericTypeDefinition().FullName == PropertySourceTypeName))
            {
                genericType = genericType.BaseType;
            }

            if (valueProperty == null || genericType == null)
                return properties;

            var declaredAttributes = new List<IList<CustomAttributeData>>();
            var elementType = genericType.GetGenericArguments()[0];
            var memberProperty = !string.IsNullOrEmpty(memberName) ? FindProperty(elementType, memberName) : null;
            if (memberProperty != null)
                AddDeclaredAttributes(declaredAttributes, elementType, memberProperty);
            AddDeclaredAttributes(declaredAttributes, type, valueProperty);

            var attributes = GetPropertyAttributes(declaredAttributes);
            if (IsExternalizable(attributes))
                properties.Add(CreateProperty(ValuePropertyName, valueProperty, attributes));
            return properties;
        }

        internal static IEnumerable<WorkflowPropertyMetadata> GetReflectedProperties(Type type)
        {
            var properties = new List<WorkflowPropertyMetadata>();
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
                    AddDeclaredAttributes(declaredAttributes, type, property);
                    var attributes = GetPropertyAttributes(declaredAttributes);
                    if (IsExternalizable(attributes))
                        properties.Add(CreateProperty(property.Name, property, attributes));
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

        static void AddDeclaredAttributes(
            List<IList<CustomAttributeData>> declaredAttributes,
            Type componentType,
            PropertyInfo property)
        {
            var current = componentType;
            while (current != null)
            {
                var declaration = current.GetProperty(property.Name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (declaration != null)
                    declaredAttributes.Add(declaration.GetCustomAttributesData());
                current = current.BaseType;
            }
        }

        static CustomAttributeData[] GetPropertyAttributes(List<IList<CustomAttributeData>> declaredAttributes)
        {
            var attributeTypeNames = new HashSet<string>();
            var propertyAttributes = new List<CustomAttributeData>();
            for (int i = 0; i < declaredAttributes.Count; i++)
            {
                var attributes = i == 0
                    ? declaredAttributes[i]
                    : declaredAttributes[i].Where(attribute => IsInherited(attribute, attributeTypeNames)).ToArray();
                attributeTypeNames.UnionWith(attributes.Select(GetAttributeTypeName));
                propertyAttributes.AddRange(attributes);
            }

            return propertyAttributes.ToArray();
        }

        static bool IsInherited(CustomAttributeData attribute, HashSet<string> attributeTypeNames)
        {
            var attributeUsage = FindAttributeUsage(attribute.Constructor.DeclaringType);
            return GetNamedArgument(attributeUsage, nameof(AttributeUsageAttribute.Inherited), true) &&
                   (GetNamedArgument(attributeUsage, nameof(AttributeUsageAttribute.AllowMultiple), false) ||
                    !attributeTypeNames.Contains(GetAttributeTypeName(attribute)));
        }

        static CustomAttributeData FindAttributeUsage(Type attributeType)
        {
            var current = attributeType;
            while (current != null)
            {
                foreach (var attribute in current.GetCustomAttributesData())
                {
                    if (GetAttributeTypeName(attribute) == AttributeUsageAttributeName)
                        return attribute;
                }

                current = current.BaseType;
            }

            return null;
        }

        static T GetNamedArgument<T>(CustomAttributeData attribute, string memberName, T defaultValue)
        {
            if (attribute != null)
            {
                foreach (var argument in attribute.NamedArguments)
                {
                    if (argument.MemberName == memberName)
                        return (T)argument.TypedValue.Value;
                }
            }

            return defaultValue;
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
