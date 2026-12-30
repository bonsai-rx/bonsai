using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with properties that declare attributes.")]
    public class MemberAttributesCombinator
    {
        public const string EditorTypeName = "Bonsai.Core.Tests.MemberEditor, Bonsai.Core.Tests";

        [Editor(EditorTypeName, DesignTypes.UITypeEditor)]
        public string TypeEditorProperty { get; set; }

        [TypeConverter(typeof(StringConverter))]
        public string TypeConverterProperty { get; set; }

        [Range(0, 1)]
        public double RangeProperty { get; set; }

        [ReadOnly(true)]
        public string ReadOnlyProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
