using System;
using System.ComponentModel;
using System.Xml.Serialization;
using Bonsai.Expressions;

namespace Bonsai.Core.Tests
{
    [XmlInclude(typeof(PolyType))]
    [XmlInclude(typeof(MorphicType))]
    [XmlInclude(typeof(ExtraTypes.ExtraType))]
    [XmlType(Namespace = XmlNamespace)]
    public abstract class PolymorphicType
    {
        public const string XmlNamespace = "clr-namespace:Bonsai.Core.Tests;assembly=Bonsai.Core.Tests";

        public PolymorphicType Extension { get; set; }
    }

    [XmlType(Namespace = XmlNamespace)]
    public class PolyType : PolymorphicType
    {
    }

    [XmlType(Namespace = XmlNamespace)]
    public class MorphicType : PolymorphicType
    {
    }

    namespace ExtraTypes
    {
        [XmlType(Namespace = "clr-namespace:Bonsai.Core.Tests.ExtraTypes;assembly=Bonsai.Core.Tests")]
        public class ExtraType : PolymorphicType
        {
        }
    }

    class DerivedValueProperty : WorkflowProperty<int>
    {
        [Range(0, 100)]
        public new int Value { get; set; }

        internal int InternalField = 0;
    }

    class DerivedNewProperty : DerivedValueProperty
    {
        public int AnotherValue { get; set; }

        internal new int InternalField = 1;
    }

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

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }

    [AttributeUsage(AttributeTargets.Property, Inherited = false)]
    public sealed class NonInheritedAttribute : Attribute
    {
    }

    [Combinator]
    [Description("Represents an operator with virtual properties that declare attributes.")]
    public class AttributeBaseCombinator
    {
        public const string EditorTypeName = "Bonsai.Core.Tests.BaseEditor, Bonsai.Core.Tests";

        [Range(0, 1)]
        public virtual double InheritedRangeProperty { get; set; }

        [Range(0, 1)]
        public virtual double RedeclaredRangeProperty { get; set; }

        [Editor(EditorTypeName, DesignTypes.UITypeEditor)]
        public virtual string EditorProperty { get; set; }

        [NonInherited]
        public virtual string NonInheritedProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }

    [Description("Represents an operator that overrides properties declaring attributes.")]
    public class AttributeOverrideCombinator : AttributeBaseCombinator
    {
        public const string OverrideEditorTypeName = "Bonsai.Core.Tests.OverrideEditor, Bonsai.Core.Tests";
        public const string OverrideEditorBaseTypeName = "System.ComponentModel.ComponentEditor, System";

        [Description("The property that inherits its range.")]
        public override double InheritedRangeProperty { get; set; }

        [Range(0, 10)]
        public override double RedeclaredRangeProperty { get; set; }

        [Editor(OverrideEditorTypeName, OverrideEditorBaseTypeName)]
        public override string EditorProperty { get; set; }

        public override string NonInheritedProperty { get; set; }
    }

    [Description("The description declared by the property type.")]
    public class AnnotatedType
    {
    }

    [Browsable(false)]
    public class NonBrowsableType
    {
    }

    [Combinator]
    [Description("Represents an operator with properties whose types declare attributes.")]
    public class TypeAttributesCombinator
    {
        public AnnotatedType AnnotatedTypeProperty { get; set; }

        public NonBrowsableType NonBrowsableTypeProperty { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }
    }
}
