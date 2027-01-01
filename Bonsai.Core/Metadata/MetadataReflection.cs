using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Bonsai.Metadata
{
    static class MetadataReflection
    {
        internal static string GetAttributeTypeName(this CustomAttributeData attribute)
        {
            return attribute.Constructor.DeclaringType.FullName;
        }

        internal static CustomAttributeData FindAttribute(this IList<CustomAttributeData> attributes, string attributeTypeName)
        {
            for (int i = 0; i < attributes.Count; i++)
            {
                if (attributes[i].GetAttributeTypeName() == attributeTypeName)
                    return attributes[i];
            }

            return null;
        }

        internal static CustomAttributeData FindAttribute(this Type type, string attributeTypeName, out Type declaringType)
        {
            declaringType = type;
            while (declaringType != null)
            {
                var attribute = declaringType.GetCustomAttributesData().FindAttribute(attributeTypeName);
                if (attribute != null)
                    return attribute;
                declaringType = declaringType.BaseType;
            }

            return null;
        }

        internal static T GetNamedArgument<T>(this CustomAttributeData attribute, string memberName, T defaultValue)
        {
            foreach (var argument in attribute.NamedArguments)
            {
                if (argument.MemberName == memberName)
                    return (T)argument.TypedValue.Value;
            }

            return defaultValue;
        }

        internal static string GetDefinitionName(this Type type)
        {
            return type.IsGenericType ? type.GetGenericTypeDefinition().FullName : type.FullName;
        }

        internal static bool IsType(this Type type, string typeName)
        {
            var current = type;
            while (current != null)
            {
                if (current.GetDefinitionName() == typeName)
                    return true;
                current = current.BaseType;
            }

            return type.GetInterfaces().Any(interfaceType => interfaceType.GetDefinitionName() == typeName);
        }
    }
}
