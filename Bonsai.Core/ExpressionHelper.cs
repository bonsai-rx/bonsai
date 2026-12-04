using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Reactive;
using Bonsai.Expressions;
using System.Reflection;
using Bonsai.Properties;

namespace Bonsai
{
    /// <summary>
    /// Provides a set of static methods to manipulate expression trees.
    /// </summary>
    public static class ExpressionHelper
    {
        /// <summary>
        /// Represents the character separating class members in a member selector expression.
        /// </summary>
        public const string MemberSeparator = ".";

        /// <summary>
        /// Represents the character separating selected members in a member selector expression.
        /// </summary>
        public const string ArgumentSeparator = ",";

        /// <summary>
        /// Represents the name of the implicit parameter in a member selector expression.
        /// </summary>
        public const string ImplicitParameterName = "it";

        const char IndexBegin = '[';
        const char IndexEnd = ']';
        const char IndexArgumentSeparator = ',';

        /// <summary>
        /// Returns an array of <see cref="Type"/> objects that represent the bounded
        /// type parameters resulting from matching the specified generic type with a
        /// concrete type.
        /// </summary>
        /// <param name="genericType">The generic type definition used to test for bindings.</param>
        /// <param name="type">The <see cref="Type"/> used to bind against <paramref name="genericType"/>.</param>
        /// <returns>
        /// The array of <see cref="Type"/> objects representing the bounded type parameters,
        /// or an empty array, in case no compatible bindings are found.
        /// </returns>
        public static Type[] GetGenericTypeBindings(Type genericType, Type type)
        {
            return (from binding in ExpressionBuilder.GetParameterBindings(genericType, type)
                    select binding.Item1)
                    .ToArray();
        }

        /// <summary>
        /// Tests whether the specified type implements the generic enumerable interface.
        /// </summary>
        /// <param name="type">The <see cref="Type"/> to test.</param>
        /// <returns>
        /// <see langword="true"/> if the type implements the generic enumerable interface;
        /// otherwise, <see langword="false"/>.
        /// </returns>
        public static bool IsEnumerableType(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            var enumerableBindings = ExpressionBuilder.GetParameterBindings(typeof(IEnumerable<>), type);
            return enumerableBindings.Any();
        }

        /// <summary>
        /// Tests whether the specified type implements a serialization compatible collection.
        /// </summary>
        /// <param name="type">The <see cref="Type"/> to test.</param>
        /// <returns>
        /// <see langword="true"/> if the type implements a serialization compatible collection;
        /// otherwise, <see langword="false"/>.
        /// </returns>
        public static bool IsCollectionType(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            return typeof(System.Collections.IList).IsAssignableFrom(type);
        }

        internal static Expression CreateTuple(Expression[] arguments)
        {
            return CreateTuple(arguments, 0);
        }

        internal static Expression CreateTuple(Expression[] arguments, int offset)
        {
            const int MaxLength = 7;
            var length = arguments.Length - offset;
            if (length > MaxLength)
            {
                var rest = CreateTuple(arguments, offset + MaxLength);
                var selectedArguments = new Expression[MaxLength + 1];
                selectedArguments[MaxLength] = rest;
                Array.Copy(arguments, offset, selectedArguments, 0, MaxLength);
                var memberTypes = Array.ConvertAll(selectedArguments, member => member.Type);
                var constructor = typeof(Tuple<,,,,,,,>).MakeGenericType(memberTypes).GetConstructors()[0];
                return Expression.New(constructor, selectedArguments);
            }
            else
            {
                if (offset > 0)
                {
                    var selectedArguments = new Expression[length];
                    Array.Copy(arguments, offset, selectedArguments, 0, length);
                    arguments = selectedArguments;
                }
                var memberTypes = Array.ConvertAll(arguments, member => member.Type);
                return Expression.Call(typeof(Tuple), nameof(Tuple.Create), memberTypes, arguments);
            }
        }

