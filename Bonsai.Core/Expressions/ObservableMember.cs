using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Linq.Expressions;
using System.Reactive;
using System.Reactive.Linq;
using System.Reflection;
using System.Xml.Serialization;

namespace Bonsai.Expressions
{
    /// <summary>
    /// Represents an expression builder that returns the specified observable member of each
    /// element of the sequence.
    /// </summary>
    [DefaultProperty(nameof(Selector))]
    [XmlType(Namespace = Constants.XmlNamespace)]
    [WorkflowElementCategory(ElementCategory.Transform)]
    [WorkflowElementIcon(typeof(Reactive.CreateObservable), nameof(Reactive.CreateObservable))]
    [Description("Returns the specified observable member of each element of the sequence.")]
    public class ObservableMember : SingleArgumentExpressionBuilder, INamedElement
    {
        static readonly MethodInfo FromEventMethod = typeof(Observable)
            .GetMethods()
            .Single(method => method.Name == nameof(Observable.FromEvent) &&
                              method.GetGenericArguments().Length == 2 &&
                              method.GetParameters().Length == 3 &&
                              method.GetParameters()[0].ParameterType.IsGenericType &&
                              method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(Func<,>));

        /// <summary>
        /// Gets or sets the path to the observable member of each element of the sequence.
        /// </summary>
        [Description("The path to the observable member of each element of the sequence.")]
        [Editor("Bonsai.Design.ObservableMemberSelectorEditor, Bonsai.Design", DesignTypes.UITypeEditor)]
        public string Selector { get; set; }

        string INamedElement.Name
        {
            get
            {
                var selector = Selector;
                return string.IsNullOrEmpty(selector) ? GetElementDisplayName(GetType()) : selector;
            }
        }

        /// <inheritdoc/>
        public override Expression Build(IEnumerable<Expression> arguments)
        {
            var source = arguments.First();
            var selector = BuildSelector(source, Selector);
            var resultType = selector.ReturnType.GetGenericArguments()[0];
            return Expression.Call(
                typeof(ObservableMember),
                nameof(Process),
                new[] { selector.Parameters[0].Type, resultType },
                source,
                selector);
        }

        internal static LambdaExpression BuildSelector(Expression source, string selector)
        {
            var sourceType = source.Type.GetGenericArguments()[0];
            var parameter = Expression.Parameter(sourceType);
            var observable = BuildObservable(parameter, selector);
            return Expression.Lambda(observable, parameter);
        }

        static Expression BuildObservable(Expression instance, string selector)
        {
            if (string.IsNullOrEmpty(selector))
            {
                var observableType = GetObservableType(instance.Type);
                if (observableType is null)
                {
                    throw new InvalidOperationException(
                        $"The type '{instance.Type}' is not an observable sequence.");
                }

                return Expression.Convert(instance, observableType);
            }

            var separatorIndex = selector.LastIndexOf(ExpressionHelper.MemberSeparator, StringComparison.Ordinal);
            if (separatorIndex >= 0)
            {
                instance = ExpressionHelper.MemberAccess(instance, selector.Substring(0, separatorIndex));
            }

            var memberName = selector.Substring(separatorIndex + 1);
            var type = instance.Type;
            var member = ExpressionHelper.FindPropertyOrField(type, memberName);
            if (member is not null)
            {
                var memberAccess = Expression.MakeMemberAccess(instance, member);
                var observableType = GetObservableType(memberAccess.Type);
                if (observableType is not null)
                {
                    return Expression.Convert(memberAccess, observableType);
                }
            }

            var eventInfo = type.GetEvent(memberName, BindingFlags.Public | BindingFlags.Instance);
            if (eventInfo is not null)
            {
                return BuildEventObservable(instance, eventInfo);
            }

            throw new InvalidOperationException(
                $"'{memberName}' is not an observable member of type '{type}'.");
        }

        static Type GetObservableType(Type type)
        {
            var elementType = ExpressionHelper.GetObservableElementType(type);
            return elementType is null ? null : typeof(IObservable<>).MakeGenericType(elementType);
        }

        static Expression BuildEventObservable(Expression instance, EventInfo eventInfo)
        {
            var handlerType = eventInfo.EventHandlerType;
            if (ExpressionHelper.GetEventPayloadType(handlerType) is null)
            {
                throw new InvalidOperationException(
                    $"The event '{eventInfo.Name}' has a handler type '{handlerType}' which is not supported.");
            }

            var invokeMethod = handlerType.GetMethod(nameof(Action.Invoke));
            var handlerParameters = Array.ConvertAll(
                invokeMethod.GetParameters(),
                parameter => Expression.Parameter(parameter.ParameterType, parameter.Name));
            Expression payload = handlerParameters.Length switch
            {
                0 => Expression.Constant(Unit.Default),
                1 => handlerParameters[0],
                _ => ExpressionHelper.CreateTuple(handlerParameters)
            };

            var onNext = Expression.Parameter(typeof(Action<>).MakeGenericType(payload.Type));
            var handler = Expression.Lambda(handlerType, Expression.Invoke(onNext, payload), handlerParameters);
            var conversion = Expression.Lambda(Expression.GetFuncType(onNext.Type, handlerType), handler, onNext);
            var handlerParameter = Expression.Parameter(handlerType);
            var addHandler = Expression.Lambda(
                Expression.GetActionType(handlerType),
                Expression.Call(instance, eventInfo.AddMethod, handlerParameter),
                handlerParameter);
            var removeHandler = Expression.Lambda(
                Expression.GetActionType(handlerType),
                Expression.Call(instance, eventInfo.RemoveMethod, handlerParameter),
                handlerParameter);
            return Expression.Call(
                FromEventMethod.MakeGenericMethod(handlerType, payload.Type),
                conversion,
                addHandler,
                removeHandler);
        }

        static IObservable<IObservable<TResult>> Process<TSource, TResult>(
            IObservable<TSource> source,
            Func<TSource, IObservable<TResult>> selector)
        {
            return source.Select(selector);
        }
    }
}
