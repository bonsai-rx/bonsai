using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using System.Xml.Serialization;
using Bonsai.Expressions;

namespace Bonsai
{
    class WorkflowTypeMap
    {
        const string ClrNamespaceScheme = "clr-namespace";
        const string AssemblyNameArgument = ";assembly=";
        internal static readonly string CoreAssemblyName = typeof(ExpressionBuilder).Assembly.GetName().Name;
        static readonly string CoreNamespace = typeof(WorkflowBuilder).Namespace;
        static readonly string ExpressionsNamespace = typeof(ExpressionBuilder).Namespace;
        static readonly string XmlTypeAttributeName = typeof(XmlTypeAttribute).FullName;
        static readonly string ObsoleteAttributeName = typeof(ObsoleteAttribute).FullName;
        static readonly string ProxyTypeAttributeName = typeof(ProxyTypeAttribute).FullName;

        readonly Dictionary<string, Type> forwardedTypes = new();
        readonly Dictionary<Type, Type> proxyTypes = new();
        readonly Dictionary<string, Type> defaultTypes = new();

        public WorkflowTypeMap(Func<AssemblyName, Assembly> assemblyResolver)
        {
            AssemblyResolver = assemblyResolver ?? throw new ArgumentNullException(nameof(assemblyResolver));
            var coreAssembly = ResolveAssembly(new AssemblyName(CoreAssemblyName));

            var legacyTypes = new Dictionary<string, Type>();
            foreach (var type in coreAssembly.GetTypes())
            {
                var attributes = type.GetCustomAttributesData();
                var xmlType = FindAttribute(attributes, XmlTypeAttributeName);
                var obsolete = FindAttribute(attributes, ObsoleteAttributeName) != null;
                var proxyType = FindAttribute(attributes, ProxyTypeAttributeName);
                if (xmlType == null)
                    continue;

                var xmlTypeName = GetXmlTypeName(xmlType);
                if (type.IsGenericType)
                {
                    if (!type.IsAbstract && (!obsolete || proxyType != null) && !string.IsNullOrEmpty(xmlTypeName))
                    {
                        var arity = type.GetGenericArguments().Length.ToString(CultureInfo.InvariantCulture);
                        forwardedTypes.Add($"{type.Namespace}.{xmlTypeName}`{arity},{CoreAssemblyName}", type);
                    }
                }
                else if (type.Namespace == ExpressionsNamespace || type.Namespace == CoreNamespace)
                {
                    var name = string.IsNullOrEmpty(xmlTypeName) ? type.Name : xmlTypeName;
                    if (!obsolete)
                        defaultTypes[name] = type;
                    else if (type.Namespace == ExpressionsNamespace && !type.IsAbstract)
                        legacyTypes[name] = type;
                }

                if (proxyType != null &&
                    proxyType.ConstructorArguments.Count > 0 &&
                    proxyType.ConstructorArguments[0].Value is Type destination)
                {
                    proxyTypes.Add(type, destination);
                }
            }

            foreach (var legacyType in legacyTypes)
            {
                if (!defaultTypes.ContainsKey(legacyType.Key))
                    defaultTypes.Add(legacyType.Key, legacyType.Value);
            }
        }

        Func<AssemblyName, Assembly> AssemblyResolver { get; }

        public Assembly ResolveAssembly(AssemblyName assemblyName)
        {
            return AssemblyResolver(assemblyName) ?? throw new FileNotFoundException(
                $"Could not find assembly '{assemblyName.FullName}'.",
                assemblyName.FullName);
        }

        public Type ResolveXmlType(XElement element)
        {
            var value = (string)element.Attribute(WorkflowMetadataReader.XsiTypeAttributeName);
            if (value == null)
                return null;

            var typeArguments = (string)element.Attribute(WorkflowMetadataReader.TypeArgumentsAttributeName);
            var name = SplitPrefix(value, out string prefix);
            var xmlNamespace = GetNamespace(element, prefix);
            if (xmlNamespace == Constants.XmlNamespace && string.IsNullOrEmpty(typeArguments))
            {
                if (defaultTypes.TryGetValue(name, out Type defaultType))
                    return defaultType;

                throw new InvalidOperationException(
                    $"The specified type was not recognized: name='{name}', namespace='{xmlNamespace}'.");
            }

            var genericArguments = string.IsNullOrEmpty(typeArguments)
                ? Type.EmptyTypes
                : ResolveTypeArguments(typeArguments, element, LookupType);
            var type = LookupType(xmlNamespace, name, genericArguments);
            return proxyTypes.TryGetValue(type, out Type proxyType) ? proxyType : type;
        }