        /// <summary>
        /// Extracts the set of member accessor paths from a composite selector string.
        /// </summary>
        /// <param name="selector">
        /// The comma-separated selector string used to extract multiple members.
        /// </param>
        /// <returns>
        /// An enumerator of the set of member accessor paths extracted from
        /// the composite selector string.
        /// </returns>
        public static IEnumerable<string> SelectMemberNames(string selector)
        {
            if (string.IsNullOrEmpty(selector))
            {
                yield break;
            }

            var indexCounter = 0;
            var argumentBuilder = new StringBuilder();
            var trailingSeparator = Enumerable.Repeat(IndexArgumentSeparator, 1);
            foreach (var character in Enumerable.Concat(selector, trailingSeparator))
            {
                if (character != IndexArgumentSeparator || indexCounter > 0)
                {
                    if (character == IndexBegin) indexCounter++;
                    if (character == IndexEnd) indexCounter--;
                    argumentBuilder.Append(character);
                }
                else
                {
                    var argument = argumentBuilder.ToString().Trim();
                    if (argument.Length == 0)
                    {
                        throw new InvalidOperationException("Empty argument specification is not allowed.");
                    }

                    yield return argument;
                    argumentBuilder.Clear();
                }
            }

            if (indexCounter > 0)
            {
                throw new InvalidOperationException("Error parsing member specification: invalid format.");
            }
        }

        /// <summary>
        /// Returns the set of member selector expressions specified by a composite selector string.
        /// </summary>
        /// <param name="expression">The object to which the members belong.</param>
        /// <param name="selector">
        /// The comma-separated selector string used to extract multiple members.
        /// </param>
        /// <returns>
        /// A set of <see cref="Expression"/> instances representing the member variables accessed by
        /// the composite selector string.
        /// </returns>
        public static IEnumerable<Expression> SelectMembers(Expression expression, string selector)
        {
            if (string.IsNullOrWhiteSpace(selector))
            {
                yield return expression;
                yield break;
            }

            var selectedMemberNames = SelectMemberNames(selector);
            foreach (var memberPath in selectedMemberNames)
            {
                yield return MemberAccess(expression, memberPath);
            }
        }

        /// <summary>
        /// Creates an <see cref="Expression"/> representing a chained access to a member
        /// variable.
        /// </summary>
        /// <param name="instance">The object to which the member chain belongs.</param>
        /// <param name="memberPath">
        /// The path to an inner member variable, separated by a dot. Indexed accessors
        /// are also allowed.
        /// </param>
        /// <returns>The created <see cref="Expression"/>.</returns>
        public static Expression MemberAccess(Expression instance, string memberPath)
        {
            if (instance == null)
            {
                throw new ArgumentNullException(nameof(instance));
            }

            if (!string.IsNullOrWhiteSpace(memberPath) && memberPath != ImplicitParameterName)
            {
                var memberNames = memberPath.Split(new[] { MemberSeparator }, StringSplitOptions.None);
                for (int i = 0; i < memberNames.Length; i++)
                {
                    var memberName = memberNames[i];
                    if (string.IsNullOrEmpty(memberName))
                    {
                        throw new ArgumentException("Member path contains invalid or duplicate member separator character.", nameof(memberPath));
                    }

                    var indexBegin = memberName.IndexOf(IndexBegin);
                    if (indexBegin == 0) throw new ArgumentException("Index accessor must be preceded by a member name.", nameof(memberPath));
                    var propertyName = indexBegin < 0 ? memberName : memberName.Substring(0, indexBegin);
                    if (propertyName != ImplicitParameterName || i > 0)
                    {
                        instance = PropertyOrField(instance, propertyName);
                        if (indexBegin < 0) continue;
                    }

                    while (indexBegin > 0)
                    {
                        var indexEnd = memberName.IndexOf(IndexEnd, indexBegin + 1);
                        if (indexEnd < 0)
                        {
                            throw new ArgumentException("Member path has badly formatted index accessor.", nameof(memberPath));
                        }

                        var indexerArguments = memberName
                            .Substring(indexBegin + 1, indexEnd - indexBegin - 1)
                            .Split(new[] { IndexArgumentSeparator }, StringSplitOptions.RemoveEmptyEntries);
                        var indexerTypes = GetIndexerTypes(instance, indexerArguments.Length);
                        var indexes = indexerArguments.Zip(
                            indexerTypes,
                            (index, type) => Expression.Constant(Convert.ChangeType(index, type)));
                        instance = Index(instance, indexes.ToArray());
                        indexBegin = memberName.IndexOf(IndexBegin, indexEnd + 1);
                    }
                }
            }

            return instance;
        }

