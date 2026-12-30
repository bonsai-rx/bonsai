using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with virtual properties that declare ranges.")]
    public class RangeBaseCombinator
    {
        [Range(0, 1)]
        public virtual double InheritedRangeProperty { get; set; }

        [Range(0, 1)]
        public virtual double RedeclaredRangeProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
