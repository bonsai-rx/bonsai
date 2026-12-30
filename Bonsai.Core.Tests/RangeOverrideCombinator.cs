using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Description("Represents an operator that overrides properties declaring ranges.")]
    public class RangeOverrideCombinator : RangeBaseCombinator
    {
        [Description("The property that inherits its range.")]
        public override double InheritedRangeProperty { get; set; }

        [Range(0, 10)]
        public override double RedeclaredRangeProperty { get; set; }
    }
}