        internal static Type[] ResolveTypeArguments<TState>(string value, TState state, Func<TState, string, Type[], Type> typeResolver)
        {
            var i = 0;
            var builder = new StringBuilder(value.Length);
            var typeArguments = new List<Type>();
            var stack = new Stack<GenericTypeFrame>();
            bool hasNext;
            do
            {
                hasNext = i < value.Length;
                var c = hasNext ? value[i++] : ',';
                switch (c)
                {
                    case '(':
                        stack.Push(new GenericTypeFrame(builder.ToString(), typeArguments));
                        typeArguments = new List<Type>();
                        builder.Clear();
                        break;
                    case ',':
                    case ')':
                        if (builder.Length > 0)
                        {
                            typeArguments.Add(typeResolver(state, builder.ToString(), Type.EmptyTypes));
                            builder.Clear();
                        }

                        if (c == ')')
                        {
                            var genericType = stack.Pop();
                            var type = typeResolver(state, genericType.TypeName, typeArguments.ToArray());
                            typeArguments = genericType.EnclosingArguments;
                            typeArguments.Add(type);
                        }
                        break;
                    default:
                        builder.Append(c);
                        break;
                }
            }
            while (hasNext);
            return typeArguments.ToArray();
        }

        Type LookupType(XElement element, string typeName, Type[] typeArguments)
        {
            var name = SplitPrefix(typeName, out string prefix);
            return LookupType(GetNamespace(element, prefix), name, typeArguments);
        }

        Type LookupType(string xmlNamespace, string name, Type[] typeArguments)
        {
            string typeNamespace;
            string assemblyName;
            if (xmlNamespace == Constants.XmlNamespace)
            {
                typeNamespace = ExpressionsNamespace;
                assemblyName = CoreAssemblyName;
            }
            else ParseClrNamespace(xmlNamespace, out typeNamespace, out assemblyName);

            if (typeArguments.Length > 0)
                name = name + "`" + typeArguments.Length.ToString(CultureInfo.InvariantCulture);

            var typeName = string.IsNullOrEmpty(typeNamespace)
                ? name + "," + assemblyName
                : typeNamespace + "." + name + "," + assemblyName;
            if (!forwardedTypes.TryGetValue(typeName, out Type type))
                type = Type.GetType(typeName, ResolveAssembly, null, throwOnError: true);
            return type.IsGenericTypeDefinition ? type.MakeGenericType(typeArguments) : type;
        }

        internal static void ParseClrNamespace(string xmlNamespace, out string typeNamespace, out string assemblyName)
        {
            var path = SplitPrefix(xmlNamespace, out string scheme);
            if (scheme != ClrNamespaceScheme)
            {
                throw new ArgumentException(
                    $"The XML namespace '{xmlNamespace}' is not a valid CLR namespace.",
                    nameof(xmlNamespace));
            }

            var separator = path.IndexOf(AssemblyNameArgument, StringComparison.Ordinal);
            if (separator < 0)
            {
                typeNamespace = path;
                assemblyName = string.Empty;
            }
            else
            {
                typeNamespace = path.Substring(0, separator);
                assemblyName = path.Substring(separator + AssemblyNameArgument.Length);
            }
        }

        internal static string GetNamespace(XElement element, string prefix)
        {
            var xmlNamespace = string.IsNullOrEmpty(prefix)
                ? element.GetDefaultNamespace()
                : element.GetNamespaceOfPrefix(prefix);
            if (xmlNamespace == null)
                throw new InvalidOperationException($"The namespace prefix '{prefix}' is not defined.");
            return xmlNamespace.NamespaceName;
        }

        internal static string SplitPrefix(string value, out string prefix)
        {
            var index = value.IndexOf(':');
            if (index < 0)
            {
                prefix = string.Empty;
                return value;
            }

            prefix = value.Substring(0, index);
            return value.Substring(index + 1);
        }

        static CustomAttributeData FindAttribute(IList<CustomAttributeData> attributes, string attributeTypeName)
        {
            for (int i = 0; i < attributes.Count; i++)
            {
                if (attributes[i].Constructor.DeclaringType.FullName == attributeTypeName)
                    return attributes[i];
            }

            return null;
        }

        static string GetXmlTypeName(CustomAttributeData xmlType)
        {
            var typeName = xmlType.ConstructorArguments.Count > 0
                ? xmlType.ConstructorArguments[0].Value as string
                : null;
            foreach (var argument in xmlType.NamedArguments)
            {
                if (argument.MemberName == nameof(XmlTypeAttribute.TypeName))
                    typeName = argument.TypedValue.Value as string;
            }

            return typeName;
        }

        readonly struct GenericTypeFrame(string typeName, List<Type> enclosingArguments)
        {
            public readonly string TypeName = typeName;
            public readonly List<Type> EnclosingArguments = enclosingArguments;
        }
    }
}
