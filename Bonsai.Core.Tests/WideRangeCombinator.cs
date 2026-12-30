using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with a property whose range differs from another operator.")]
    public class WideRangeCombinator
    {
        [Range(0, 10)]
        public double RangeProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
