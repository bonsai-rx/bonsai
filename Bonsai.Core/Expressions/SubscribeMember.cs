using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Linq.Expressions;
using System.Reactive.Linq;
using System.Xml.Serialization;

namespace Bonsai.Expressions
{
    /// <summary>
    /// Represents an expression builder that subscribes to the specified observable member of
    /// each element of the sequence and merges the results into a single sequence.
    /// </summary>
    [DefaultProperty(nameof(Selector))]
    [WorkflowElementIcon(nameof(SelectMember))]
    [XmlType(Namespace = Constants.XmlNamespace)]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("Subscribes to the specified observable member of each element of the sequence and merges the results into a single sequence.")]
    public class SubscribeMember : SingleArgumentExpressionBuilder, INamedElement
    {
        /// <summary>
        /// Gets or sets the path to the observable member to subscribe to for each element
        /// of the sequence.
        /// </summary>
        [Description("The path to the observable member to subscribe to for each element of the sequence.")]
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
            var selector = ObservableMember.BuildSelector(source, Selector);
            var resultType = selector.ReturnType.GetGenericArguments()[0];
            return Expression.Call(
                typeof(SubscribeMember),
                nameof(Process),
                new[] { selector.Parameters[0].Type, resultType },
                source,
                selector);
        }

        static IObservable<TResult> Process<TSource, TResult>(
            IObservable<TSource> source,
            Func<TSource, IObservable<TResult>> selector)
        {
            return source.SelectMany(selector);
        }
    }
}