        /// <summary>
        /// Returns the members of the specified type that can be selected as values.
        /// </summary>
        /// <remarks>
        /// Each returned member can be specified by name as the selector of <see cref="SelectMember"/>.
        /// Obsolete members and members that are not browsable are excluded.
        /// </remarks>
        /// <param name="type">The type from which to return the members.</param>
        /// <returns>
        /// The <see cref="FieldInfo"/> or <see cref="PropertyInfo"/> of each member that can be selected.
        /// </returns>
        public static IEnumerable<MemberInfo> GetSelectableMembers(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            var fieldNames = type.GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Where(IsBrowsableMember)
                .OrderBy(field => field.MetadataToken)
                .Select(field => field.Name);
            var propertyNames = GetReadableProperties(type)
                .Where(IsBrowsableMember)
                .OrderBy(property => property.MetadataToken)
                .Select(property => property.Name);
            return fieldNames.Concat(propertyNames)
                .Select(name => FindPropertyOrField(type, name))
                .Distinct();
        }

        /// <summary>
        /// Returns the observable members of the specified type, together with the type of the
        /// values in each sequence.
        /// </summary>
        /// <remarks>
        /// Each returned member can be specified by name as the selector of
        /// <see cref="ObservableMember"/> or <see cref="SubscribeMember"/>. Obsolete members and
        /// members that are not browsable are excluded.
        /// </remarks>
        /// <param name="type">The type from which to return the members.</param>
        /// <returns>
        /// An <see cref="ObservableMemberInfo"/> for each observable member of the type.
        /// </returns>
        public static IEnumerable<ObservableMemberInfo> GetObservableMembers(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            return GetObservableMembersIterator(type);
        }

        static IEnumerable<ObservableMemberInfo> GetObservableMembersIterator(Type type)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in GetSelectableMembers(type))
            {
                names.Add(member.Name);
                var memberType = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;
                var elementType = GetObservableElementType(memberType);
                if (elementType != null)
                    yield return new ObservableMemberInfo(member.Name, elementType);
            }

