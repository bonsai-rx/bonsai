using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with properties whose types declare attributes.")]
    public class TypeAttributesCombinator
    {
        public AnnotatedType AnnotatedTypeProperty { get; set; }

        public NonBrowsableType NonBrowsableTypeProperty { get; set; }

        [Browsable(true)]
        public NonBrowsableType BrowsableMemberProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
