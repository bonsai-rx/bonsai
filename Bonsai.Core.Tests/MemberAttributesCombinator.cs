using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with properties that declare editors and converters.")]
    public class MemberAttributesCombinator
    {
        public const string EditorTypeName = "Bonsai.Core.Tests.MemberEditor, Bonsai.Core.Tests";
        public const string ConverterTypeName = "Bonsai.Core.Tests.MemberConverter, Bonsai.Core.Tests";
        public const string ComponentEditorTypeName = "Bonsai.Core.Tests.MemberComponentEditor, Bonsai.Core.Tests";
        public const string ComponentEditorBaseTypeName = "System.ComponentModel.ComponentEditor, System";

        [Editor(EditorTypeName, DesignTypes.UITypeEditor)]
        public string TypeEditorProperty { get; set; }

        [Editor(EditorTypeName, ComponentEditorBaseTypeName)]
        public string ComponentEditorProperty { get; set; }

        [Editor(ComponentEditorTypeName, ComponentEditorBaseTypeName)]
        [Editor(EditorTypeName, DesignTypes.UITypeEditor)]
        public string MultipleEditorProperty { get; set; }

        [TypeConverter(typeof(StringConverter))]
        public string TypeConverterProperty { get; set; }

        [TypeConverter(ConverterTypeName)]
        public string QualifiedNameConverterProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