            foreach (var eventInfo in type.GetEvents(BindingFlags.Instance | BindingFlags.Public)
                                          .Where(IsBrowsableMember)
                                          .OrderBy(eventInfo => eventInfo.MetadataToken))
            {
                if (!names.Add(eventInfo.Name))
                    continue;

                var payloadType = GetEventPayloadType(eventInfo.EventHandlerType);
                if (payloadType != null)
                    yield return new ObservableMemberInfo(eventInfo.Name, payloadType);
            }
        }

        internal static Type GetObservableElementType(Type type)
        {
            var bindings = GetGenericTypeBindings(typeof(IObservable<>), type);
            return bindings.Length == 1 ? bindings[0] : null;
        }

        internal static Type GetEventPayloadType(Type handlerType)
        {
            var invokeMethod = handlerType.GetMethod(nameof(Action.Invoke));
            if (invokeMethod is null || invokeMethod.ReturnType != typeof(void))
                return null;

            var parameterTypes = Array.ConvertAll(invokeMethod.GetParameters(), parameter => parameter.ParameterType);
            if (Array.Exists(parameterTypes, type => type.IsByRef || type.IsPointer))
                return null;

            return parameterTypes.Length switch
            {
                0 => typeof(Unit),
                1 => parameterTypes[0],
                _ => CreateTuple(Array.ConvertAll(parameterTypes, type => (Expression)Expression.Parameter(type))).Type
            };
        }

        static IEnumerable<Type> GetInterfaceChain(Type interfaceType)
        {
            return Enumerable.Repeat(interfaceType, 1).Concat(interfaceType.GetInterfaces());
        }

        static IEnumerable<PropertyInfo> GetReadableProperties(Type type)
        {
            var declaringTypes = type.IsInterface ? GetInterfaceChain(type) : Enumerable.Repeat(type, 1);
            return declaringTypes
                .SelectMany(declaringType => declaringType.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                .Where(property => property.GetIndexParameters().Length == 0 && property.GetGetMethod() != null);
        }

        static bool IsBrowsableMember(MemberInfo member)
        {
            return !member.IsDefined(typeof(ObsoleteAttribute)) &&
                   !member.GetCustomAttributes<System.ComponentModel.BrowsableAttribute>()
                          .Contains(System.ComponentModel.BrowsableAttribute.No);
        }

        internal static MemberExpression Property(Expression expression, string propertyName)
        {
            var type = expression.Type;
            while (type is not null)
            {
                var bindingFlags = BindingFlags.Instance | BindingFlags.IgnoreCase | BindingFlags.DeclaredOnly;
                var property = type.GetProperty(propertyName, bindingFlags | BindingFlags.Public);
                property ??= type.GetProperty(propertyName, bindingFlags | BindingFlags.NonPublic);
                if (property is not null)
                    return Expression.Property(expression, property);

                type = type.BaseType;
            }

            throw new ArgumentException($"Instance property '{propertyName}' is not defined for type '{expression.Type}'");
        }

        internal static MemberExpression PropertyOrField(Expression expression, string propertyOrFieldName)
        {
            var member = FindPropertyOrField(expression.Type, propertyOrFieldName);
            if (member is not null)
            {
                return Expression.MakeMemberAccess(expression, member);
            }

            if (expression.Type.IsInterface)
            {
                throw new ArgumentException(
                    string.Format("'{0}' is not a member of type '{1}'", propertyOrFieldName, expression.Type),
                    nameof(propertyOrFieldName));
            }

            throw new ArgumentException($"Instance property '{propertyOrFieldName}' is not defined for type '{expression.Type}'");
        }

        internal static MemberInfo FindPropertyOrField(Type type, string propertyOrFieldName)
        {
            if (type.IsInterface)
            {
                foreach (var interfaceType in GetInterfaceChain(type))
                {
                    var property = interfaceType.GetProperty(propertyOrFieldName);
                    if (property != null)
                    {
                        return property;
                    }
                }

                return null;
            }

            while (type is not null)
            {
                var bindingFlags = BindingFlags.Instance | BindingFlags.IgnoreCase | BindingFlags.DeclaredOnly;
                var member = (MemberInfo)type.GetProperty(propertyOrFieldName, bindingFlags | BindingFlags.Public) ??
                             type.GetField(propertyOrFieldName, bindingFlags | BindingFlags.Public) ??
                             (MemberInfo)type.GetProperty(propertyOrFieldName, bindingFlags | BindingFlags.NonPublic) ??
                             type.GetField(propertyOrFieldName, bindingFlags | BindingFlags.NonPublic);
                if (member is not null)
                    return member;

                type = type.BaseType;
            }

            return null;
        }

        internal static Type[] GetIndexerTypes(Expression expression, int length)
        {
            if (expression.Type.IsArray)
            {
                var arrayRank = expression.Type.GetArrayRank();
                if (arrayRank != length)
                {
                    throw new InvalidOperationException(string.Format(Resources.Exception_IndexerNotFound, expression.Type));
                }

                var indexerTypes = new Type[arrayRank];
                for (int i = 0; i < indexerTypes.Length; i++)
                {
                    indexerTypes[i] = typeof(int);
                }

                return indexerTypes;
            }
            else
            {
                var indexerTypes = (from member in expression.Type.GetDefaultMembers().OfType<PropertyInfo>()
                                    let parameters = member.GetIndexParameters()
                                    where parameters.Length == length
                                    select parameters)
                                    .ToArray();
                if (indexerTypes.Length == 0)
                {
                    throw new InvalidOperationException(string.Format(Resources.Exception_IndexerNotFound, expression.Type));
                }

                return Array.ConvertAll(indexerTypes[0], parameter => parameter.ParameterType);
            }
        }

        internal static Expression Index(Expression expression, params Expression[] indexes)
        {
            if (expression.Type.IsArray) return Expression.ArrayIndex(expression, indexes);
            else
            {
                var indexer = (from member in expression.Type.GetDefaultMembers().OfType<PropertyInfo>()
                               let parameters = member.GetIndexParameters()
                               where parameters.Length == indexes.Length
                               select member)
                               .FirstOrDefault();
                return Expression.Property(expression, indexer, indexes);
            }
        }

        /// <summary>
        /// Creates an <see cref="Expression"/> representing the result of parsing
        /// a string with the specified pattern.
        /// </summary>
        /// <param name="expression">
        /// An <see cref="Expression"/> that represents the string to parse.
        /// </param>
        /// <param name="pattern">
        /// The parse pattern to match, including data type format specifiers.
        /// If <paramref name="pattern"/> is <see langword="null"/>, the input string is returned.
        /// </param>
        /// <returns>
        /// An <see cref="Expression"/> that represents the result of parsing
        /// the specified string.
        /// </returns>
        public static Expression Parse(Expression expression, string pattern)
        {
            if (expression == null)
            {
                throw new ArgumentNullException(nameof(expression));
            }

            if (expression.Type != typeof(string))
            {
                throw new ArgumentException("The input expression must be a string type.", nameof(expression));
            }

            if (pattern == null)
            {
                return expression;
            }

            var tokenTypes = new List<Type>();
            var regexPattern = new StringBuilder(pattern.Length);
            for (int i = 0; i < pattern.Length; i++)
            {
                var c = pattern[i];
                if (c == '%')
                {
                    Type tokenType;
                    var token = pattern[++i];
                    switch (token)
                    {
                        case 'B': tokenType = typeof(byte); break;
                        case 'h': tokenType = typeof(short); break;
                        case 'H': tokenType = typeof(ushort); break;
                        case 'i': tokenType = typeof(int); break;
                        case 'I': tokenType = typeof(uint); break;
                        case 'l': tokenType = typeof(long); break;
                        case 'L': tokenType = typeof(ulong); break;
                        case 'f': tokenType = typeof(float); break;
                        case 'd': tokenType = typeof(double); break;
                        case 'b': tokenType = typeof(bool); break;
                        case 'c': tokenType = typeof(char); break;
                        case 't': tokenType = typeof(DateTimeOffset); break;
                        case 'T': tokenType = typeof(TimeSpan); break;
                        case 's': tokenType = typeof(string); break;
                        case '%': regexPattern.Append(token); continue;
                        default: throw new ArgumentException("The parse pattern contains invalid token specifiers.");
                    }

                    tokenTypes.Add(tokenType);
                    regexPattern.Append("(.*)");
                }
                else regexPattern.Append(c);
            }

            var typeArguments = tokenTypes.ToArray();
            var regex = new Regex(regexPattern.ToString(), RegexOptions.Singleline);
            var regexExpression = Expression.Constant(regex);
            var matchVariable = Expression.Variable(typeof(Match));
            var matchExpression = Expression.Call(regexExpression, nameof(Regex.Match), null, expression);
            var matchAssignment = Expression.Assign(matchVariable, matchExpression);
            var matchResult = Expression.Property(matchVariable, nameof(Match.Success));
            var invariantCulture = Expression.Constant(CultureInfo.InvariantCulture);

            var inputValidation = Expression.IfThen(
                Expression.Equal(expression, Expression.Constant(null, typeof(string))),
                Expression.Throw(Expression.Constant(
                    new InvalidOperationException("The input string cannot be null."))));

            int groupIndex = 1;
            var groupParsers = Array.ConvertAll(typeArguments, tokenType =>
            {
                var groupExpression = Expression.Property(matchVariable, nameof(Match.Groups));
                var groupIndexer = Expression.Property(groupExpression, "Item", Expression.Constant(groupIndex++));
                var groupValueExpression = Expression.Property(groupIndexer, nameof(Group.Value));
                if (tokenType == typeof(string)) return (Expression)groupValueExpression;
                if (tokenType == typeof(int) || tokenType == typeof(long) ||
                    tokenType == typeof(float) || tokenType == typeof(double) ||
                    tokenType == typeof(DateTimeOffset) || tokenType == typeof(TimeSpan))
                {
                    return Expression.Call(tokenType, nameof(int.Parse), null, groupValueExpression, invariantCulture);
                }
                else return Expression.Call(tokenType, nameof(bool.Parse), null, groupValueExpression);
            });

            var matchValidation = Expression.IfThen(
                Expression.Not(matchResult),
                Expression.Throw(Expression.Constant(
                    new InvalidOperationException("The input string failed to match the parse pattern."))));

            Expression resultExpression;
            switch (typeArguments.Length)
            {
                case 0: resultExpression = Expression.Constant(Unit.Default); break;
                case 1: resultExpression = groupParsers[0]; break;
                default:
                    resultExpression = (Expression)Expression.Call(typeof(Tuple), nameof(Tuple.Create), typeArguments, groupParsers);
                    break;
            }

            return Expression.Block(new[] { matchVariable },
                inputValidation,
                matchAssignment,
                matchValidation,
                resultExpression);
        }

        static readonly MethodInfo convertAllMethod = typeof(Array).GetMethod(nameof(Array.ConvertAll));
        static readonly MethodInfo splitMethod = (from method in typeof(string).GetMethods()
                                                  where method.Name == nameof(string.Split)
                                                  let parameters = method.GetParameters()
                                                  where parameters.Length == 2 && parameters[0].ParameterType == typeof(string[])
                                                  select method).Single();

        /// <summary>
        /// Creates an <see cref="Expression"/> representing the result of first
        /// splitting a string using separator tokens and then parsing each of the
        /// elements against the specified pattern.
        /// </summary>
        /// <param name="expression">
        /// An <see cref="Expression"/> that represents the string to parse.
        /// </param>
        /// <param name="pattern">
        /// The parse pattern to match, including data type format specifiers.
        /// If <paramref name="pattern"/> is <see langword="null"/>, each of the resulting
        /// element strings is returned unchanged.
        /// </param>
        /// <param name="separator">
        /// An optional array of delimiters used for splitting the string into
        /// individual elements before parsing. If the array is empty, the input
        /// string is parsed directly without further processing.
        /// </param>
        /// <returns>
        /// An <see cref="Expression"/> that represents the result of splitting and parsing
        /// the specified string. If a separator array is specified, the resulting expression
        /// will be of type <see cref="System.Array"/>.
        /// </returns>
        public static Expression Parse(Expression expression, string pattern, params string[] separator)
        {
            if (expression == null)
            {
                throw new ArgumentNullException(nameof(expression));
            }

            if (separator == null)
            {
                throw new ArgumentNullException(nameof(separator));
            }

            if (separator.Length > 0)
            {
                var separatorExpression = Expression.Constant(separator);
                var splitOptions = Expression.Constant(StringSplitOptions.RemoveEmptyEntries);
                var elements = Expression.Call(expression, splitMethod, separatorExpression, splitOptions);
                var elementParameter = Expression.Parameter(typeof(string));
                var elementParseBody = Parse(elementParameter, pattern);
                var elementConverterType = typeof(Converter<,>).MakeGenericType(elementParameter.Type, elementParseBody.Type);
                var elementParser = Expression.Lambda(elementConverterType, elementParseBody, elementParameter);
                return Expression.Call(convertAllMethod.MakeGenericMethod(elementParameter.Type, elementParseBody.Type), elements, elementParser);
            }
            else return Parse(expression, pattern);
        }
    }
}
